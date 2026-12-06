# Milestone 5 Phase 1: Aspire Foundation

## Local AppHost startup

Run Keycloak separately at `http://localhost:8082`; Phase 1 does not orchestrate or modify it. Configure the five AppHost secret parameters through Visual Studio:

1. In Solution Explorer, right-click `CtrlEat.AppHost` and select **Manage User Secrets**.
2. Under the `Parameters` object in the opened user-secrets JSON, add one entry for each exact parameter name below. Replace local placeholders with the corresponding Keycloak confidential client secret; do not put values in committed files, launch profiles, terminal history, or logs.
3. Keep the User Secrets file outside the repository and do not commit it.

The keys are `Parameters:razor-client-secret`, `Parameters:recipe-ingredient-client-secret`, `Parameters:storage-location-ingredient-client-secret`, `Parameters:grocery-list-ingredient-client-secret`, and `Parameters:daily-meal-plan-dependency-client-secret`.

| Aspire parameter | Resource | Injected configuration key | Keycloak client |
|---|---|---|---|
| `razor-client-secret` | `razor-client` | `Authentication__ClientSecret` | `ctrleat-razor-client` |
| `recipe-ingredient-client-secret` | `recipe` | `IngredientApi__ClientSecret` | `ctrleat-recipes-service` |
| `storage-location-ingredient-client-secret` | `storage-location` | `IngredientApi__ClientSecret` | `ctrleat-storage-locations-service` |
| `grocery-list-ingredient-client-secret` | `grocery-list` | `IngredientApi__ClientSecret` | `ctrleat-grocery-lists-service` |
| `daily-meal-plan-dependency-client-secret` | `daily-meal-plan` | `DependencyAuthentication__ClientSecret` | `ctrleat-daily-meal-plans-service` |

From the repository root, start the AppHost with:

```powershell
Push-Location .\src\CtrlEat.AppHost
aspire run
Pop-Location
```

The local AppHost supplies the logical service-discovery addresses; no allocated port should be hard-coded. Existing `appsettings*.json` localhost values remain in place for independent startup and tests.

## Manual verification

- Confirm the Aspire dashboard shows the seven resources: `ingredient`, `recipe`, `storage-location`, `grocery-list`, `daily-meal-plan`, `user`, and `razor-client`.
- Find the browser URL for the Razor Pages frontend in the Aspire dashboard's `razor-client` resource endpoints; use its displayed `https` or `http` endpoint rather than assuming a port.
- Confirm resource health reports ready through each resource's `/health` endpoint.
- Sign in through the existing local Keycloak and exercise a Razor page that calls each API; exercise Recipe, StorageLocation, GroceryList, and DailyMealPlan lookups to verify service discovery and their existing service scopes.
- Verify `/health` remains anonymous and returns HTTP 200; `/alive` is a Development-only liveness endpoint.
- To verify independent startup, run an API with its existing project configuration and localhost service URLs. Use `dev/user-identity/run-with-client-secret.ps1` for the confidential-client standalone startup path.

**Database caution:** API startup currently calls `Database.Migrate()`. Starting Aspire invokes those existing startup paths. The Phase 1 validation did not launch AppHost or migrate SQLite. Do not launch it against the existing database files if applying any pending SQLite migration is prohibited; obtain explicit database approval first. No Azure resource or database migration work is part of this phase.

## Azure service-discovery configuration to provide later

`https+http://<resource>` is accepted only in Development/Testing. Azure-hosted services must use HTTPS-only service addresses. Configure each service-discovery name with its actual secure endpoint (for example, `services__ingredient__https__0`) or supply an explicit HTTPS BaseUrl through the hosting platform's configuration. Do not use the local `https+http` fallback or hard-code Aspire-assigned ports in Azure. Configure production credentials through the approved secret store/identity approach in the later Azure phase; no Azure configuration is added here.

## Shared contracts

`CtrlEat.Contracts` contains only the four-field ingredient lookup DTO shared by StorageLocation and GroceryList, plus the identical `StoredIngredientResponse` used in both APIs' response payloads. The lookup DTO preserves the two consumers' required-field validation; focused tests cover a missing `calories` property. Recipe retains its local four-field record because it has different malformed-response behavior, and DailyMealPlan retains its three-field lookup DTO because it does not require `FoodGroup`. These remain DTO-only project references, not business-service references.

## Legacy test coverage mapping

No legacy project, test, or source file is removed in Phase 1.

| Legacy suite | Behaviors already covered by independent service tests | Remaining differences or gaps |
|---|---|---|
| `CtrlEat.Tests/GroceryListServiceTests.cs` | CRUD/routes and response fields, date-only filtering, null/empty and duplicate ingredient IDs, invalid IDs, unknown ingredient create/update not persisting, missing list IDs, timestamps/domain invariants, authorization, health, and dependency failures are covered across `GroceryList.UnitTests` and `GroceryList.ApiTests`. | The old controller expected 404 for an update with a missing ingredient; the independent API explicitly tests 400 for missing ingredients on create/update. This is an intentional observable difference to preserve, not a reason to remove the old test without review. |
| `CtrlEat.Tests/StorageLocationServiceTests.cs` | Name/type/temperature validation, trimming, duplicate and invalid ingredient IDs, CRUD, filtering, missing locations, dependency outage/timeout/cancellation, no partial persistence, scopes, JWT handling, and public health have current Domain/API tests. | The old controller expected 404 when an update referenced a missing ingredient; the independent API tests unknown ingredients as 400. Preserve this distinction in the cleanup review. |
| `CtrlEat.Tests/DailyMealPlanReferenceValidationTests.cs` | Current DailyMealPlan tests cover dependency failure handling, missing ingredient references, health/auth scopes, owner/data preservation across failures/restart, and calorie calculations. | The legacy tests additionally check individual missing breakfast/lunch/dinner recipe references, recipe-versus-ingredient snack error details, omitted optional references, invalid-reference updates preserving persisted JSON, and a missing-plan update. Those exact cases are not all evident in the current independent tests; retain the legacy suite until equivalent API tests are mapped or added. |

The root application remains a separate monolithic implementation. Its tests characterize legacy behavior but do not validate the independent APIs. Any cleanup requires a separate approval after resolving the differences above.
