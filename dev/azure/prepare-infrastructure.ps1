[CmdletBinding()]
param(
	[Parameter(Mandatory = $true)]
	[ValidateNotNullOrEmpty()]
	[string]$SubscriptionId
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$resourceGroup = 'rg-ctrleat-demo'
$location = 'canadacentral'
$vnetName = 'vnet-ctrleat'
$vnetPrefix = '10.0.0.0/16'
$acaSubnetName = 'snet-containerapps'
$acaSubnetPrefix = '10.0.0.0/24'
$acaDelegation = 'Microsoft.App/environments'
$postgresSubnetName = 'snet-postgres'
$postgresSubnetPrefix = '10.0.1.0/24'
$postgresDelegation = 'Microsoft.DBforPostgreSQL/flexibleServers'
$privateDnsZoneName = 'ctrleat.private.postgres.database.azure.com'
$dnsLinkName = 'vnet-ctrleat-link'

function Invoke-AzJson {
	param([Parameter(Mandatory = $true)][string[]]$Arguments)

	try {
		$output = & az @Arguments 2>&1
		$exitCode = $LASTEXITCODE
	}
	catch {
		throw "Azure CLI invocation failed: $($_.Exception.Message)"
	}

	if ($exitCode -ne 0) {
		$detail = (@($output | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine).Trim()
		throw "Azure CLI failed with exit code ${exitCode}: $detail"
	}

	$text = (@($output | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine).Trim()
	if ([string]::IsNullOrWhiteSpace($text)) {
		return $null
	}

	try {
		return $text | ConvertFrom-Json
	}
	catch {
		throw 'Azure CLI returned invalid JSON.'
	}
}

function Invoke-AzNone {
	param([Parameter(Mandatory = $true)][string[]]$Arguments)

	try {
		$output = & az @Arguments 2>&1
		$exitCode = $LASTEXITCODE
	}
	catch {
		throw "Azure CLI invocation failed: $($_.Exception.Message)"
	}

	if ($exitCode -ne 0) {
		$detail = (@($output | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine).Trim()
		throw "Azure CLI failed with exit code ${exitCode}: $detail"
	}
}

function Get-JsonProperty {
	param(
		[Parameter(Mandatory = $false)]$InputObject,
		[Parameter(Mandatory = $true)][string]$Name
	)

	if ($null -eq $InputObject) {
		return $null
	}
	$property = $InputObject.PSObject.Properties[$Name]
	if ($null -eq $property) {
		return $null
	}
	return $property.Value
}

function Get-OptionalResource {
	param([Parameter(Mandatory = $true)][string[]]$Arguments)

	try {
		return Invoke-AzJson -Arguments $Arguments
	}
	catch {
		if ($_.Exception.Message -match 'ResourceNotFound|was not found|could not be found|was not found in the resource group') {
			return $null
		}
		throw
	}
}

function Ensure-Subnet {
	param(
		[Parameter(Mandatory = $true)][string]$Name,
		[Parameter(Mandatory = $true)][string]$Prefix,
		[Parameter(Mandatory = $true)][string]$Delegation
	)

	$subnet = Get-OptionalResource -Arguments @(
		'network', 'vnet', 'subnet', 'show',
		'--resource-group', $resourceGroup,
		'--vnet-name', $vnetName,
		'--name', $Name,
		'--subscription', $SubscriptionId,
		'--output', 'json', '--only-show-errors'
	)

	if ($null -eq $subnet) {
		Write-Host "Creating missing subnet '$Name' ($Prefix, delegated to $Delegation)."
		$subnet = Invoke-AzJson -Arguments @(
			'network', 'vnet', 'subnet', 'create',
			'--resource-group', $resourceGroup,
			'--vnet-name', $vnetName,
			'--name', $Name,
			'--address-prefixes', $Prefix,
			'--delegations', $Delegation,
			'--subscription', $SubscriptionId,
			'--output', 'json', '--only-show-errors'
		)
	}

	$prefixes = @((Get-JsonProperty -InputObject $subnet -Name 'addressPrefixes') | Where-Object { -not [string]::IsNullOrWhiteSpace([string]$_) })
	$singlePrefix = [string](Get-JsonProperty -InputObject $subnet -Name 'addressPrefix')
	if ($prefixes.Count -eq 0 -and -not [string]::IsNullOrWhiteSpace($singlePrefix)) {
		$prefixes = @($singlePrefix)
	}
	$delegations = @((Get-JsonProperty -InputObject $subnet -Name 'delegations') | ForEach-Object { [string](Get-JsonProperty -InputObject $_ -Name 'serviceName') })
	if ($prefixes.Count -ne 1 -or $prefixes[0] -ne $Prefix -or $delegations -notcontains $Delegation) {
		throw "Existing subnet '$Name' is incompatible. Expected only prefix '$Prefix' and delegation '$Delegation'; found prefixes '$($prefixes -join ',')' and delegations '$($delegations -join ',')'. No existing subnet was changed."
	}

	return [string]$subnet.id
}

try {
	$subscription = Invoke-AzJson -Arguments @(
		'account', 'show', '--subscription', $SubscriptionId,
		'--output', 'json', '--only-show-errors'
	)
	if ([string]$subscription.id -ne $SubscriptionId) {
		throw 'Azure CLI returned a subscription different from the explicitly requested subscription.'
	}

	Write-Host "Selected Azure subscription: $($subscription.name) ($($subscription.id))."
	$confirmation = Read-Host "Type the subscription ID to confirm network changes in resource group '$resourceGroup'"
	if ($confirmation -cne $SubscriptionId) {
		throw 'Subscription confirmation did not match. No resources were changed.'
	}

	$requiredProviders = @(
		'Microsoft.Network',
		'Microsoft.App',
		'Microsoft.DBforPostgreSQL',
		'Microsoft.Storage'
	)
	foreach ($namespace in $requiredProviders) {
		$provider = Invoke-AzJson -Arguments @(
			'provider', 'show', '--namespace', $namespace,
			'--subscription', $SubscriptionId,
			'--query', 'registrationState', '--output', 'json', '--only-show-errors'
		)
		$registrationState = [string]$provider
		if ($registrationState -ne 'Registered') {
			throw "Required provider '$namespace' is '$registrationState'. Register it through your approved subscription process, then rerun this script. The script does not change subscription-level provider registrations."
		}
	}

	$group = Get-OptionalResource -Arguments @(
		'group', 'show', '--name', $resourceGroup,
		'--subscription', $SubscriptionId,
		'--output', 'json', '--only-show-errors'
	)
	if ($null -eq $group) {
		Write-Host "Creating missing resource group '$resourceGroup' in '$location'."
		Invoke-AzNone -Arguments @(
			'group', 'create', '--name', $resourceGroup,
			'--location', $location,
			'--subscription', $SubscriptionId,
			'--output', 'none', '--only-show-errors'
		)
	}
	else {
		$groupLocation = [string](Get-JsonProperty -InputObject $group -Name 'location')
		Write-Host "Reusing existing resource group '$resourceGroup' (Azure metadata location: $groupLocation); existing location is not changed."
	}

	$vnet = Get-OptionalResource -Arguments @(
		'network', 'vnet', 'show', '--resource-group', $resourceGroup,
		'--name', $vnetName, '--subscription', $SubscriptionId,
		'--output', 'json', '--only-show-errors'
	)
	if ($null -eq $vnet) {
		Write-Host "Creating missing virtual network '$vnetName' ($vnetPrefix)."
		$vnet = Invoke-AzJson -Arguments @(
			'network', 'vnet', 'create', '--resource-group', $resourceGroup,
			'--name', $vnetName, '--location', $location,
			'--address-prefixes', $vnetPrefix,
			'--subscription', $SubscriptionId,
			'--output', 'json', '--only-show-errors'
		)
		$vnet = Get-JsonProperty -InputObject $vnet -Name 'newVNet'
		if ($null -eq $vnet) {
			$vnet = Get-OptionalResource -Arguments @(
				'network', 'vnet', 'show', '--resource-group', $resourceGroup,
				'--name', $vnetName, '--subscription', $SubscriptionId,
				'--output', 'json', '--only-show-errors'
			)
		}
	}

	$addressSpace = Get-JsonProperty -InputObject $vnet -Name 'addressSpace'
	$vnetPrefixes = @((Get-JsonProperty -InputObject $addressSpace -Name 'addressPrefixes') | ForEach-Object { [string]$_ })
	if ($vnetPrefixes -notcontains $vnetPrefix) {
		throw "Existing VNet '$vnetName' does not contain required address range '$vnetPrefix'. No existing VNet was changed."
	}
	if ([string]$vnet.location -ine $location) {
		throw "Existing VNet '$vnetName' is in '$($vnet.location)', not '$location'. No existing VNet was changed."
	}

	$acaSubnetId = Ensure-Subnet -Name $acaSubnetName -Prefix $acaSubnetPrefix -Delegation $acaDelegation
	$postgresSubnetId = Ensure-Subnet -Name $postgresSubnetName -Prefix $postgresSubnetPrefix -Delegation $postgresDelegation

	$zone = Get-OptionalResource -Arguments @(
		'network', 'private-dns', 'zone', 'show',
		'--resource-group', $resourceGroup,
		'--name', $privateDnsZoneName,
		'--subscription', $SubscriptionId,
		'--output', 'json', '--only-show-errors'
	)
	if ($null -eq $zone) {
		Write-Host "Creating missing private DNS zone '$privateDnsZoneName'."
		$zone = Invoke-AzJson -Arguments @(
			'network', 'private-dns', 'zone', 'create',
			'--resource-group', $resourceGroup,
			'--name', $privateDnsZoneName,
			'--subscription', $SubscriptionId,
			'--output', 'json', '--only-show-errors'
		)
	}

	$link = Get-OptionalResource -Arguments @(
		'network', 'private-dns', 'link', 'vnet', 'show',
		'--resource-group', $resourceGroup,
		'--zone-name', $privateDnsZoneName,
		'--name', $dnsLinkName,
		'--subscription', $SubscriptionId,
		'--output', 'json', '--only-show-errors'
	)
	if ($null -eq $link) {
		Write-Host "Creating missing private DNS VNet link '$dnsLinkName' (registration disabled)."
		$link = Invoke-AzJson -Arguments @(
			'network', 'private-dns', 'link', 'vnet', 'create',
			'--resource-group', $resourceGroup,
			'--zone-name', $privateDnsZoneName,
			'--name', $dnsLinkName,
			'--virtual-network', $vnetName,
			'--registration-enabled', 'false',
			'--subscription', $SubscriptionId,
			'--output', 'json', '--only-show-errors'
		)
	}

	$linkedVnet = Get-JsonProperty -InputObject $link -Name 'virtualNetwork'
	$linkedVnetId = [string](Get-JsonProperty -InputObject $linkedVnet -Name 'id')
	$registrationEnabled = Get-JsonProperty -InputObject $link -Name 'registrationEnabled'
	if ($linkedVnetId -ine [string](Get-JsonProperty -InputObject $vnet -Name 'id') -or $registrationEnabled -ne $false) {
		throw "Existing DNS VNet link '$dnsLinkName' targets an unexpected VNet or has registration enabled. No existing link was changed."
	}

	$zoneId = [string](Get-JsonProperty -InputObject $zone -Name 'id')
	if ([string]::IsNullOrWhiteSpace($zoneId)) {
		throw "Private DNS zone '$privateDnsZoneName' has no resource ID."
	}

	Write-Host ''
	Write-Host 'Azure network resource IDs for Aspire parameters:'
	Write-Host "Parameters:aca-infrastructure-subnet-resource-id=$acaSubnetId"
	Write-Host "Parameters:postgres-delegated-subnet-resource-id=$postgresSubnetId"
	Write-Host "Parameters:postgres-private-dns-zone-resource-id=$zoneId"
	Write-Host ''
	Write-Host 'The script did not create an Azure Container Apps environment or PostgreSQL server.'
}
catch {
	Write-Error -Message "Azure network preparation stopped: $($_.Exception.Message)"
	throw
}
