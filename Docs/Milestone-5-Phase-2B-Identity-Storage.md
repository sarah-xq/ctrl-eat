# Milestone 5 Phase 2B — Identity and Profile Picture Storage

## Scope and status

Aspire now orchestrates the local Keycloak 26.8.1 instance alongside the existing PostgreSQL server. The checked-in `dev/user-identity/ctrl-eat-realm.json` is the authoritative local realm definition. `reference-realm.json` is not imported. The existing Compose Keycloak instance and its `identity-data` volume are unchanged and remain available on port 8082.

This phase does not migrate existing users or profile pictures. User ownership continues to be keyed by the validated token issuer and subject. A `DemoUser` created in the Aspire-managed realm has a new identity, even if its username matches an account in the external Keycloak realm.

## Aspire resources and startup ordering

| Resource | Purpose |
|---|---|
| `postgres` | Existing PostgreSQL server and persistent `ctrleat-postgres-data` volume; unchanged. |
| `keycloak-db` | The `keycloak` database, isolated from the six API databases. |
| `database-provisioner` | Idempotently ensures all seven databases and roles/ACLs. |
| `keycloak` | `quay.io/keycloak/keycloak:26.8.1`, fixed local HTTP port 8083, mounted realm JSON. |
| `identity-provisioner` | Waits for Keycloak readiness, reconciles the five confidential client secrets, then verifies realm/client/token settings. |

The database provisioner receives the PostgreSQL administrator connection and the seven application-role passwords. Keycloak receives only `keycloak_app` credentials and connects to the PostgreSQL container at `postgres:5432` (not to its own `localhost`). Keycloak waits for successful database provisioning. Its readiness probe uses `/health/ready` on the management interface at port 9000; that endpoint is marked non-external and is not the public Keycloak endpoint.

The identity provisioner uses the `admin` bootstrap account only. The admin password is injected into Keycloak for bootstrap and into the one-shot provisioner; it is not passed to any API or Razor. The six APIs and Razor wait for identity provisioning to exit successfully. No dependency points from Keycloak or the provisioner back to a business API, so this ordering has no startup cycle.

On an empty Keycloak database, `KC_BOOTSTRAP_ADMIN_USERNAME` and `KC_BOOTSTRAP_ADMIN_PASSWORD` create the initial administrator and `--import-realm` imports the mounted realm. Keycloak does not re-import/overwrite an already existing realm on subsequent starts, and the bootstrap variables do not reset an existing administrator password. The provisioner does run again: it uses the configured current admin password, reapplies the five configured client secrets, and verifies the live configuration. Keep `keycloak-admin-password` aligned with the existing admin account; changing the AppHost secret alone does not rotate an account stored in PostgreSQL.

## AppHost parameters and secret setup

The existing client secret parameters remain unchanged and must contain the same values already issued for these clients:

- `razor-client-secret` → `ctrleat-razor-client`
- `recipe-ingredient-client-secret` → `ctrleat-recipes-service`
- `storage-location-ingredient-client-secret` → `ctrleat-storage-locations-service`
- `grocery-list-ingredient-client-secret` → `ctrleat-grocery-lists-service`
- `daily-meal-plan-dependency-client-secret` → `ctrleat-daily-meal-plans-service`

Do not regenerate these client secrets. The identity provisioner synchronizes each configured value through the Keycloak Admin API, checks its stored value without printing it, and requests client-credentials tokens for the four service clients. It validates their issuer, subject, exact requested scopes, and audiences. It also checks all seven clients, their flow configuration and scope assignments, the fourteen required scopes, and all twelve API audience mappers.

The two new secret parameters are:

- `keycloak-db-password` — the password for the least-privilege PostgreSQL role `keycloak_app`.
- `keycloak-admin-password` — a separate Keycloak bootstrap/admin password, used only by the Keycloak container and identity provisioner.

The existing PostgreSQL secret parameters remain required: `postgres-admin-password`, `ingredients-db-password`, `recipes-db-password`, `storage-locations-db-password`, `grocery-lists-db-password`, `daily-meal-plans-db-password`, and `users-db-password`. The AppHost User Secrets ID is `dd7f1b9c-59c5-4e1d-9e60-e72b6f040bc0`.

Create new random values without putting a literal secret in command history (run once per new parameter):

```powershell
$secret = [Convert]::ToHexString([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
dotnet user-secrets set --project src/CtrlEat.AppHost/CtrlEat.AppHost.csproj 'Parameters:keycloak-db-password' $secret
Remove-Variable secret
```

Repeat with `Parameters:keycloak-admin-password`. Set all the existing PostgreSQL parameters as documented in [Phase 2A](Milestone-5-Phase-2A-PostgreSQL.md), preserving existing client-secret values. Keep User Secrets local and protected; never commit them, print secret values, or share `user-secrets list` output.

## Start and administer local Aspire identity

1. Start Docker Desktop or another compatible container engine.
2. Confirm all required AppHost User Secrets are configured.
3. Run from the solution root:

   ```powershell
   dotnet run --project src/CtrlEat.AppHost/CtrlEat.AppHost.csproj
   ```

4. In the Aspire dashboard, wait for PostgreSQL, `database-provisioner`, Keycloak readiness, and successful `identity-provisioner` completion before expecting APIs or Razor to start.
5. The Aspire Keycloak issuer and Admin Console are `http://localhost:8083/realms/ctrl-eat` and `http://localhost:8083/admin/`. The initial console username is `admin`; use the secret stored as `keycloak-admin-password`.

The Compose instance remains on `http://localhost:8082`. Both instances may be running because the Aspire port is 8083. To stop the old Compose service without deleting its data, run:

```powershell
docker compose -f dev/user-identity/compose.yaml stop identity
```

`stop` preserves its container and volume. Do not use `down -v`, remove the container volume, or copy its database into Aspire PostgreSQL. Restart it with `docker compose -f dev/user-identity/compose.yaml up -d identity` when needed.

### Create a fresh demonstration account

In the Aspire Admin Console, select the `ctrl-eat` realm, open **Users → Add user**, and create an enabled user named `DemoUser` (set a unique email if desired). Save the user, open **Credentials → Set password**, choose a non-production demonstration password, and disable **Temporary** if the local login should not require a password change. Sign in through the Razor client with that user. Do not reuse a real account password.

### Local authentication verification

- Run `.\dev\user-identity\verify-realm.ps1` from the repository root to verify the checked-in realm, exact redirect allowlists, scope assignments, and audience mapper declarations.
- Run `.\dev\user-identity\verify-service-token-claims.ps1` to exercise the four service clients against port 8083. It prompts for each client secret and does not print tokens or secrets. To check the untouched Compose instance instead, pass `-KeycloakBaseUrl http://localhost:8082`.
- Use the Razor HTTPS launch URL `https://localhost:60627` (or its existing HTTP development alternative `http://localhost:60628`). The realm already lists the exact `/signin-oidc` callback and `/signout-callback-oidc` logout callback for these URLs; no wildcard redirect is used. Confirm login/logout with `DemoUser`, then verify API calls succeed with the expected scopes and audiences.
- The Aspire authority override is `http://localhost:8083/realms/ctrl-eat` for all APIs and Razor. Standalone appsettings remain on port 8082, so the existing Compose Keycloak remains usable for independent SQLite project startup.

These are instructions, not evidence of live Keycloak or browser verification; manual Aspire and browser checks remain to be performed.

## Profile picture persistence and security

The User API's `ProfilePictures:StoragePath` remains configurable. Aspire sets it to the current user's application-data directory under `CtrlEat/profile-pictures` (for example, `%LOCALAPPDATA%\CtrlEat\profile-pictures` on Windows). This is a host path because Aspire runs User.Api as a local .NET project; a container mount would not persist files for that host process. The path is outside the repository and `wwwroot` and survives AppHost restarts. The User database continues to store the picture's opaque storage key, format, and byte count.

JPEG, PNG, and WebP are decoded with SkiaSharp 4.159.0; content type must match the decoded image. Uploads remain limited to 5 MiB, images are limited to 4096 pixels per dimension and 16,777,216 pixels overall, and animated/multi-frame pictures are rejected. The project includes the Windows and Linux native runtime assets.

Every new object receives a unique private storage key. The API writes the new file, commits its metadata, and only then deletes the old object. If metadata persistence fails, it attempts to delete only the uncommitted new object; cleanup errors are logged without exposing credentials and cannot delete the committed prior picture. Existing legacy 64-hex storage keys remain readable.

To verify local persistence manually, upload an image as `DemoUser`, record only a non-sensitive filename/hash for your own check, stop AppHost normally, and start it again. The same account should still retrieve the image. Do not remove the application-data folder. Automated tests cover valid JPEG/PNG/WebP data, malformed and unsupported formats, oversize uploads, dimensions/frame count, account isolation, cache headers, failed metadata updates, and successful same-format replacement.

## Database credential isolation

The seventh database/role pair is `keycloak` / `keycloak_app`. The provisioner revokes public and cross-database `CONNECT` permissions and grants each role access only to its own database. Keycloak never receives `postgres-admin-password`; business APIs do not receive Keycloak credentials. Follow the seven-role ACL matrix and connection-denial checks in [Phase 2A](Milestone-5-Phase-2A-PostgreSQL.md), including verifying that `keycloak_app` has no administrator flags and cannot connect to API databases. Do not delete, reset, or replace the existing `ctrleat-postgres-data` volume for this phase.

For independent SQLite startup, run an API directly with its existing project configuration, for example `dotnet run --project src/User.Api/User.Api.csproj`, and use the external Keycloak issuer on port 8082. This phase preserves SQLite defaults, settings, and migrations; Aspire alone overrides the authority and database provider.

## Azure deployment requirements — not performed

The local AddContainer resource, host port, realm bind mount, local issuer, bootstrap secret handling, and host application-data directory are not automatically deployable to Azure. No Azure resource or deployment is created by this phase.

Before Azure deployment:

- Build and test a Keycloak 26.8.1 production image containing `ctrl-eat-realm.json` at `/opt/keycloak/data/import/` and use production `start --import-realm` configuration. Use a secure, deployment-compatible one-shot provisioning job for client secrets; source them from an approved secret store and never bake them into the image or realm file.
- Set Keycloak's public HTTPS hostname and proxy-header mode for Azure Container Apps ingress. Restrict trusted forwarded headers to the actual ingress/proxy path in Razor and any affected services. The public issuer must be identical in all API validation settings and emitted tokens; it must not be localhost. Use an internal route for service-to-service token requests only if discovery still advertises and tokens retain the same public issuer.
- Configure exact production Razor HTTPS redirect and logout callback URIs on `ctrleat-razor-client` (the production Razor hostname plus `/signin-oidc` and `/signout-callback-oidc`). Do not use unrestricted wildcard redirects. Review HTTPS metadata and secure cookies.
- Mount private Azure Files storage for User.Api at a fixed path such as `/mnt/profile-pictures`, grant only the User.Api workload access, and set `ProfilePictures:StoragePath=/mnt/profile-pictures`. Do not expose the share or files publicly.
- Supply Keycloak bootstrap/provisioning, five client, PostgreSQL administrator and seven role credentials via a protected deployment secret mechanism; define rotation and recovery. Configure private PostgreSQL networking, TLS, backups, controlled schema migration, and deployment readiness separately.

Local readiness does not prove Azure hostname, proxy, storage, network, secret, or image behavior. Validate those deployment-specific settings before publishing.
