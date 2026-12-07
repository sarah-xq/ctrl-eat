[CmdletBinding()]
param(
	[Parameter(Mandatory = $true)]
	[ValidateNotNullOrEmpty()]
	[string]$ResourceGroup,

	[Parameter()]
	[hashtable]$ResourceNames = @{},

	[Parameter()]
	[ValidateRange(1, 180)]
	[int]$DatabaseTimeoutMinutes = 30,

	[Parameter()]
	[ValidateRange(1, 180)]
	[int]$JobTimeoutMinutes = 45,

	[Parameter()]
	[ValidateRange(1, 120)]
	[int]$ReadinessTimeoutMinutes = 20,

	[Parameter()]
	[ValidateRange(1, 60)]
	[int]$PollSeconds = 10
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Invoke-AzText {
	param([Parameter(Mandatory = $true)][string[]]$Arguments)

	try {
		$output = & az @Arguments 2>&1
		$exitCode = $LASTEXITCODE
	}
	catch {
		$output = @($_.Exception.Message)
		$exitCode = if ($null -ne $LASTEXITCODE) { $LASTEXITCODE } else { 1 }
	}

	if ($exitCode -ne 0) {
		$detail = (@($output | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine).Trim()
		throw "Azure CLI failed with exit code ${exitCode}: $detail"
	}

	return (@($output | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine).Trim()
}

function Invoke-AzJson {
	param([Parameter(Mandatory = $true)][string[]]$Arguments)

	$text = Invoke-AzText -Arguments $Arguments
	try {
		return ,(ConvertFrom-Json -InputObject $text)
	}
	catch {
		throw "Azure CLI returned invalid JSON for 'az $($Arguments -join ' ')'."
	}
}

function Get-AzureNames {
	param(
		[Parameter(Mandatory = $true)][string]$Kind,
		[Parameter(Mandatory = $true)][string[]]$Arguments
	)

	$result = Invoke-AzJson -Arguments $Arguments
	$names = @($result | ForEach-Object { [string]$_.name } | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
	if ($names.Count -eq 0) {
		throw "No deployed $Kind resources were found in resource group '$ResourceGroup'. Deploy the resource definitions first; this script does not provision them."
	}

	return $names
}

function Resolve-AzureName {
	param(
		[Parameter(Mandatory = $true)][string]$Key,
		[Parameter(Mandatory = $true)][string]$Role,
		[Parameter(Mandatory = $true)][string[]]$AvailableNames
	)

	$provided = $null
	if ($ResourceNames.ContainsKey($Key)) {
		$provided = [string]$ResourceNames[$Key]
	}

	if (-not [string]::IsNullOrWhiteSpace($provided)) {
		if ($AvailableNames -notcontains $provided) {
			throw "The supplied $Role resource '$provided' was not found in '$ResourceGroup'. Pass its actual deployed Azure resource name, not an assumed Aspire logical name."
		}
		return $provided
	}

	Write-Host "Select the actual deployed Azure resource for $Role (not an assumed Aspire logical name):"
	for ($index = 0; $index -lt $AvailableNames.Count; $index++) {
		Write-Host "  [$($index + 1)] $($AvailableNames[$index])"
	}

	while ($true) {
		$selection = Read-Host "Enter a resource name or list number for $Role"
		if ($AvailableNames -contains $selection) {
			return $selection
		}
		$number = 0
		if ([int]::TryParse($selection, [ref]$number) -and $number -ge 1 -and $number -le $AvailableNames.Count) {
			return $AvailableNames[$number - 1]
		}
		Write-Host 'That name or number is not in the discovered resource list.'
	}
}

function Get-LatestRevisionName {
	param([Parameter(Mandatory = $true)][string]$AppName)

	$name = Invoke-AzText -Arguments @(
		'containerapp', 'show', '--name', $AppName, '--resource-group', $ResourceGroup,
		'--query', 'properties.latestRevisionName', '--output', 'tsv', '--only-show-errors'
	)
	if ([string]::IsNullOrWhiteSpace($name) -or $name -eq 'None') {
		throw "Container App '$AppName' has no deployed revision. Deploy its image/resource definition before initialization."
	}
	return $name
}

function Deactivate-App {
	param([Parameter(Mandatory = $true)][string]$AppName)

	$revisions = Invoke-AzJson -Arguments @(
		'containerapp', 'revision', 'list', '--name', $AppName, '--resource-group', $ResourceGroup,
		'--output', 'json', '--only-show-errors'
	)
	foreach ($revision in @($revisions | Where-Object { $_.properties.active -eq $true })) {
		Write-Host "Deactivating active revision '$($revision.name)' for '$AppName' until its initialization gate is satisfied."
		[void](Invoke-AzText -Arguments @(
			'containerapp', 'revision', 'deactivate', '--revision', [string]$revision.name,
			'--resource-group', $ResourceGroup, '--only-show-errors', '--output', 'none'
		))
	}
}

function Activate-App {
	param(
		[Parameter(Mandatory = $true)][string]$AppName,
		[Parameter(Mandatory = $true)][string]$RevisionName
	)

	Write-Host "Activating '$AppName' revision '$RevisionName'."
	[void](Invoke-AzText -Arguments @(
		'containerapp', 'revision', 'activate', '--revision', $RevisionName,
		'--resource-group', $ResourceGroup, '--only-show-errors', '--output', 'none'
	))
}

function Wait-ForRevisionHealthy {
	param(
		[Parameter(Mandatory = $true)][string]$AppName,
		[Parameter(Mandatory = $true)][string]$RevisionName
	)

	$deadline = [DateTimeOffset]::UtcNow.AddMinutes($ReadinessTimeoutMinutes)
	do {
		$revisions = Invoke-AzJson -Arguments @(
			'containerapp', 'revision', 'list', '--name', $AppName, '--resource-group', $ResourceGroup,
			'--output', 'json', '--only-show-errors'
		)
		$revision = @($revisions | Where-Object { $_.name -eq $RevisionName }) | Select-Object -First 1
		if ($null -eq $revision) {
			throw "Revision '$RevisionName' disappeared while waiting for '$AppName' readiness."
		}

		$health = [string]$revision.properties.healthState
		if ($health -eq 'Healthy') {
			Write-Host "'$AppName' revision '$RevisionName' is healthy."
			return
		}
		if ($health -eq 'Unhealthy') {
			throw "'$AppName' revision '$RevisionName' reported Unhealthy. The initialization sequence is stopping."
		}

		Start-Sleep -Seconds $PollSeconds
	} while ([DateTimeOffset]::UtcNow -lt $deadline)

	throw "Timed out after $ReadinessTimeoutMinutes minutes waiting for '$AppName' revision '$RevisionName' to become Healthy."
}

function Wait-ForHttp {
	param(
		[Parameter(Mandatory = $true)][string]$Uri,
		[Parameter(Mandatory = $true)][string]$Description,
		[Parameter(Mandatory = $true)][int]$TimeoutMinutes,
		[string]$ExpectedIssuer
	)

	$deadline = [DateTimeOffset]::UtcNow.AddMinutes($TimeoutMinutes)
	do {
		try {
			$response = Invoke-RestMethod -Uri $Uri -Method Get -TimeoutSec 10 -ErrorAction Stop
			if ($ExpectedIssuer) {
				if ([string]$response.issuer -ne $ExpectedIssuer) {
					throw "Keycloak discovery issuer mismatch. Expected '$ExpectedIssuer'; received '$($response.issuer)'."
				}
			}
			Write-Host "$Description is responding over HTTPS."
			return $response
		}
		catch {
			if ($_.Exception.Message -like 'Keycloak discovery issuer mismatch*') {
				throw
			}
		}
		Start-Sleep -Seconds $PollSeconds
	} while ([DateTimeOffset]::UtcNow -lt $deadline)

	throw "Timed out after $TimeoutMinutes minutes waiting for $Description at '$Uri'."
}

function Start-AndWaitForJob {
	param([Parameter(Mandatory = $true)][string]$JobName)

	Write-Host "Starting manual ACA Job '$JobName'."
	$executionName = Invoke-AzText -Arguments @(
		'containerapp', 'job', 'start', '--name', $JobName, '--resource-group', $ResourceGroup,
		'--query', 'name', '--output', 'tsv', '--only-show-errors'
	)
	if ([string]::IsNullOrWhiteSpace($executionName) -or $executionName -eq 'None') {
		throw "Azure CLI did not return an execution identifier for job '$JobName'; no dependent resource will be enabled."
	}

	Write-Host "Tracking exact execution '$executionName' for '$JobName'."
	$deadline = [DateTimeOffset]::UtcNow.AddMinutes($JobTimeoutMinutes)
	do {
		$status = Invoke-AzText -Arguments @(
			'containerapp', 'job', 'execution', 'show', '--name', $JobName, '--resource-group', $ResourceGroup,
			'--job-execution-name', $executionName, '--query', 'properties.status', '--output', 'tsv', '--only-show-errors'
		)
		switch ($status) {
			'Succeeded' {
				Write-Host "Job '$JobName' execution '$executionName' succeeded."
				return $executionName
			}
			{ $_ -in @('Failed', 'Stopped', 'Cancelled', 'TimedOut') } {
				throw "Job '$JobName' execution '$executionName' ended with status '$status'. No dependent resource will be enabled."
			}
		}
		Start-Sleep -Seconds $PollSeconds
	} while ([DateTimeOffset]::UtcNow -lt $deadline)

	[void](Invoke-AzText -Arguments @(
		'containerapp', 'job', 'stop', '--name', $JobName, '--resource-group', $ResourceGroup,
		'--job-execution-name', $executionName, '--only-show-errors', '--output', 'none'
	))
	throw "Timed out after $JobTimeoutMinutes minutes waiting for job '$JobName' execution '$executionName'; the exact execution was asked to stop."
}

try {
	[void](Invoke-AzText -Arguments @('account', 'show', '--query', 'id', '--output', 'tsv', '--only-show-errors'))

	$postgresCandidates = Get-AzureNames -Kind 'Azure Database for PostgreSQL Flexible Server' -Arguments @(
		'postgres', 'flexible-server', 'list', '--resource-group', $ResourceGroup,
		'--query', '[].{name:name}', '--output', 'json', '--only-show-errors'
	)
	$jobCandidates = Get-AzureNames -Kind 'Container Apps Job' -Arguments @(
		'containerapp', 'job', 'list', '--resource-group', $ResourceGroup,
		'--query', '[].{name:name}', '--output', 'json', '--only-show-errors'
	)
	$appCandidates = Get-AzureNames -Kind 'Container App' -Arguments @(
		'containerapp', 'list', '--resource-group', $ResourceGroup,
		'--query', '[].{name:name}', '--output', 'json', '--only-show-errors'
	)

	$postgresName = Resolve-AzureName -Key 'Postgres' -Role 'PostgreSQL Flexible Server' -AvailableNames $postgresCandidates
	$databaseJob = Resolve-AzureName -Key 'DatabaseProvisionerJob' -Role 'database-provisioner job' -AvailableNames $jobCandidates
	$keycloakApp = Resolve-AzureName -Key 'Keycloak' -Role 'Keycloak Container App' -AvailableNames $appCandidates
	$identityJob = Resolve-AzureName -Key 'IdentityProvisionerJob' -Role 'identity-provisioner job' -AvailableNames $jobCandidates

	$apiRoles = @(
		@{ Key = 'IngredientApi'; Role = 'Ingredient API' },
		@{ Key = 'RecipeApi'; Role = 'Recipe API' },
		@{ Key = 'StorageLocationApi'; Role = 'Storage Location API' },
		@{ Key = 'GroceryListApi'; Role = 'Grocery List API' },
		@{ Key = 'DailyMealPlanApi'; Role = 'Daily Meal Plan API' },
		@{ Key = 'UserApi'; Role = 'User API' }
	)
	$apiApps = [ordered]@{}
	foreach ($api in $apiRoles) {
		$apiApps[$api.Key] = Resolve-AzureName -Key $api.Key -Role $api.Role -AvailableNames $appCandidates
	}
	$razorApp = Resolve-AzureName -Key 'RazorClient' -Role 'Razor Pages frontend' -AvailableNames $appCandidates

	if ($databaseJob -eq $identityJob) {
		throw 'Database and identity provisioners resolved to the same Azure Container Apps Job; provide the correct actual resource names.'
	}
	$allAppNames = @($keycloakApp) + @($apiApps.Values) + @($razorApp)
	if (@($allAppNames | Select-Object -Unique).Count -ne $allAppNames.Count) {
		throw 'Two or more application roles resolved to the same Azure Container App. Supply distinct actual resource names.'
	}

	$latestRevisions = @{}
	foreach ($appName in $allAppNames) {
		$latestRevisions[$appName] = Get-LatestRevisionName -AppName $appName
	}

	# ACA may activate revisions as part of initial deployment. Deactivate all application revisions
	# before running either one-shot job, then activate only in the order gated below.
	foreach ($appName in $allAppNames) {
		Deactivate-App -AppName $appName
	}

	Write-Host "Waiting for PostgreSQL Flexible Server '$postgresName' to report Ready."
	$databaseDeadline = [DateTimeOffset]::UtcNow.AddMinutes($DatabaseTimeoutMinutes)
	do {
		$postgresState = Invoke-AzText -Arguments @(
			'postgres', 'flexible-server', 'show', '--name', $postgresName, '--resource-group', $ResourceGroup,
			'--query', 'state', '--output', 'tsv', '--only-show-errors'
		)
		if ($postgresState -eq 'Ready') {
			break
		}
		Start-Sleep -Seconds $PollSeconds
	} while ([DateTimeOffset]::UtcNow -lt $databaseDeadline)
	if ($postgresState -ne 'Ready') {
		throw "PostgreSQL Flexible Server '$postgresName' did not become Ready within $DatabaseTimeoutMinutes minutes (last state '$postgresState')."
	}

	$null = Start-AndWaitForJob -JobName $databaseJob

	Activate-App -AppName $keycloakApp -RevisionName $latestRevisions[$keycloakApp]
	Wait-ForRevisionHealthy -AppName $keycloakApp -RevisionName $latestRevisions[$keycloakApp]
	$keycloakFqdn = Invoke-AzText -Arguments @(
		'containerapp', 'show', '--name', $keycloakApp, '--resource-group', $ResourceGroup,
		'--query', 'properties.configuration.ingress.fqdn', '--output', 'tsv', '--only-show-errors'
	)
	if ([string]::IsNullOrWhiteSpace($keycloakFqdn) -or $keycloakFqdn -eq 'None') {
		throw "Keycloak Container App '$keycloakApp' has no public ingress FQDN."
	}
	$expectedIssuer = "https://$keycloakFqdn/realms/ctrl-eat"
	$null = Wait-ForHttp -Uri "https://$keycloakFqdn/realms/ctrl-eat/.well-known/openid-configuration" `
		-Description 'Keycloak OpenID discovery' -TimeoutMinutes $ReadinessTimeoutMinutes -ExpectedIssuer $expectedIssuer

	$null = Start-AndWaitForJob -JobName $identityJob

	# Dependency order: ingredient first; its callers follow; user has no API dependency.
	$apiActivationOrder = @('IngredientApi', 'RecipeApi', 'StorageLocationApi', 'GroceryListApi', 'DailyMealPlanApi', 'UserApi')
	foreach ($apiKey in $apiActivationOrder) {
		$appName = $apiApps[$apiKey]
		Activate-App -AppName $appName -RevisionName $latestRevisions[$appName]
		Wait-ForRevisionHealthy -AppName $appName -RevisionName $latestRevisions[$appName]
	}

	Activate-App -AppName $razorApp -RevisionName $latestRevisions[$razorApp]
	Wait-ForRevisionHealthy -AppName $razorApp -RevisionName $latestRevisions[$razorApp]
	$razorFqdn = Invoke-AzText -Arguments @(
		'containerapp', 'show', '--name', $razorApp, '--resource-group', $ResourceGroup,
		'--query', 'properties.configuration.ingress.fqdn', '--output', 'tsv', '--only-show-errors'
	)
	if ([string]::IsNullOrWhiteSpace($razorFqdn) -or $razorFqdn -eq 'None') {
		throw "Razor Container App '$razorApp' has no public ingress FQDN."
	}
	$null = Wait-ForHttp -Uri "https://$razorFqdn/health" -Description 'Razor Pages health endpoint' `
		-TimeoutMinutes $ReadinessTimeoutMinutes

	Write-Host 'Cloud initialization completed in order: PostgreSQL -> database job -> Keycloak -> identity job -> six healthy APIs -> Razor Pages.'
	Write-Host "Keycloak issuer: $expectedIssuer"
	Write-Host "Razor Pages URL: https://$razorFqdn"
}
catch {
	Write-Error -Message "Cloud initialization aborted: $($_.Exception.Message)"
	throw
}
