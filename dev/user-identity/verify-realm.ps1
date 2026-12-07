$ErrorActionPreference = 'Stop'
$realmPath = Join-Path $PSScriptRoot 'ctrl-eat-realm.json'
$realm = Get-Content -Raw $realmPath | ConvertFrom-Json

function Assert-True([bool]$condition, [string]$message) {
	if (-not $condition) {
		throw $message
	}
}

function Get-Client([string]$clientId) {
	$client = @($realm.clients | Where-Object clientId -EQ $clientId)
	Assert-True ($client.Count -eq 1) "Expected one client named $clientId."
	return $client[0]
}

function Get-Scope([string]$scopeName) {
	$scope = @($realm.clientScopes | Where-Object name -EQ $scopeName)
	Assert-True ($scope.Count -eq 1) "Expected one client scope named $scopeName."
	return $scope[0]
}

function Assert-ExactScopeAssignments([string]$clientId, [string]$propertyName, [string[]]$expectedScopeNames) {
	$client = Get-Client $clientId
	$actualScopeNames = @($client.$propertyName)
	Assert-True ((Compare-Object $expectedScopeNames $actualScopeNames).Count -EQ 0) "$clientId has unexpected $propertyName assignments."
}

function Assert-IdentityMapper([string]$scopeName, [string]$mapperName, [string]$mapperType, [string]$claimName = $null) {
	$scope = Get-Scope $scopeName
	$mapper = @($scope.protocolMappers | Where-Object {
		$_.name -EQ $mapperName -and $_.protocol -EQ 'openid-connect' -and $_.protocolMapper -EQ $mapperType
	})
	Assert-True ($mapper.Count -eq 1) "$scopeName must define the $mapperName identity protocol mapper."
	if ($claimName) {
		Assert-True ($mapper[0].config.'claim.name' -EQ $claimName) "$scopeName $mapperName mapper must emit $claimName."
	}
}

function Assert-ScopeAudience([string]$scopeName, [string]$audience) {
	$scope = Get-Scope $scopeName
	$audienceMappers = @($scope.protocolMappers | Where-Object {
		$_.protocolMapper -EQ 'oidc-audience-mapper' -and $_.config.'included.custom.audience' -EQ $audience
	})
	Assert-True ($audienceMappers.Count -eq 1) "$scopeName must map exactly to audience $audience."
	Assert-True ($scope.attributes.'include.in.token.scope' -EQ 'true') "$scopeName must appear in the token scope claim."
}

Assert-True ($realm.realm -EQ 'ctrl-eat' -and $realm.enabled) 'The ctrl-eat realm must be enabled.'
$scopeNames = @($realm.clientScopes | ForEach-Object name)
Assert-True (@($scopeNames | Select-Object -Unique).Count -EQ $scopeNames.Count) 'Client scope names must be unique.'
foreach ($client in @($realm.clients)) {
	foreach ($propertyName in @('defaultClientScopes', 'optionalClientScopes')) {
		foreach ($scopeName in @($client.$propertyName)) {
			Assert-True ($scopeNames -contains $scopeName) "$($client.clientId) references undefined client scope $scopeName in $propertyName."
		}
	}
}
foreach ($propertyName in @('defaultDefaultClientScopes', 'defaultOptionalClientScopes')) {
	if ($realm.PSObject.Properties.Name -contains $propertyName) {
		foreach ($scopeName in @($realm.$propertyName)) {
			Assert-True ($scopeNames -contains $scopeName) "Realm $propertyName references undefined client scope $scopeName."
		}
	}
}

$identityMappers = @(
	@{ Scope = 'basic'; Name = 'sub'; Type = 'oidc-sub-mapper' },
	@{ Scope = 'basic'; Name = 'auth_time'; Type = 'oidc-usersessionmodel-note-mapper'; Claim = 'auth_time' },
	@{ Scope = 'profile'; Name = 'family name'; Type = 'oidc-usermodel-attribute-mapper'; Claim = 'family_name' },
	@{ Scope = 'profile'; Name = 'profile'; Type = 'oidc-usermodel-attribute-mapper'; Claim = 'profile' },
	@{ Scope = 'profile'; Name = 'full name'; Type = 'oidc-full-name-mapper' },
	@{ Scope = 'profile'; Name = 'website'; Type = 'oidc-usermodel-attribute-mapper'; Claim = 'website' },
	@{ Scope = 'profile'; Name = 'middle name'; Type = 'oidc-usermodel-attribute-mapper'; Claim = 'middle_name' },
	@{ Scope = 'profile'; Name = 'gender'; Type = 'oidc-usermodel-attribute-mapper'; Claim = 'gender' },
	@{ Scope = 'profile'; Name = 'username'; Type = 'oidc-usermodel-attribute-mapper'; Claim = 'preferred_username' },
	@{ Scope = 'profile'; Name = 'zoneinfo'; Type = 'oidc-usermodel-attribute-mapper'; Claim = 'zoneinfo' },
	@{ Scope = 'profile'; Name = 'nickname'; Type = 'oidc-usermodel-attribute-mapper'; Claim = 'nickname' },
	@{ Scope = 'profile'; Name = 'locale'; Type = 'oidc-usermodel-attribute-mapper'; Claim = 'locale' },
	@{ Scope = 'profile'; Name = 'updated at'; Type = 'oidc-usermodel-attribute-mapper'; Claim = 'updated_at' },
	@{ Scope = 'profile'; Name = 'given name'; Type = 'oidc-usermodel-attribute-mapper'; Claim = 'given_name' },
	@{ Scope = 'profile'; Name = 'picture'; Type = 'oidc-usermodel-attribute-mapper'; Claim = 'picture' },
	@{ Scope = 'profile'; Name = 'birthdate'; Type = 'oidc-usermodel-attribute-mapper'; Claim = 'birthdate' }
)
foreach ($mapper in $identityMappers) {
	Assert-IdentityMapper $mapper.Scope $mapper.Name $mapper.Type $mapper.Claim
}

$user = Get-Client 'ctrleat-client'
$mealPlans = Get-Client 'ctrleat-mealplans-client'
$razor = Get-Client 'ctrleat-razor-client'
Assert-True ($user.publicClient -and $user.standardFlowEnabled -and -not $user.implicitFlowEnabled) 'The existing User public code-flow client changed unexpectedly.'
Assert-True ($mealPlans.publicClient -and $mealPlans.standardFlowEnabled -and -not $mealPlans.implicitFlowEnabled) 'The existing DailyMealPlan public code-flow client changed unexpectedly.'
Assert-True (@($user.redirectUris) -contains 'http://localhost:5173/callback') 'The User callback URI is missing.'
Assert-True (@($mealPlans.redirectUris) -contains 'http://localhost:5184/signin-oidc') 'The DailyMealPlan callback URI is missing.'

$expectedRazorRedirects = @('https://localhost:60627/signin-oidc', 'http://localhost:60628/signin-oidc')
Assert-True (-not $razor.publicClient -and $razor.clientAuthenticatorType -EQ 'client-secret') 'Razor must remain a confidential client.'
Assert-True ($razor.standardFlowEnabled -and -not $razor.implicitFlowEnabled -and -not $razor.directAccessGrantsEnabled) 'Razor must use authorization code flow only.'
Assert-True ($razor.attributes.'pkce.code.challenge.method' -EQ 'S256') 'Razor PKCE must use S256.'
Assert-True ((Compare-Object $expectedRazorRedirects @($razor.redirectUris)).Count -EQ 0) 'Razor redirect URIs must match the two exact local callbacks.'
Assert-True ($razor.attributes.'post.logout.redirect.uris' -EQ 'https://localhost:60627/signout-callback-oidc##http://localhost:60628/signout-callback-oidc') 'Razor logout callback allowlist is incorrect.'

$interactiveClientScopes = @{
	'ctrleat-client' = @{
		Default = @('basic', 'profile')
		Optional = @('users.read', 'users.write')
	}
	'ctrleat-mealplans-client' = @{
		Default = @('basic', 'profile')
		Optional = @('daily-meal-plans.read', 'daily-meal-plans.write')
	}
	'ctrleat-razor-client' = @{
		Default = @('basic', 'profile')
		Optional = @('storage-locations.read', 'storage-locations.write', 'grocery-lists.read', 'grocery-lists.write', 'ingredients.read', 'ingredients.write', 'recipes.read', 'recipes.write', 'users.read', 'users.write', 'daily-meal-plans.read', 'daily-meal-plans.write')
	}
}
foreach ($clientId in $interactiveClientScopes.Keys) {
	Assert-ExactScopeAssignments $clientId 'defaultClientScopes' $interactiveClientScopes[$clientId].Default
	Assert-ExactScopeAssignments $clientId 'optionalClientScopes' $interactiveClientScopes[$clientId].Optional
}
$razorSettings = Get-Content -Raw (Join-Path $PSScriptRoot '..\..\src\CtrlEat.RazorClient\appsettings.json') | ConvertFrom-Json
$requestedRazorScopes = @($razorSettings.Authentication.Scopes -split '\s+')
foreach ($scopeName in @('storage-locations.read', 'storage-locations.write', 'grocery-lists.read', 'grocery-lists.write', 'ingredients.read', 'ingredients.write', 'recipes.read', 'recipes.write', 'users.read', 'users.write', 'daily-meal-plans.read', 'daily-meal-plans.write')) {
	Assert-True ($requestedRazorScopes -contains $scopeName) "Razor must request scope $scopeName."
}

$servicePermissions = @{
	'ctrleat-storage-locations-service' = @('ingredients.read')
	'ctrleat-grocery-lists-service' = @('ingredients.read')
	'ctrleat-daily-meal-plans-service' = @('ingredients.read', 'recipes.read')
	'ctrleat-recipes-service' = @('ingredients.read')
}
foreach ($clientId in $servicePermissions.Keys) {
	$client = Get-Client $clientId
	Assert-True (-not $client.publicClient -and $client.clientAuthenticatorType -EQ 'client-secret') "$clientId must be confidential."
	Assert-True ($client.serviceAccountsEnabled -and -not $client.standardFlowEnabled -and -not $client.implicitFlowEnabled -and -not $client.directAccessGrantsEnabled) "$clientId must use client credentials only."
	Assert-True (-not $client.fullScopeAllowed -and @($client.defaultClientScopes).Count -EQ 0) "$clientId must not receive full/default scopes."
	Assert-True ((Compare-Object $servicePermissions[$clientId] @($client.optionalClientScopes)).Count -EQ 0) "$clientId has unexpected optional scopes."
	Assert-True (-not ($client.PSObject.Properties.Name -contains 'secret' -and $client.secret)) "$clientId must not contain a client secret in the realm file."
}

$audiencesByScope = @{
	'storage-locations.read' = 'ctrleat-storage-locations'
	'storage-locations.write' = 'ctrleat-storage-locations'
	'grocery-lists.read' = 'ctrleat-grocery-lists'
	'grocery-lists.write' = 'ctrleat-grocery-lists'
	'ingredients.read' = 'ctrleat-ingredients'
	'ingredients.write' = 'ctrleat-ingredients'
	'recipes.read' = 'ctrleat-recipes'
	'recipes.write' = 'ctrleat-recipes'
	'users.read' = 'ctrleat-users'
	'users.write' = 'ctrleat-users'
	'daily-meal-plans.read' = 'ctrleat-mealplans'
	'daily-meal-plans.write' = 'ctrleat-mealplans'
}
foreach ($scopeName in $audiencesByScope.Keys) {
	Assert-ScopeAudience $scopeName $audiencesByScope[$scopeName]
}

$grocerySettings = Get-Content -Raw (Join-Path $PSScriptRoot '..\..\src\GroceryList.Api\appsettings.json') | ConvertFrom-Json
Assert-True ($grocerySettings.Authentication.Audience -EQ 'ctrleat-grocery-lists') 'GroceryList API audience configuration is incorrect.'
$recipeSettings = Get-Content -Raw (Join-Path $PSScriptRoot '..\..\src\Recipe.Api\appsettings.json') | ConvertFrom-Json
Assert-True (-not ($recipeSettings.Authentication.PSObject.Properties.Name -contains 'RequireHttpsMetadata')) 'Recipe must not globally disable HTTPS metadata.'

Write-Output "Realm configuration valid: $($realm.clients.Count) clients, $($realm.clientScopes.Count) client scopes; no client secrets are embedded."
