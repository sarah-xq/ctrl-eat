[CmdletBinding()]
param(
	[Parameter(Mandatory = $true)]
	[ValidateSet('Razor', 'Recipe', 'StorageLocation', 'GroceryList', 'DailyMealPlan')]
	[string]$Application
)

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$clientIdVariable = $null
$clientIdPrevious = $null
$serviceClientId = $null
$secretVariable = $null
$secretPrevious = $null
$secureSecret = $null
$secretPointer = [IntPtr]::Zero
$plainSecret = $null
$locationPushed = $false
$exitCode = 0

switch ($Application) {
	'Razor' {
		$project = 'src/CtrlEat.RazorClient'
		$secretVariable = 'Authentication__ClientSecret'
	}
	'Recipe' {
		$project = 'src/Recipe.Api'
		$clientIdVariable = 'IngredientApi__ClientId'
		$clientIdPrevious = [Environment]::GetEnvironmentVariable($clientIdVariable, 'Process')
		$serviceClientId = 'ctrleat-recipes-service'
		$secretVariable = 'IngredientApi__ClientSecret'
	}
	'DailyMealPlan' {
		$project = 'src/DailyMealPlan.Api'
		$clientIdVariable = 'DependencyAuthentication__ClientId'
		$clientIdPrevious = [Environment]::GetEnvironmentVariable($clientIdVariable, 'Process')
		$serviceClientId = 'ctrleat-daily-meal-plans-service'
		$secretVariable = 'DependencyAuthentication__ClientSecret'
	}
	'StorageLocation' {
		$project = 'src/StorageLocation.Api'
		$clientIdVariable = 'IngredientApi__ClientId'
		$clientIdPrevious = [Environment]::GetEnvironmentVariable($clientIdVariable, 'Process')
		$serviceClientId = 'ctrleat-storage-locations-service'
		$secretVariable = 'IngredientApi__ClientSecret'
	}
	'GroceryList' {
		$project = 'src/GroceryList.Api'
		$clientIdVariable = 'IngredientApi__ClientId'
		$clientIdPrevious = [Environment]::GetEnvironmentVariable($clientIdVariable, 'Process')
		$serviceClientId = 'ctrleat-grocery-lists-service'
		$secretVariable = 'IngredientApi__ClientSecret'
	}
}

$secretPrevious = [Environment]::GetEnvironmentVariable($secretVariable, 'Process')
$secureSecret = Read-Host "Enter the Keycloak secret for $Application" -AsSecureString
if ($secureSecret.Length -eq 0) {
	throw 'A non-empty client secret is required.'
}

try {
	if ($clientIdVariable) {
		[Environment]::SetEnvironmentVariable($clientIdVariable, $serviceClientId, 'Process')
	}
	$secretPointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secureSecret)
	$plainSecret = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($secretPointer)
	[Environment]::SetEnvironmentVariable($secretVariable, $plainSecret, 'Process')
	Push-Location $repoRoot
	$locationPushed = $true
	& dotnet run --project $project
	$exitCode = $LASTEXITCODE
}
finally {
	[Environment]::SetEnvironmentVariable($secretVariable, $secretPrevious, 'Process')
	if ($clientIdVariable) {
		[Environment]::SetEnvironmentVariable($clientIdVariable, $clientIdPrevious, 'Process')
	}
	if ($locationPushed) {
		Pop-Location
	}
	if ($secretPointer -ne [IntPtr]::Zero) {
		[Runtime.InteropServices.Marshal]::ZeroFreeBSTR($secretPointer)
	}
	if ($secureSecret) {
		$secureSecret.Dispose()
	}
	$plainSecret = $null
}

if ($exitCode -ne 0) {
	exit $exitCode
}
