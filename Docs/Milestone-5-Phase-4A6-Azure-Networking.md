# Milestone 5 — Phase 4A.6: Azure Networking and Deployment Preparation

## Scope and guardrails

This phase prepares executable instructions; it does not provision Azure, publish artifacts, deploy, run `initialize-cloud.ps1`, or run `prepare-infrastructure.ps1`. The AppHost remains the owner of the Azure Container Apps environment, PostgreSQL Flexible Server, managed identity/registry resources, and Azure Files-backed mount. The network script creates/reuses only the explicitly named resource group, VNet, subnets, private DNS zone, and DNS link. It never creates the ACA environment or PostgreSQL server.

Use a disposable subscription/resource group for evaluation. The cleanup command in this document deletes the entire `rg-ctrleat-demo` resource group and everything in it; do not run it if the group contains anything to retain.

## Prerequisites

- Azure CLI 2.x authenticated to the intended subscription (`az login`).
- Aspire CLI installed; this workspace was checked with Aspire CLI `17.0.0+2d325b13709752ba6d9a943635c5e2940a2530c0`; the AppHost packages are Aspire 17.0.1.
- .NET 10 SDK and Docker-compatible container build support.
- Permissions to create the requested network resources, configure the Aspire deployment, and assign required Azure roles. Aspire Azure integration documentation notes that deployment requires permissions for its generated role assignments.
- A secure secret store for all AppHost secret parameters. Do not put secret values in committed files or literal shell history.

## 1. Prepare Azure networking

From the repository root, confirm the account, explicitly confirm the chosen subscription, then run the script. It prompts for the subscription ID again before making any change. This script is documented but **must not be run as part of this phase**.

```powershell
az login
az account list --output table
$subscriptionId = '<subscription-guid>'
az account show --subscription $subscriptionId --output table
.\dev\azure\prepare-infrastructure.ps1 -SubscriptionId $subscriptionId
```

The script checks `Microsoft.Network`, `Microsoft.App`, `Microsoft.DBforPostgreSQL`, and `Microsoft.Storage` are registered. It does not register them; if a provider is not registered, use the approved subscription process and rerun. It creates the resource group in `canadacentral` only if missing, then creates the missing `vnet-ctrleat` (`10.0.0.0/16`), delegated subnets (`snet-containerapps` `10.0.0.0/24` for `Microsoft.App/environments`; `snet-postgres` `10.0.1.0/24` for `Microsoft.DBforPostgreSQL/flexibleServers`), private DNS zone `ctrleat.private.postgres.database.azure.com`, and a registration-disabled VNet link. Existing resources are validated; incompatible resources fail without being overwritten or deleted. The script prints resource IDs only, not credentials.

**Important ACA subnet check:** workload-profile ACA environments require an infrastructure subnet sized for the selected workload profile and minimum address-space requirements. The proposed `10.0.0.0/24` is larger than the documented minimum `/27` for a workload-profile environment, but verify the current requirements for the exact workload profile, region, and number of apps before applying. This AppHost adds an ACA environment with the default Consumption workload profile (no dedicated profile is configured). Preserve `Microsoft.App/environments` delegation and verify that the generated environment uses workload profiles and accepts the selected subnet. The script intentionally refuses to alter an existing VNet or subnet to force compatibility.

The PostgreSQL administrator login default in AppHost is `ctrleatadmin`, not the local-development `postgres`. Azure Flexible Server reserves `azure_superuser`, `azure_pg_admin`, `admin`, `administrator`, `root`, `guest`, and `public`; do not use these as the administrator login. `ctrleatadmin` avoids the documented reserved names. Confirm Azure's current username constraints for the selected server version before deployment. See [Azure Database for PostgreSQL server concepts](https://learn.microsoft.com/azure/postgresql/flexible-server/concepts-servers).

### Private network expectations

- PostgreSQL has public network access disabled and uses the delegated PostgreSQL subnet plus the linked private DNS zone.
- Ensure ACA workload subnet routing/DNS can reach the PostgreSQL delegated network and private DNS answer. Verify from the deployed ACA environment that the server FQDN resolves to the intended private address and TCP 5432 is reachable.
- Keep Azure Files private. Verify ACA environment storage networking and required Azure Files SMB/TCP 445 connectivity under the chosen storage firewall/private endpoint policy; do not make the share public.
- The network preparation script does not add NSGs, routes, public database access, ACA environments, or PostgreSQL servers.

## 2. Configure Aspire parameters

The exact AppHost parameter names are declared in `src/CtrlEat.AppHost/AppHost.cs`. The three resource IDs are printed by the network script. The installed Aspire 17.0.1 Azure configuration schema supports an exact `Azure:ResourceGroup` name and `Azure:AllowResourceGroupCreation`; use those instead of a prefix so the AppHost targets precisely `rg-ctrleat-demo`. Set the non-secret Azure deployment settings from the AppHost directory so the Aspire CLI can find them:

```powershell
Push-Location src/CtrlEat.AppHost
aspire secret set Azure:SubscriptionId $subscriptionId
aspire secret set Azure:ResourceGroup 'rg-ctrleat-demo'
aspire secret set Azure:AllowResourceGroupCreation true
aspire secret set Azure:Location 'canadacentral'
Pop-Location
```

Aspire's installed Azure integration package documents these settings. `Azure:AllowResourceGroupCreation` should be `true` because the network preparation script creates the explicitly named group first and Aspire then deploys into it; it does not grant extra Azure permissions. Inspect generated artifacts and confirm the target is exactly `rg-ctrleat-demo` before deploying.

Set the network resource IDs and PostgreSQL administrator username as AppHost user secrets (configuration keys consumed by the AppHost parameters):

```powershell
$acaSubnetId = '<script-output ACA infrastructure subnet resource ID>'
$postgresSubnetId = '<script-output PostgreSQL delegated subnet resource ID>'
$postgresDnsZoneId = '<script-output PostgreSQL private DNS zone resource ID>'
$postgresAdminUser = 'ctrleatadmin'

$env:CTRLEAT_ACA_SUBNET_ID = $acaSubnetId
$env:CTRLEAT_POSTGRES_SUBNET_ID = $postgresSubnetId
$env:CTRLEAT_POSTGRES_DNS_ID = $postgresDnsZoneId
dotnet user-secrets set --project src/CtrlEat.AppHost/CtrlEat.AppHost.csproj 'Parameters:postgres-admin-username' $postgresAdminUser
Remove-Variable acaSubnetId, postgresSubnetId, postgresDnsZoneId, postgresAdminUser
```

`aspire secret set` uses Aspire's protected local secret store. Use it for `Azure:SubscriptionId` too if local policy classifies subscription IDs as sensitive. The `dotnet user-secrets` entries above are local development secrets, not production secret distribution; provide production secrets only through the approved protected deployment input mechanism. Never check in user-secrets files, publish output secrets, parameter values containing passwords, or `appsettings` secrets.

Existing secret parameters must also be set securely: `razor-client-secret`, `recipe-ingredient-client-secret`, `storage-location-ingredient-client-secret`, `grocery-list-ingredient-client-secret`, `daily-meal-plan-dependency-client-secret`, `postgres-admin-password`, all seven `*-db-password` values, and `keycloak-admin-password`. Follow [Phase 2A](Milestone-5-Phase-2A-PostgreSQL.md) and [Phase 2B](Milestone-5-Phase-2B-Identity-Storage.md) for generation/rotation guidance. Use unique strong passwords and existing OIDC client-secret values where realm/client configuration must match. Do not run `aspire secret list` or print values into logs/screenshots.

## 3. Razor ingress modes and private staging

`src/CtrlEat.RazorClient/Program.cs` processes only `X-Forwarded-Proto`, accepts one proxy hop, and retains ASP.NET Core's known-network validation. Outside Development/Testing it requires explicit, syntactically valid CIDRs and rejects default routes. AppHost passes `aca-forwarded-headers-trusted-networks` to Razor. This setting is **not** the ACA VNet CIDR or Container Apps subnet by default; neither proves which immediate source addresses the ACA ingress proxy uses.

Razor ingress is private by default (`razor-public-ingress-enabled=false`) and is not included in published external endpoints. For an Azure Container Apps deployment that serves Razor publicly, use the explicit Azure HTTPS ingress mode. Configure the canonical public HTTPS origin (the exact origin users will visit, without a path or trailing route), enable both public ingress and Azure HTTPS mode, and provide only non-secret parameter values through protected local configuration:

```powershell
$razorOrigin = 'https://<public-aca-hostname>'
dotnet user-secrets set --project src/CtrlEat.AppHost/CtrlEat.AppHost.csproj 'Parameters:razor-public-origin' $razorOrigin
dotnet user-secrets set --project src/CtrlEat.AppHost/CtrlEat.AppHost.csproj 'Parameters:razor-public-ingress-enabled' 'true'
dotnet user-secrets set --project src/CtrlEat.AppHost/CtrlEat.AppHost.csproj 'Parameters:razor-azure-https-ingress-enabled' 'true'
Remove-Variable razorOrigin
```

The origin must be an absolute HTTPS origin on the default port, without credentials, path, query, fragment, wildcard or loopback host. The same validated origin configures Razor's allowed host and OIDC login/logout callback URLs, Keycloak redirect URIs, and the User API's exact CORS origin. AppHost sets `Authentication__ClientId=ctrleat-razor-client`, retains `Authentication__Audience=ctrleat-users` for User API, and retains the local React CORS origin `http://localhost:5173` in Development. Razor requires its API base URLs, OIDC authority/client ID/client secret, and HTTPS metadata validation in production; do not omit these deployment settings.

In this explicit mode, ACA ingress redirects HTTP to HTTPS (`AllowInsecure=false`) and is the only externally accessible Razor transport. `/health` and `/alive` remain available to internal ACA probes without the public Host restriction. Razor does not process forwarded headers in this mode, overrides ACA's automatic `ASPNETCORE_FORWARDEDHEADERS_ENABLED` setting to `false`, enforces secure authentication/correlation/nonce cookies, and avoids backend HTTPS redirection loops. Do not expose a separate container port or alternate public path to Razor.

Other production hosting can continue to use the existing trusted-proxy mode: it requires verified, non-default `aca-forwarded-headers-trusted-networks` CIDRs and processes only one `X-Forwarded-Proto` hop. A public Razor deployment using this legacy mode must supply CIDRs; do not use that mode for ACA TLS termination without verifying the immediate peer ranges. Never infer proxy trust from the ACA VNet/subnet CIDR or trust arbitrary forwarded headers.

Use the private first publish/deployment only as an isolated staging step. Discover the immediate peer ranges by either obtaining authoritative ACA ingress source ranges for the exact environment topology from Azure/platform networking support, or through a separately reviewed temporary diagnostic workload. The diagnostic workload must not be the Razor app or a user-facing endpoint, must not receive application secrets, and may report only the socket peer address (`RemoteIpAddress`) for a controlled request. Restrict its logs and remove the diagnostic workload after verification. Never infer proxy trust from the ACA VNet/subnet CIDR. Do not log forwarded header values, cookies, authorization headers, secrets, or user content. If stable, narrow ranges cannot be verified, keep Razor private and do not run `initialize-cloud.ps1` yet: Razor deliberately remains unhealthy without verified CIDRs.

If hosting publicly outside the explicit ACA HTTPS mode, after peer ranges have been verified, from the repository root set the trusted ranges first, then explicitly enable public Razor ingress. Use only the CIDRs confirmed for the immediate proxy peer; comma-separated values are supported. These commands alter local Aspire secret configuration only; they do not provision Azure:

```powershell
$trustedProxyCidrs = '<verified-cidr-1>,<verified-cidr-2>'
dotnet user-secrets set --project src/CtrlEat.AppHost/CtrlEat.AppHost.csproj 'Parameters:aca-forwarded-headers-trusted-networks' $trustedProxyCidrs
dotnet user-secrets set --project src/CtrlEat.AppHost/CtrlEat.AppHost.csproj 'Parameters:razor-public-ingress-enabled' 'true'
Remove-Variable trustedProxyCidrs
```

Re-publish and inspect the output, confirming Razor has external HTTPS-only ingress, the configured public origin matches the ingress hostname, and (in legacy mode only) trusted CIDRs are injected only into Razor. Identity Provisioner uses the same canonical public origin in Azure HTTPS mode, never an internal/private hostname. Do not route user traffic until initialization completes; keep Razor private if mode/origin configuration is incomplete. Revisit verified CIDRs after topology changes. Never disable forwarded-header checks in legacy mode or trust arbitrary forwarded headers.

## 4. Publish and inspect deployment artifacts (do not deploy in this phase)

Installed Aspire CLI help confirms `aspire publish --apphost <project> --output-path <path>` generates artifacts, and `aspire deploy` deploys an AppHost. The following private staging publish does not require the ACA ingress proxy CIDRs and keeps Razor private. These commands are operator instructions only; they were not run in this phase.

```powershell
dotnet user-secrets set --project src/CtrlEat.AppHost/CtrlEat.AppHost.csproj 'Parameters:razor-public-ingress-enabled' 'false'
aspire publish --apphost src/CtrlEat.AppHost/CtrlEat.AppHost.csproj --output-path .\artifacts\aspire-ctrleat
```

Before provisioning, inspect the generated Bicep/manifest and container configuration manually. Verify all of the following:

- Only Razor Pages and Keycloak have public ingress, HTTPS-only external endpoints, and correct HTTPS generated-host references. Keycloak management port 9000 is private.
- All six API resources, database/identity provisioning jobs, PostgreSQL, and health/management endpoints are private. PostgreSQL Flexible Server has public network access disabled.
- ACA environment is workload-profile based and uses the intended Consumption profile; the Container Apps infrastructure subnet is valid for this selected plan and region.
- PostgreSQL is attached to `snet-postgres` with the exact private DNS zone resource ID and no public access.
- Only User API receives the writable persistent Azure Files-backed volume at `/data/profile-pictures`.
- Razor-to-API service discovery uses Aspire resource references/internal HTTPS endpoints; no local hostnames, localhost callbacks, or hard-coded Azure names remain in cloud settings.
- Keycloak's public issuer and Razor's OIDC authority/callback URLs use HTTPS generated endpoint references. Database TLS verification remains enabled (`verify-full` for PostgreSQL client/JDBC configuration).
- `database-provisioner` and `identity-provisioner` are manual ACA Jobs. Confirm their prerequisites and dependency graph; no database resource depends on a job that itself waits for that database. Aspire `WaitForCompletion` on a manually triggered ACA Job is not the cloud startup gate.
- `dev/azure/initialize-cloud.ps1` provides the deliberate order: PostgreSQL ready, database job, Keycloak healthy/discovery, identity job, APIs in dependency order, then Razor. Confirm first deployment will not expose an app revision or allow a migration to run before this gate; this script cannot undo an early startup.
- No passwords, client secrets, tokens, storage credentials, private keys, or credentials in generated artifacts, command output, source, or committed files. Handle artifacts as sensitive until reviewed and securely remove them according to local policy.

If any item is unexpected, stop; do not proceed to deployment.

## 5. Deploy after trusted-proxy verification (not executed in this phase)

For explicit ACA HTTPS mode, configure the canonical origin and enable both Razor ingress parameters from Section 3, then inspect generated artifacts for external HTTPS-only ingress and the matching origin values. For legacy trusted-proxy hosting, keep Razor private until immediate peer CIDRs are verified. Deployment and initialization provision or modify deployed workloads and are **not** part of this preparation phase.

```powershell
aspire deploy --apphost src/CtrlEat.AppHost/CtrlEat.AppHost.csproj --environment Production
```

Use the exact Aspire version/configuration verified above and explicit subscription/region/resource group. Do not run `azd up` as an alternative unless separately approved. After deployment, keep generated endpoints non-serving until the initialization gate completes.

## 6. Initialize and check deployed resources (not executed in this phase)

After deployment and only after confirming generated names/IDs and the environment is isolated, run the existing initializer from the repository root. It prompts for actual Azure resource names; do not derive names from Aspire logical IDs.

```powershell
.\dev\azure\initialize-cloud.ps1 -ResourceGroup 'rg-ctrleat-demo'
```

The initializer deactivates active app revisions, waits for PostgreSQL readiness, runs the database Job, verifies Keycloak HTTPS discovery/issuer, runs the identity Job, then activates healthy APIs and Razor in order. It provisions no resources. Do not invoke it during Phase 4A.6.

Post-deployment checks, before serving traffic:

```powershell
az account show --query '{name:name,id:id}' --output table
az group show --name rg-ctrleat-demo --query '{name:name,location:location}' --output table
az network vnet show --resource-group rg-ctrleat-demo --name vnet-ctrleat --query '{id:id,addressSpace:addressSpace.addressPrefixes,subnets:subnets[].{name:name,prefix:addressPrefix,delegations:delegations[].serviceName}}' --output json
az network private-dns link vnet show --resource-group rg-ctrleat-demo --zone-name ctrleat.private.postgres.database.azure.com --name vnet-ctrleat-link --query '{vnet:virtualNetwork.id,registrationEnabled:registrationEnabled,state:virtualNetworkLinkState}' --output json
az postgres flexible-server list --resource-group rg-ctrleat-demo --query '[].{name:name,state:state,publicNetworkAccess:network.publicNetworkAccess}' --output table
az containerapp list --resource-group rg-ctrleat-demo --query '[].{name:name,external:properties.configuration.ingress.external,fqdn:properties.configuration.ingress.fqdn}' --output table
az containerapp job list --resource-group rg-ctrleat-demo --query '[].{name:name,triggerType:properties.configuration.triggerType}' --output table
```

Confirm PostgreSQL `publicNetworkAccess` is Disabled, private DNS resolves correctly from ACA, only Razor/Keycloak are externally reachable, Keycloak management remains private, and both jobs are Manual. Inspect ACA environment/workload profile, VNet subnet, Azure Files volume/share private networking, and User API mount. Confirm `/data/profile-pictures` is writable by the User API runtime identity and uploads survive a container restart using the Phase 4A.5 test procedure. Confirm trusted ingress proxy CIDRs against observed platform peer addresses and update/re-publish safely before user traffic.

## 7. Remove the disposable Azure resource group after evaluation (not executed in this phase)

First verify the selected subscription and that the resource group contains only disposable evaluation infrastructure. This is destructive and permanently removes all resources/data in the group.

```powershell
az account show --query '{name:name,id:id}' --output table
az group show --name rg-ctrleat-demo --output table
# Run only after separately confirming the group is disposable and contains no needed data:
az group delete --name rg-ctrleat-demo --yes --no-wait
```

Do not run this command if any resource, database, file share, logs, or data must be retained. Do not delete local files or data as part of this workflow.

## Validation performed for this phase

PowerShell syntax must be parsed without invoking the script body. The Azure preparation script, Aspire publish, Aspire deploy, initializer, and cloud checks are intentionally not executed as part of this phase. Required repository validation is strict build, full existing test suite, and `git diff --check`.
