# Milestone 5 Phase 4A — Azure Hosting Foundation

## Status

The AppHost now references `Aspire.Hosting.Azure.AppContainers` at the same `17.0.1` version as the existing Aspire packages and declares `AddAzureContainerAppEnvironment("aca-env")` as its Azure deployment target. The target is declarative: no Azure resources have been created and no deployment has been run.

For Container Apps, Razor and Keycloak are marked with `WithExternalHttpEndpoints()`. Their external endpoints are intended to be the public HTTPS frontend and authentication endpoint. The six APIs are not marked external and remain internal to the Container Apps environment. Keycloak's management endpoint remains explicitly non-external. PostgreSQL and its management access are not configured as public endpoints.

The local Aspire graph, ports, resource dependencies, database container, volume, and local issuer configuration are unchanged. Continue to start the local environment with:

```powershell
dotnet run --project src/CtrlEat.AppHost/CtrlEat.AppHost.csproj
```

This change does not establish a cloud Keycloak hostname or make the cloud application usable yet. The local Keycloak and application configuration still use localhost addresses.

## Azure resources and sizing notes

A complete deployment is expected to need an Azure Container Apps environment and app workloads for Razor, Keycloak, and the six APIs, plus one-shot database and identity provisioning workloads. It will also need a private PostgreSQL service, a container registry for production images, a protected secret source, and private profile-picture file storage. Observability and network resources will depend on the selected Azure topology.

Azure Database for PostgreSQL Flexible Server at Burstable B1MS with 32 GB storage was not evaluated in this scoped change. No Aspire PostgreSQL Azure integration was added, no region or Azure for Students quota was checked, and no price or capacity is guaranteed. Treat that SKU and storage size as a proposal to validate against the target region and subscription before implementation. No Azure resources were provisioned.

## Remaining deployment blockers

1. **Production images and Keycloak realm import:** AppHost currently starts Keycloak 26.8.1 with `start-dev`, a local realm bind mount, and local bootstrap configuration. Build and validate a production Keycloak image/configuration using `start` and the checked-in realm definition, without embedding any credentials. Build/publish Linux images for all application workloads and verify their .NET 10 runtime configuration.
2. **Public OIDC issuer and browser callbacks:** Replace the cloud runtime's localhost authority with the stable public HTTPS Keycloak issuer. Configure Keycloak's hostname and trusted proxy-header behavior for Container Apps ingress, ensure discovery metadata and issued token `iss` match the authority used by the APIs, and configure exact HTTPS Razor redirect/logout callback URIs (including `/signin-oidc` and `/signout-callback-oidc`). Validate secure cookies and HTTPS metadata. Preserve the existing local issuer path.
3. **Secret delivery and synchronization:** Existing client secrets are distinct secret AppHost parameters and the identity provisioner synchronizes them into Keycloak. Design cloud secret injection through an approved protected store and identity mechanism; keep secret values out of images, realm JSON, source, and committed settings. Define rotation and recovery for the Keycloak administrator, client, PostgreSQL administrator, and database-role secrets.
4. **Database provisioning and privilege compatibility:** The current provisioner issues `CREATE DATABASE`, `CREATE ROLE`, `ALTER ROLE`, database ACL revocations/grants, and per-database schema ACL changes using an administrator connection. Validate every operation under the managed PostgreSQL administrator's actual privileges before using Flexible Server; do not assume superuser rights. Retain the seven databases, seven least-privilege application roles, database isolation, and PostgreSQL migration assemblies. Configure and test certificate-validated TLS for application and provisioning connections. Use a coordinated migration job/release step rather than allowing every API replica to migrate at startup.
5. **Provisioning jobs and ordering:** Convert the current project-based database and identity provisioners into deployment-compatible one-shot workloads. Supply only the required secret set to each job. Ensure the database is reachable before database provisioning, Keycloak starts only after its database is ready, identity provisioning waits for Keycloak readiness and the public issuer configuration, and APIs/Razor start only after both provisioning jobs complete successfully. Confirm retries and failure handling do not start dependent workloads prematurely.
6. **Azure Files profile-picture persistence:** Replace the host-local application-data path with a private Azure Files mount at a fixed container path such as `/mnt/profile-pictures`, mounted only into User.Api. Set `ProfilePictures:StoragePath` accordingly and verify file permissions, persistence, replacement/cleanup behavior, and multi-replica access. Do not make the share publicly accessible.
7. **Linux SkiaSharp runtime:** The current documentation records Windows and Linux SkiaSharp runtime assets, but the eventual Linux image still needs a container-level verification that the native Skia library loads and JPEG/PNG/WebP processing works. Add any required Linux native asset or OS dependency only if that test demonstrates it is missing.
8. **Cloud service discovery and ingress:** Validate that Aspire's current `https+http://` references resolve to the private Container Apps endpoints and correct target ports for all six APIs. Confirm only Razor and Keycloak are externally reachable, API-to-API and API-to-identity traffic remains internal where appropriate, and Keycloak's port 9000 management endpoint is never public.

## Validation and next task

No `aspire deploy`, `azd up`, Azure provisioning, CI, or branch/commit operation is part of this phase. The next implementation task should first resolve Azure PostgreSQL Flexible Server integration and provisioner compatibility (including B1MS/32 GB availability, database/role ACL permissions, private networking, and TLS), without replacing local PostgreSQL or SQLite support. Then the production Keycloak/secret and workload-job changes can be designed against the selected database and public issuer.
