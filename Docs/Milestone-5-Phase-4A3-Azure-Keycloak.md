# Milestone 5 Phase 4A.3 — Azure Keycloak and Cloud Initialization

## Scope
This phase prepares cloud identity endpoints and explicit ACA initialization gates. It does not provision Azure resources, deploy workloads, buy domains, change application behavior, delete local data, or introduce Azure Files.

## Local behavior
Local Aspire keeps Keycloak 26.8.1 `start-dev --import-realm`, port 8083, the read-only authoritative realm JSON mount, local callback/issuer values, PostgreSQL keycloak database, and `ctrleat-postgres-data` volume. Publish-only Azure Job annotations do not change local `WaitFor`/`WaitForCompletion` behavior.

## Generated hostnames, HTTPS and Keycloak
No custom domain or purchased certificate is required. AppHost uses Aspire deployment-time host references for the Keycloak and Razor `http` endpoints and prefixes those host values with `https://`; it does not assume Azure resource names equal Aspire logical IDs. ACA exposes generated runtime values such as `CONTAINER_APP_NAME` and `CONTAINER_APP_ENV_DNS_SUFFIX`, but those are not hard-coded in place of deployment endpoint references.

Keycloak uses production startup, strict hostname, `KC_HTTP_ENABLED=true` only for ingress-to-container traffic, and `KC_PROXY_HEADERS=xforwarded`. Only its application HTTP endpoint is external. Management health port 9000 remains private. ACA ingress must enforce HTTPS. The shared issuer is `https://<generated-keycloak-fqdn>/realms/ctrl-eat`.

`dev/user-identity/Dockerfile` is based on Keycloak 26.8.1, imports the authoritative realm, prebuilds PostgreSQL support, and contains no credentials or deployment hostname. JDBC TLS remains `sslmode=verify-full`; verify the Azure PostgreSQL CA chain is trusted by the Keycloak/JVM trust store. Do not weaken certificate or hostname verification.

## Exact Razor OIDC callbacks
In publish mode, IdentityProvisioner sets and then GET-verifies the persisted `ctrleat-razor-client` values:

- Redirect URI: `https://<generated-razor-fqdn>/signin-oidc`
- Web origin: `https://<generated-razor-fqdn>`
- Post-logout redirect: `https://<generated-razor-fqdn>/signout-callback-oidc`

No wildcards or loopback production URLs are accepted. Local realm callbacks and Razor default callback paths remain unchanged.

For ACA public Razor hosting, use the explicit Azure HTTPS ingress mode and the canonical public origin described in [Phase 4A.6](Milestone-5-Phase-4A6-Azure-Networking.md). ACA ingress enforces HTTPS; Razor pins host and OIDC callbacks to that origin and does not process forwarded headers in this mode. Other production hosting retains the one-hop `X-Forwarded-Proto` trust path with required verified `ForwardedHeaders:KnownIPNetworks` values. Never trust arbitrary forwarded headers or `0.0.0.0/0`/`::/0`.

## Manual ACA jobs and deployment order
Aspire 17.0.1 supports `.PublishAsAzureContainerAppJob()`; jobs default to **Manual** trigger. AppHost publishes `database-provisioner` and `identity-provisioner` as manual jobs only in publish mode. Aspire `WaitForCompletion` does not start these cloud jobs or guarantee cloud execution ordering.

After the resources and app revisions are deployed, run `dev/azure/initialize-cloud.ps1`. It discovers resources in the specified resource group and prompts for each role, or accepts actual deployed names through `-ResourceNames`; it never derives Azure names from Aspire IDs. The script does not deploy or provision resources.

The script performs this bounded, fail-fast sequence:

1. Resolve actual resource names and capture each app's latest revision.
2. Deactivate currently active Keycloak, API, and Razor revisions. ACA can auto-start apps during initial deployment; the script deactivates them before proceeding. This cannot undo work already performed before the script started, so the initial environment must be treated as non-serving.
3. Poll PostgreSQL Flexible Server state until `Ready`.
4. Start the database Job; capture its execution name and poll that exact execution until `Succeeded`.
5. Activate Keycloak only after database provisioning; wait for its revision health and HTTPS OIDC discovery, and verify the discovery issuer matches its generated FQDN.
6. Start the identity Job and wait for that exact execution to succeed, including persisted callback verification.
7. Activate and await healthy revisions in dependency order: Ingredient, Recipe, Storage Location, Grocery List, Daily Meal Plan, User.
8. Activate Razor last and await its revision health and HTTPS `/health` endpoint.

Azure CLI failures, unhealthy revisions, failed jobs, missing endpoints, issuer mismatch, or timeouts abort the sequence. Timeouts are bounded and the exact running job execution is asked to stop. The script does not print passwords, tokens, or Azure secret values and has not been executed.

Example using actual Azure resource names; omitting `-ResourceNames` prompts for selections:

```powershell
$resources = @{
	Postgres = '<actual-postgresql-server-name>'
	DatabaseProvisionerJob = '<actual-database-job-name>'
	Keycloak = '<actual-keycloak-containerapp-name>'
	IdentityProvisionerJob = '<actual-identity-job-name>'
	IngredientApi = '<actual-ingredient-app-name>'
	RecipeApi = '<actual-recipe-app-name>'
	StorageLocationApi = '<actual-storage-location-app-name>'
	GroceryListApi = '<actual-grocery-list-app-name>'
	DailyMealPlanApi = '<actual-daily-meal-plan-app-name>'
	UserApi = '<actual-user-app-name>'
	RazorClient = '<actual-razor-containerapp-name>'
}
.\dev\azure\initialize-cloud.ps1 -ResourceGroup '<actual-resource-group>' -ResourceNames $resources
```

The script requires an authenticated Azure CLI context and permissions to inspect PostgreSQL/ACA resources, run/inspect jobs, and activate/deactivate revisions. It calls no `azd`, Bicep deployment, or Azure resource-creation commands.

## Remaining infrastructure blockers before deployment
- Provide the ACA infrastructure subnet, PostgreSQL delegated subnet, and private DNS zone resource IDs; verify private reachability and DNS from ACA to PostgreSQL.
- Configure the Razor canonical public HTTPS origin and explicit HTTPS ingress mode; use trusted proxy CIDRs only for non-ACA or legacy hosting.
- Verify Azure PostgreSQL CA trust in Keycloak/JVM and application PostgreSQL clients while retaining `verify-full`.
- Supply all existing secret parameters using a protected secret source.
- Ensure the resource group contains the deployed server, both manual jobs, and apps with usable revisions. Keycloak and Razor require public HTTPS ingress; Keycloak management port 9000 must stay private.
- An initial deployment may start APIs before this script can deactivate them. The script gates subsequent activation but cannot reverse an early API startup or migration. A first-release deployment path that creates API revisions inactive is still required if strict prevention of any pre-gate startup is mandatory.
- No custom domain is required. Do not serve user traffic until the initialization sequence and issuer/callback checks pass.

No Azure resource was provisioned or deployed; the initialization script was not run.
