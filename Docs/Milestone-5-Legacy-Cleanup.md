# Milestone 5: Legacy Monolith Cleanup

## Scope and retained architecture

The obsolete root-level `CtrlEat.csproj` monolith and its competing JSON-backed runtime have been removed. The modern Aspire architecture remains authoritative: six independently runnable APIs (Ingredient, Recipe, StorageLocation, GroceryList, DailyMealPlan, and User), each with Domain and Data projects; SQLite migrations in each Data project; six separate PostgreSQL migration projects; `CtrlEat.Contracts`; `CtrlEat.ServiceDefaults`; `CtrlEat.AppHost`; `CtrlEat.DatabaseProvisioner`; `CtrlEat.IdentityProvisioner`; `CtrlEat.RazorClient`; and the standalone `DailyMealPlan.Client`.

The existing Keycloak realm and development configuration, both migration sets, profile-picture persistence/security, and persistent PostgreSQL/Keycloak volumes remain unchanged. No database or volume was deleted, no Azure resource was provisioned, and no credentials or authentication policies were changed. The tracked root `reference-realm.json` and unrelated repository documentation/infrastructure were retained.

## Removed legacy files

- Root `CtrlEat.csproj`, `Program.cs`, `appsettings.json`, `appsettings.Development.json`, `Properties/launchSettings.json`, `CtrlEat.csproj.user`, and the obsolete `CtrlEat.http` weatherforecast request.
- Root `Controllers/`, `DTOs/`, `Models/`, `Repositories/`, and `Services/` implementations, including all JSON repositories and interfaces.
- Seven empty root JSON sample files under `Data/` (`dailyMealPlans.json`, `groceryLists.json`, `ingredients.json`, `recipeIngredients.json`, `recipes.json`, `storageLocations.json`, and `users.json`).
- The five empty `sample` placeholders in the legacy source directories.
- The `CtrlEat.Tests` project and its three test files.

These were tracked source/configuration files or empty `[]` samples, not user data or persistent databases. Git history retains the removed source. Both legacy project entries were removed from `CtrlEat.slnx`.

## Legacy test coverage mapping

The pre-cleanup `CtrlEat.Tests` suite contained 31 test cases across three suites. Its business behavior is now exercised by the modern projects below:

| Legacy suite | Cases | Modern coverage and disposition |
|---|---:|---|
| `GroceryListServiceTests` | 11 | `GroceryList.UnitTests` and `GroceryList.ApiTests` cover date normalization/filtering, null/empty and duplicate ingredient IDs, invalid/unknown ingredients, CRUD, missing IDs, timestamps, persistence invariants, authorization, health, and dependency failures. The missing/default-date rejection case was added to the API tests. |
| `StorageLocationServiceTests` | 9 | `StorageLocation.UnitTests` and `StorageLocation.ApiTests` cover name/type/temperature validation and trimming, ingredient ID normalization/enrichment, CRUD/filtering, missing locations, authorization, health, and dependency failures. The name/type filter test retains case-insensitive matching, with the Data query normalizing both search values. |
| `DailyMealPlanReferenceValidationTests` | 11 | `DailyMealPlan.UnitTests` and `DailyMealPlan.IntegrationTests` cover calorie calculations, optional references, dependency failures, ownership, persistence across restart, and update behavior. API tests now cover each missing meal-recipe slot, missing recipe and ingredient snack references with source details, and an update to a nonexistent plan. |

Failed updates remain non-persisting. The modern APIs intentionally report an unknown ingredient on update as HTTP 400; the monolith's controller mapped that exception to 404. The modern contract and its current API tests are authoritative.

## Migrated business-rule coverage

The cleanup added or expanded modern API cases for:

- GroceryList rejection of a missing/default date without persisting a list.
- DailyMealPlan rejection of a missing breakfast, lunch, or dinner recipe; typed recipe-versus-ingredient missing snack references; and an owner-scoped update to a nonexistent plan.
- StorageLocation case-insensitive filtering, preserved through provider-independent lower-case comparisons.

Existing modern tests already cover omitted optional meal references, calorie calculations, and state preservation after invalid-reference/dependency update failures; redundant legacy tests were not copied.

## Retired implementation-specific tests

Tests asserting JSON file creation, serialized JSON byte-for-byte preservation, legacy repository/service/controller internals, or the monolith's exception-to-status-code mapping were retired. They exercised the removed persistence/runtime architecture rather than independent-service contracts. The underlying business invariants (validation, response/status behavior under the modern API contract, and no partial writes on failures) remain covered by modern domain/API tests.

## Test-count comparison

- Pre-cleanup baseline: **375 passed**, 0 failed, 0 skipped.
- Post-cleanup solution suite: **350 passed**, 0 failed, 0 skipped.
- Net change: **25 fewer test cases**. The deleted legacy suite accounts for 31 cases; six new modern API test cases were added while the other legacy behaviors were already covered by modern tests. The reduced total therefore reflects duplicate coverage and retired monolith-specific assertions, not removal of modern service tests.

See the [root README](../README.md) for Aspire and independent API startup instructions. Historical Milestone 3 issue documents retain references to the original implementation to describe past work.