[CmdletBinding()]
param(
	[string]$KeycloakBaseUrl = 'http://localhost:8083'
)

$ErrorActionPreference = 'Stop'
$issuer = "$($KeycloakBaseUrl.TrimEnd('/'))/realms/ctrl-eat"
$tokenEndpoint = "$issuer/protocol/openid-connect/token"
$services = @(
	@{ ClientId = 'ctrleat-storage-locations-service'; Scopes = @('ingredients.read'); Audiences = @('ctrleat-ingredients'); Forbidden = @('ingredients.write', 'users.read') },
	@{ ClientId = 'ctrleat-grocery-lists-service'; Scopes = @('ingredients.read'); Audiences = @('ctrleat-ingredients'); Forbidden = @('ingredients.write', 'users.read') },
	@{ ClientId = 'ctrleat-daily-meal-plans-service'; Scopes = @('ingredients.read', 'recipes.read'); Audiences = @('ctrleat-ingredients', 'ctrleat-recipes'); Forbidden = @('ingredients.write', 'recipes.write', 'users.read') },
	@{ ClientId = 'ctrleat-recipes-service'; Scopes = @('ingredients.read'); Audiences = @('ctrleat-ingredients'); Forbidden = @('ingredients.write', 'users.read') }
)

function Get-ClientSecret([string]$clientId) {
	$secureSecret = Read-Host "Enter the Keycloak secret for $clientId" -AsSecureString
	if ($secureSecret.Length -eq 0) {
		throw "A non-empty secret is required for $clientId."
	}
	$pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secureSecret)
	try {
		return [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer)
	}
	finally {
		[Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer)
		$secureSecret.Dispose()
	}
}

function Request-Token([string]$clientId, [string]$secret, [string[]]$scopes, [switch]$AllowInvalidScope) {
	$form = @{
		grant_type = 'client_credentials'
		client_id = $clientId
		client_secret = $secret
		scope = $scopes -join ' '
	}
	try {
		return Invoke-RestMethod -Method Post -Uri $tokenEndpoint -ContentType 'application/x-www-form-urlencoded' -Body $form
	}
	catch {
		$statusCode = 0
		if ($_.Exception.Response -and $_.Exception.Response.StatusCode) {
			$statusCode = [int]$_.Exception.Response.StatusCode
		}
		if ($AllowInvalidScope -and $statusCode -eq 400 -and [string]$_.ErrorDetails.Message -match '"error"\s*:\s*"invalid_scope"') {
			return $null
		}
		throw "Token request failed for $clientId. Verify Keycloak is running and the locally entered credential is current."
	}
}

function Read-Claims([string]$accessToken) {
	$parts = $accessToken.Split('.')
	if ($parts.Length -ne 3) {
		throw 'Keycloak returned a token that is not a three-part JWT.'
	}
	$payload = $parts[1].Replace('-', '+').Replace('_', '/')
	$payload += '=' * ((4 - ($payload.Length % 4)) % 4)
	return [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($payload)) | ConvertFrom-Json
}

function Assert-Claims($claims, [string]$clientId, [string[]]$expectedScopes, [string[]]$expectedAudiences) {
	Assert-True ($claims.iss -EQ $issuer) "$clientId token issuer mismatch."
	Assert-True (-not [string]::IsNullOrWhiteSpace($claims.sub)) "$clientId token has no subject claim."
	Assert-True ([long]$claims.exp -GT [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()) "$clientId token is expired."
	$actualScopes = @(([string]$claims.scope).Split(' ', [StringSplitOptions]::RemoveEmptyEntries) | Sort-Object -Unique)
	$actualAudiences = @($claims.aud | Sort-Object -Unique)
	Assert-True ((Compare-Object $expectedScopes $actualScopes).Count -EQ 0) "$clientId token scopes are not least-privilege."
	Assert-True ((Compare-Object $expectedAudiences $actualAudiences).Count -EQ 0) "$clientId token audiences are not least-privilege."
}

function Assert-True([bool]$condition, [string]$message) {
	if (-not $condition) {
		throw $message
	}
}

foreach ($service in $services) {
	$secret = Get-ClientSecret $service.ClientId
	try {
		$tokenResponse = Request-Token $service.ClientId $secret $service.Scopes
		$claims = Read-Claims $tokenResponse.access_token
		Assert-Claims $claims $service.ClientId $service.Scopes $service.Audiences

		$unauthorizedScopes = @($service.Scopes) + @($service.Forbidden)
		$unauthorizedResponse = Request-Token $service.ClientId $secret $unauthorizedScopes -AllowInvalidScope
		if ($null -eq $unauthorizedResponse) {
			Write-Output "$($service.ClientId): unauthorized scope request rejected; allowed token claims verified."
		}
		else {
			$unauthorizedClaims = Read-Claims $unauthorizedResponse.access_token
			Assert-Claims $unauthorizedClaims $service.ClientId $service.Scopes $service.Audiences
			Write-Output "$($service.ClientId): unauthorized scope request excluded; allowed token claims verified."
		}

		Write-Output "$($service.ClientId): issuer, subject, expiry, audience(s), and allowed scopes verified; no credential or token output."
	}
	finally {
		$secret = $null
		$tokenResponse = $null
		$unauthorizedResponse = $null
	}
}
