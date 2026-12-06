# Ctrl+Eat

Ctrl+Eat is a .NET 10 meal-planning application built from independently runnable service APIs, a Razor Pages client, and a local Aspire application host.

## Solution architecture

- Six service APIs: Ingredient, Recipe, StorageLocation, GroceryList, DailyMealPlan, and User. Each has its own Domain and Data project and service-owned database.
- SQLite migrations live in each service's Data project; PostgreSQL migrations are maintained in separate provider-specific migration projects.
- `CtrlEat.AppHost` orchestrates the local APIs, Razor client, PostgreSQL, Keycloak, and provisioners. `CtrlEat.ServiceDefaults`, `CtrlEat.Contracts`, `CtrlEat.DatabaseProvisioner`, and `CtrlEat.IdentityProvisioner` provide shared hosting, DTO, and local provisioning support.
- `CtrlEat.RazorClient` is the unified Razor Pages frontend. `DailyMealPlan.Client` remains available as a separate client.
- `tests/` contains the modern API, domain, data, integration, and Razor client test projects.

The former root-level monolith and `CtrlEat.Tests` project have been removed. See [Milestone 5 Legacy Cleanup](Docs/Milestone-5-Legacy-Cleanup.md) for removed files, test coverage mapping, and test-count changes.

## Prerequisites

- .NET 10 SDK
- Docker Desktop or another compatible container engine
- Aspire AppHost secrets configured locally (see [Phase 2A](Docs/Milestone-5-Phase-2A-PostgreSQL.md) and [Phase 2B](Docs/Milestone-5-Phase-2B-Identity-Storage.md))

## Start the Aspire application

From the repository root, configure the required AppHost User Secrets, then run:

```powershell
dotnet run --project src/CtrlEat.AppHost/CtrlEat.AppHost.csproj
```

The required parameter names (values must be stored locally, not committed) are:

```text
razor-client-secret
recipe-ingredient-client-secret
storage-location-ingredient-client-secret
grocery-list-ingredient-client-secret
daily-meal-plan-dependency-client-secret
postgres-admin-password
ingredients-db-password
recipes-db-password
storage-locations-db-password
grocery-lists-db-password
daily-meal-plans-db-password
users-db-password
keycloak-db-password
keycloak-admin-password
```

Wait for the PostgreSQL and identity provisioners to complete in the Aspire dashboard before using the APIs or client. See [Phase 2B](Docs/Milestone-5-Phase-2B-Identity-Storage.md) for setup, secrets, persistent storage, and local identity details.

## Start an API independently

dotnet run --project src/User.Api/User.Api.csproj
Run one API from the repository root in its own terminal. Independent API configuration uses SQLite by default; APIs that call another service also need their local Keycloak client credentials.

- Ingredient: `dotnet run --project src/Ingredient.Api/Ingredient.Api.csproj`
- User: `dotnet run --project src/User.Api/User.Api.csproj`

For APIs that require a confidential client secret, use the secure prompt script:

```powershell
.\dev\user-identity\run-with-client-secret.ps1 -Application Recipe
.\dev\user-identity\run-with-client-secret.ps1 -Application StorageLocation
.\dev\user-identity\run-with-client-secret.ps1 -Application GroceryList
.\dev\user-identity\run-with-client-secret.ps1 -Application DailyMealPlan
```

The script prompts for the secret without adding it to command history. Start the standalone Keycloak Compose service when needed with `docker compose -f dev/user-identity/compose.yaml up -d`; it preserves its existing data volume. For configuration and API-specific details, see [Phase 1](Docs/Milestone-5-Phase-1-Aspire.md), [Phase 2A](Docs/Milestone-5-Phase-2A-PostgreSQL.md), [Phase 2B](Docs/Milestone-5-Phase-2B-Identity-Storage.md), and [local identity instructions](dev/user-identity/README.md).
