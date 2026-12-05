[CmdletBinding()]
param(
	[string]$KeycloakBaseUrl = 'http://localhost:8082',
	[switch]$VerifyOnly
)

$ErrorActionPreference = 'Stop'
$realmName = 'ctrl-eat'
$targetClientIds = @('ctrleat-client', 'ctrleat-mealplans-client', 'ctrleat-razor-client')
$realmConfigPath = Join-Path $PSScriptRoot 'ctrl-eat-realm.json'
$credential = $null
$networkCredential = $null
$plainPassword = $null
$tokenResponse = $null
$script:accessToken = $null

function Get-ObjectPropertyNames([object]$Object) {
	if ($null -eq $Object) {
		return @()
	}

	if ($Object -is [System.Collections.IDictionary]) {
		return @($Object.Keys)
	}

	return @($Object.PSObject.Properties | ForEach-Object Name)
}

function Get-ObjectPropertyValue([object]$Object, [string]$Name) {
	if ($Object -is [System.Collections.IDictionary]) {
		return $Object[$Name]
	}

	$property = $Object.PSObject.Properties[$Name]
	if ($null -eq $property) {
		return $null
	}

	return $property.Value
}

function Test-ExactStringMap([object]$Expected, [object]$Actual) {
	if ($null -eq $Expected -or $null -eq $Actual) {
		return $false
	}

	$expectedNames = @(Get-ObjectPropertyNames $Expected)
	$actualNames = @(Get-ObjectPropertyNames $Actual)
	if ((Compare-Object $expectedNames $actualNames).Count -ne 0) {
		return $false
	}

	foreach ($name in $expectedNames) {
		if ([string](Get-ObjectPropertyValue $Expected $name) -cne [string](Get-ObjectPropertyValue $Actual $name)) {
			return $false
		}
	}

	return $true
}

function Test-ScopeDefinition([object]$Expected, [object]$Actual) {
	foreach ($propertyName in @('name', 'description', 'protocol')) {
		if ([string](Get-ObjectPropertyValue $Expected $propertyName) -cne [string](Get-ObjectPropertyValue $Actual $propertyName)) {
			return $false
		}
	}

	return Test-ExactStringMap $Expected.attributes $Actual.attributes
}

function Test-MapperDefinition([object]$Expected, [object]$Actual) {
	foreach ($propertyName in @('name', 'protocol', 'protocolMapper')) {
		if ([string](Get-ObjectPropertyValue $Expected $propertyName) -cne [string](Get-ObjectPropertyValue $Actual $propertyName)) {
			return $false
		}
	}

	if ((Get-ObjectPropertyNames $Actual) -notcontains 'consentRequired') {
		return $false
	}

	if ([bool](Get-ObjectPropertyValue $Expected 'consentRequired') -ne [bool](Get-ObjectPropertyValue $Actual 'consentRequired')) {
		return $false
	}

	return Test-ExactStringMap $Expected.config $Actual.config
}

function Invoke-KeycloakAdminApi([string]$Method, [string]$Path, [object]$Body) {
	$parameters = @{
		Uri = "$script:apiBase$Path"
		Method = $Method
		Headers = @{ Authorization = "Bearer $script:accessToken" }
		ErrorAction = 'Stop'
	}

	if ($null -ne $Body) {
		$parameters.ContentType = 'application/json'
		$parameters.Body = ConvertTo-Json -InputObject $Body -Depth 100 -Compress
	}

	try {
		$response = Invoke-RestMethod @parameters
	
		foreach ($item in $response) {
		    Write-Output $item
		}
	}
	catch {
		throw "Keycloak Admin REST request failed ($Method $Path). The response body was suppressed; check local Keycloak availability and administrator permissions."
	}
}

function Get-LiveScopes {
	$scopes = @(Invoke-KeycloakAdminApi -Method 'Get' -Path "$script:adminRealmPath/client-scopes" -Body $null)
	foreach ($scope in $scopes) {
		if ($scope.name -cne 'basic' -and $scope.name -cne 'profile') {
			continue
		}

		if (-not $scope.id) {
			throw "Keycloak returned no ID for the live '$($scope.name)' scope."
		}

		$scope | Add-Member -NotePropertyName liveProtocolMappers -NotePropertyValue @(
			Invoke-KeycloakAdminApi -Method 'Get' -Path "$script:adminRealmPath/client-scopes/$($scope.id)/protocol-mappers/models" -Body $null
		) -Force
	}

	return $scopes
}

function Add-Conflict([System.Collections.Generic.List[string]]$Conflicts, [string]$Message) {
	$Conflicts.Add($Message)
}

function Get-RepairPlan([object[]]$ExpectedScopes) {
	$conflicts = New-Object 'System.Collections.Generic.List[string]'
	$scopePlans = New-Object 'System.Collections.Generic.List[object]'
	$clientPlans = New-Object 'System.Collections.Generic.List[object]'
	$liveScopes = @(Get-LiveScopes)

	foreach ($expectedScope in $ExpectedScopes) {
		$matches = @($liveScopes | Where-Object { $_.name -CEQ $expectedScope.name })
		if ($matches.Count -gt 1) {
			Add-Conflict $conflicts "More than one live client scope is named '$($expectedScope.name)'."
			continue
		}

		if ($matches.Count -eq 0) {
			$scopePlans.Add([pscustomobject]@{
				Name = $expectedScope.name
				Definition = $expectedScope
				ScopeId = $null
				IsNew = $true
				MissingMappers = @($expectedScope.protocolMappers)
			})
			continue
		}

		$liveScope = $matches[0]
		if (-not (Test-ScopeDefinition $expectedScope $liveScope)) {
			Add-Conflict $conflicts "Live '$($expectedScope.name)' scope metadata differs from ctrl-eat-realm.json. It was not overwritten."
		}

		$liveMappers = @($liveScope.liveProtocolMappers)
		$expectedMapperNames = @($expectedScope.protocolMappers | ForEach-Object name)
		$missingMappers = New-Object 'System.Collections.Generic.List[object]'

		foreach ($liveMapper in $liveMappers) {
			$expectedMatches = @($expectedScope.protocolMappers | Where-Object { $_.name -CEQ $liveMapper.name })
			if ($expectedMatches.Count -eq 0) {
				Add-Conflict $conflicts "Live '$($expectedScope.name)' scope contains unexpected mapper '$($liveMapper.name)'."
			}
			elseif ($expectedMatches.Count -gt 1) {
				Add-Conflict $conflicts "The checked-in '$($expectedScope.name)' definition duplicates mapper '$($liveMapper.name)'."
			}
			elseif (-not (Test-MapperDefinition $expectedMatches[0] $liveMapper)) {
				Add-Conflict $conflicts "Live '$($expectedScope.name)' mapper '$($liveMapper.name)' differs from ctrl-eat-realm.json. It was not overwritten."
			}
		}

		foreach ($expectedMapper in $expectedScope.protocolMappers) {
			$mapperMatches = @($liveMappers | Where-Object { $_.name -CEQ $expectedMapper.name })
			if ($mapperMatches.Count -eq 0) {
				$missingMappers.Add($expectedMapper)
			}
			elseif ($mapperMatches.Count -gt 1) {
				Add-Conflict $conflicts "Live '$($expectedScope.name)' scope duplicates mapper '$($expectedMapper.name)'."
			}
		}

		if (@($expectedMapperNames | Select-Object -Unique).Count -ne $expectedMapperNames.Count) {
			Add-Conflict $conflicts "The checked-in '$($expectedScope.name)' definition contains duplicate mapper names."
		}

		$scopePlans.Add([pscustomobject]@{
			Name = $expectedScope.name
			Definition = $expectedScope
			ScopeId = $liveScope.id
			IsNew = $false
			MissingMappers = @($missingMappers.ToArray())
		})
	}

	foreach ($clientId in $targetClientIds) {
		$encodedClientId = [Uri]::EscapeDataString($clientId)
		$clients = @(Invoke-KeycloakAdminApi -Method 'Get' -Path "$script:adminRealmPath/clients?clientId=$encodedClientId" -Body $null | Where-Object { $_.clientId -CEQ $clientId })
		if ($clients.Count -ne 1) {
			Add-Conflict $conflicts "Expected exactly one live client named '$clientId'; found $($clients.Count)."
			continue
		}

		$client = $clients[0]
		$defaults = @(Invoke-KeycloakAdminApi -Method 'Get' -Path "$script:adminRealmPath/clients/$($client.id)/default-client-scopes" -Body $null)
		$optionals = @(Invoke-KeycloakAdminApi -Method 'Get' -Path "$script:adminRealmPath/clients/$($client.id)/optional-client-scopes" -Body $null)
		$missingDefaults = New-Object 'System.Collections.Generic.List[string]'

		foreach ($scopeName in @('basic', 'profile')) {
			if (@($optionals | Where-Object { $_.name -CEQ $scopeName }).Count -gt 0) {
				Add-Conflict $conflicts "Client '$clientId' has '$scopeName' assigned as optional; it was not reassigned or removed."
			}
			if (@($defaults | Where-Object { $_.name -CEQ $scopeName }).Count -eq 0) {
				$missingDefaults.Add($scopeName)
			}
		}

		$clientPlans.Add([pscustomobject]@{
			ClientId = $clientId
			ClientUuid = $client.id
			MissingDefaults = @($missingDefaults.ToArray())
		})
	}

	return [pscustomobject]@{
		Scopes = @($scopePlans.ToArray())
		Clients = @($clientPlans.ToArray())
		Conflicts = @($conflicts.ToArray())
	}
}

function Get-PlannedChangeCount([object]$Plan) {
	$count = 0
	foreach ($scope in $Plan.Scopes) {
		if ($scope.IsNew) {
			$count++
		}
		$count += @($scope.MissingMappers).Count
	}
	foreach ($client in $Plan.Clients) {
		$count += @($client.MissingDefaults).Count
	}
	return $count
}

function Write-PlanSummary([object]$Plan) {
	foreach ($scope in $Plan.Scopes) {
		if ($scope.IsNew) {
			Write-Output "Create client scope: $($scope.Name)"
		}
		foreach ($mapper in $scope.MissingMappers) {
			Write-Output "Add mapper to $($scope.Name): $($mapper.name)"
		}
	}
	foreach ($client in $Plan.Clients) {
		foreach ($scopeName in $client.MissingDefaults) {
			Write-Output "Assign default scope to $($client.ClientId): $scopeName"
		}
	}
}

function Assert-PlanHasNoConflicts([object]$Plan) {
	if (@($Plan.Conflicts).Count -eq 0) {
		return
	}

	foreach ($conflict in $Plan.Conflicts) {
		Write-Output "CONFLICT: $conflict"
	}
	throw 'Preflight found conflicts. No realm changes were made.'
}

function Assert-PlanComplete([object]$Plan) {
	Assert-PlanHasNoConflicts $Plan
	if ((Get-PlannedChangeCount $Plan) -ne 0) {
		Write-PlanSummary $Plan
		throw 'Verification failed: the live realm does not match the required scope definitions and client assignments.'
	}
}

try {
	$baseUri = [Uri]$KeycloakBaseUrl
	if (-not $baseUri.IsAbsoluteUri -or -not $baseUri.IsLoopback -or $baseUri.Scheme -notin @('http', 'https') -or $baseUri.AbsolutePath -ne '/' -or $baseUri.Query -or $baseUri.Fragment -or $baseUri.UserInfo) {
		throw 'KeycloakBaseUrl must be an HTTP(S) loopback origin with no path, query, credentials, or fragment.'
	}
	$script:apiBase = $baseUri.AbsoluteUri.TrimEnd('/')
	$script:adminRealmPath = "/admin/realms/$([Uri]::EscapeDataString($realmName))"

	if (-not (Test-Path -LiteralPath $realmConfigPath -PathType Leaf)) {
		throw "Realm configuration file not found: $realmConfigPath"
	}
	$realmConfig = Get-Content -LiteralPath $realmConfigPath -Raw | ConvertFrom-Json
	if ($realmConfig.realm -cne $realmName) {
		throw "The checked-in realm configuration must target '$realmName'."
	}
	$expectedScopes = @($realmConfig.clientScopes | Where-Object { $_.name -CEQ 'basic' -or $_.name -CEQ 'profile' })
	foreach ($scopeName in @('basic', 'profile')) {
		if (@($expectedScopes | Where-Object { $_.name -CEQ $scopeName }).Count -ne 1) {
			throw "ctrl-eat-realm.json must define exactly one '$scopeName' client scope."
		}
	}
	foreach ($scope in $expectedScopes) {
		$mapperNames = @($scope.protocolMappers | ForEach-Object name)
		if (@($mapperNames | Select-Object -Unique).Count -ne $mapperNames.Count) {
			throw "The checked-in '$($scope.name)' scope contains duplicate mapper names."
		}
	}

	foreach ($clientId in $targetClientIds) {
		if (@($realmConfig.clients | Where-Object { $_.clientId -CEQ $clientId }).Count -ne 1) {
			throw "ctrl-eat-realm.json must define exactly one target client '$clientId'."
		}
	}

	$credential = Get-Credential -Message 'Enter the local Keycloak administrator account for read-only preflight and the confirmed ctrl-eat repair.'
	if ($null -eq $credential) {
		throw 'Administrator credential prompt was canceled.'
	}
	$networkCredential = $credential.GetNetworkCredential()
	$plainPassword = $networkCredential.Password
	$tokenEndpoint = "$script:apiBase/realms/master/protocol/openid-connect/token"
	try {
		$tokenResponse = Invoke-RestMethod -Uri $tokenEndpoint -Method Post -ContentType 'application/x-www-form-urlencoded' -Body @{
			client_id = 'admin-cli'
			grant_type = 'password'
			username = $networkCredential.UserName
			password = $plainPassword
		} -ErrorAction Stop
	}
	catch {
		throw 'Keycloak administrator authentication failed. Confirm the local administrator account and Keycloak availability; credential details were suppressed.'
	}
	$script:accessToken = $tokenResponse.access_token
	if ([string]::IsNullOrWhiteSpace($script:accessToken)) {
		throw 'Keycloak did not return an administrator access token.'
	}
	$plainPassword = $null
	$networkCredential = $null
	$credential.Password.Dispose()
	$credential = $null
	$tokenResponse = $null

	$plan = Get-RepairPlan $expectedScopes
	Assert-PlanHasNoConflicts $plan

	if ($VerifyOnly) {
		Assert-PlanComplete $plan
		Write-Output "Verification passed: basic and profile definitions, protocol mappers, and default assignments are correct in realm '$realmName'. No changes were made."
		return
	}

	$changeCount = Get-PlannedChangeCount $plan
	if ($changeCount -eq 0) {
		Write-Output "Realm '$realmName' already has the required scope definitions and assignments. No changes are needed."
	}
	else {
		Write-Output "Planned additive changes ($changeCount):"
		Write-PlanSummary $plan
		$confirmation = Read-Host 'Type REPAIR ctrl-eat to apply these changes'
		if ($confirmation -cne 'REPAIR ctrl-eat') {
			Write-Output 'Repair canceled. No changes were made.'
			return
		}

		foreach ($scope in $plan.Scopes | Where-Object IsNew) {
			$scopePayload = [pscustomobject]@{
				name = $scope.Definition.name
				description = $scope.Definition.description
				protocol = $scope.Definition.protocol
				attributes = $scope.Definition.attributes
			}
			Invoke-KeycloakAdminApi -Method 'Post' -Path "$script:adminRealmPath/client-scopes" -Body $scopePayload | Out-Null
		}

		$liveScopes = @(Invoke-KeycloakAdminApi -Method 'Get' -Path "$script:adminRealmPath/client-scopes" -Body $null)
		foreach ($scopePlan in $plan.Scopes) {
			$matches = @($liveScopes | Where-Object { $_.name -CEQ $scopePlan.Name })
			if ($matches.Count -ne 1 -or -not $matches[0].id) {
				throw "Could not resolve exactly one live Keycloak ID for scope '$($scopePlan.Name)'. No destructive actions were taken."
			}
			$scopeId = $matches[0].id
			$liveMappers = @(Invoke-KeycloakAdminApi -Method 'Get' -Path "$script:adminRealmPath/client-scopes/$scopeId/protocol-mappers/models" -Body $null)
			foreach ($mapper in $scopePlan.MissingMappers) {
				if (@($liveMappers | Where-Object { $_.name -CEQ $mapper.name }).Count -eq 0) {
					Invoke-KeycloakAdminApi -Method 'Post' -Path "$script:adminRealmPath/client-scopes/$scopeId/protocol-mappers/models" -Body $mapper | Out-Null
				}
			}
		}

		$liveScopes = @(Invoke-KeycloakAdminApi -Method 'Get' -Path "$script:adminRealmPath/client-scopes" -Body $null)
		foreach ($client in $plan.Clients) {
			foreach ($scopeName in $client.MissingDefaults) {
				$scopeMatches = @($liveScopes | Where-Object { $_.name -CEQ $scopeName })
				if ($scopeMatches.Count -ne 1 -or -not $scopeMatches[0].id) {
					throw "Could not resolve exactly one live Keycloak ID for scope '$scopeName'."
				}
				Invoke-KeycloakAdminApi -Method 'Put' -Path "$script:adminRealmPath/clients/$($client.ClientUuid)/default-client-scopes/$($scopeMatches[0].id)" -Body $null | Out-Null
			}
		}
	}

	$finalPlan = Get-RepairPlan $expectedScopes
	Assert-PlanComplete $finalPlan
	Write-Output "Repair verified: basic and profile definitions, protocol mappers, and default assignments are correct in realm '$realmName'."
}
finally {
	$script:accessToken = $null
	$tokenResponse = $null
	$plainPassword = $null
	$networkCredential = $null
	if ($null -ne $credential -and $null -ne $credential.Password) {
		$credential.Password.Dispose()
	}
	$credential = $null
}
