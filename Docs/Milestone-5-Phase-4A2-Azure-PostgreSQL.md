# Milestone 5 Phase 4A.2 — Azure PostgreSQL Configuration

## Status: configured in AppHost; isolated Azure validation remains outstanding

Aspire 17.0.1 Azure PostgreSQL integration is configured with password authentication, Burstable Standard_B1ms, 32-GB storage, private networking, and public access disabled. Subnet and private DNS resource IDs are deployment parameters. No Azure resource has been provisioned; quota, regional availability, managed-admin compatibility, and cloud connectivity remain unverified.

Local Aspire retains its PostgreSQL container, persistent ctrleat-postgres-data volume, and seven databases. SQLite behavior and existing API role boundaries remain unchanged. No local data or volumes were deleted.

## Database credentials and TLS

The seven existing database/application roles remain ingredients/ingredients_app, recipes/recipes_app, storage_locations/storage_locations_app, grocery_lists/grocery_lists_app, daily_meal_plans/daily_meal_plans_app, users/users_app, and keycloak/keycloak_app. Only the database provisioner receives administrator credentials; each workload gets only its own application credentials.

Connection-string helpers omit TLS for the local container and use Ssl Mode=VerifyFull for Azure PostgreSQL connections. Cloud Keycloak uses JDBC sslmode=verify-full. Verify the managed server certificate chain and hostname validation on an isolated private server; do not disable certificate verification.

## Remaining verification

Azure Flexible Server managed administrator privileges for database/role creation and ACL management must be proven in an isolated test environment. Verify private DNS/routing, port 5432 reachability, private-only access, TLS success and failure cases, role isolation, provisioning idempotence, and migrations before enabling workloads. Database/schema migration jobs are not implemented in this phase.

No Azure resources were provisioned, and no deployment command was run.
