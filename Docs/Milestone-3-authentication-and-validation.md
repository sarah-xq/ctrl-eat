# Milestone 3 — Authentication, Authorization and Validation Evidence

Historical evidence below is retained as a dated snapshot and is not represented as a fresh result. The current Phase 2 validation status is recorded under [Current integrated dependency validation](#current-integrated-dependency-validation).

## OAuth2/OIDC architecture

- Resource owner: the signed-in CtrlEat account holder.
- Authorization server: Keycloak in the local development demo (`http://localhost:8082/realms/ctrl-eat`).
- Clients: React/Vite `User.Client` (`ctrleat-client`) and ASP.NET Core Razor Pages `DailyMealPlan.Client` (`ctrleat-mealplans-client`) remain public authorization-code + PKCE clients. `CtrlEat.RazorClient` uses confidential client `ctrleat-razor-client`, authorization-code + PKCE, and an externally supplied client secret.
- Resource servers: standalone User, DailyMealPlan, StorageLocation, GroceryList, Ingredient, and Recipe ASP.NET Core APIs.
- API JWT bearer configuration validates signing key/signature, issuer, audience and lifetime, requires `iss` and `sub`, and enforces named policies with explicit scopes. User and DailyMealPlan map account ownership from validated issuer/subject rather than caller-supplied IDs.
- The local authority is `http://localhost:8082/realms/ctrl-eat`. API audiences and named policies are: User `ctrleat-users` (`users.read`, `users.write`); DailyMealPlan `ctrleat-mealplans` (`daily-meal-plans.read`, `daily-meal-plans.write`); StorageLocation `ctrleat-storage-locations` (`storage-locations.read`, `storage-locations.write`); GroceryList `ctrleat-grocery-lists` (`grocery-lists.read`, `grocery-lists.write`); Ingredient `ctrleat-ingredients` (`ingredients.read`, `ingredients.write`); Recipe `ctrleat-recipes` (`recipes.read`, `recipes.write`).
- The shared Razor client requests the read/write scopes for StorageLocation, GroceryList, Ingredient, Recipe, User, and DailyMealPlan APIs. The four User and DailyMealPlan scopes are optional client scopes with audience mappings to `ctrleat-users` and `ctrleat-mealplans`; the User frontend remains a later phase.
- Confidential backend clients are `ctrleat-storage-locations-service`, `ctrleat-grocery-lists-service`, `ctrleat-daily-meal-plans-service`, and `ctrleat-recipes-service`. They receive only the dependency read scopes/audiences documented in `dev/user-identity/README.md`; no service client receives write scopes.
- Keep secrets outside source control; production uses HTTPS and provider configuration managed for the deployment.

## Protected operations

| Service | Public endpoint | Read operations / policy | Write operations / policy |
| --- | --- | --- | --- |
| User | `GET /health` | `GET /api/users/me` — `users.read` | `PUT /api/users/me/calorie-goal` — `users.write` |
| DailyMealPlan | `GET /health` | `GET /api/daily-meal-plans`, `GET /api/daily-meal-plans/{id}` — `daily-meal-plans.read` | `POST /api/daily-meal-plans`, `PUT /api/daily-meal-plans/{id}`, `DELETE /api/daily-meal-plans/{id}` — `daily-meal-plans.write` |
| StorageLocation | `GET /health` | `GET /api/StorageLocations[/{id}]` — `storage-locations.read` | `POST`, `PUT`, `DELETE /api/StorageLocations[/{id}]` — `storage-locations.write` |
| GroceryList | `GET /health` | `GET /api/GroceryLists[/{id}]` — `grocery-lists.read` | `POST`, `PUT`, `DELETE /api/GroceryLists[/{id}]` — `grocery-lists.write` |
| Ingredient | `GET /health` | `GET /api/Ingredients[/{id}]` — `ingredients.read` | `POST`, `PUT`, `DELETE /api/Ingredients[/{id}]` — `ingredients.write` |
| Recipe | `GET /health` | `GET /api/Recipes[/{id}]` — `recipes.read` | `POST`, `PUT`, `DELETE /api/Recipes[/{id}]` and ingredient association writes — `recipes.write` |

For StorageLocation/GroceryList, actual route templates use `[Route("api/[controller]")]`.

## Required security validation

For **each** service, record actual test results for: no token → 401; expired/invalid/wrong-issuer/wrong-audience token → rejection; valid token with insufficient scope → 403; valid token with required scope → allowed; read scope does not authorize write; public endpoint responds without token. Confirm ownership boundaries and cross-user isolation where applicable.

- **User:** `Docs/Issue-12-demo.md` and [PR #13](https://github.com/sarah-xq/ctrl-eat/pull/13) record a successful local auth/browser run and 16 tests (11 existing and 5 additional). Revalidate on the final combined branch.
- **Daily Meal Plan:** [PR #16 Validator comment](https://github.com/sarah-xq/ctrl-eat/pull/16#issuecomment-6692620471) records 0 warnings/errors and **21 passing .NET tests** for head `af17fbd` compared to base `a54f2fb`. Chromium demo covered sign-in, plan persistence and editing, invalid reference retention and deletion. Ownership/outage coverage was in API tests, not repeated by Validator in a browser. These results do not validate later merge conflicts/resolution.
- **StorageLocation and GroceryList:** merged [PR #18](https://github.com/sarah-xq/ctrl-eat/pull/18) contains implementation and test projects. Historical independent security-matrix outcomes and reviewer signoffs need confirmation.
- **Ingredient/Recipe:** their bearer-authenticated Ingredient dependency clients and compatibility tests are part of the current validation below. This automated evidence is not a live Keycloak check.

## Repeat on integrated branch

```bash
dotnet build CtrlEat.slnx -warnaserror -m:1
dotnet test CtrlEat.slnx --no-build -m:1
```

Build relevant frontend projects using their documented Node/npm commands. Record commit SHA, test run date/environment, errors/warnings, security scenarios, any fixes, and real human reviewer approvals. Never mark author or peer signoff complete without that person's confirmation.

## Integration verification after resolving PR #16 merge conflicts

The author reported the following *locally executed* checks on branch `issue-14-daily-meal-plans`, after integrating the latest `feature/milestone-3-layered-service-development` changes. The conflict in `CtrlEat.slnx` was resolved by preserving projects from both branches; 27 projects were listed in the combined solution.

- `git diff --cached --check` — no whitespace errors reported.
- `git ls-files -u` — no unmerged paths reported.
- `dotnet build CtrlEat.slnx -warnaserror -m:1` — succeeded (the 27 projects compiled with warnings treated as errors).
- `dotnet test CtrlEat.slnx --no-build -m:1` — **169 total, 169 passed, 0 failed, 0 skipped**, as reported in the terminal output.
- Merge commit **`24d9ae5`** was pushed to `origin/issue-14-daily-meal-plans`; `git status -sb` showed a clean branch tracking the remote.

These are meaningful **integrated .NET build and automated test results**, but do not replace browser-based checks for every frontend, the author's independent diff/security review, teammate approval of the integrated revision, or verification of independent Ingredient and Recipe services. This information was supplied by the person executing the terminal commands; it is not represented as a separate CI run or independently repeated by the documentation preparer.

## Current integrated dependency validation

Phase 2 integrated all five authenticated backend dependency connections:

| Calling service | Dependency | Configurable URL setting (local default) | Client identity | Requested scope → audience |
| --- | --- | --- | --- | --- |
| StorageLocation | Ingredient.Api | `IngredientApi:BaseUrl` (`http://localhost:5162/`) | `ctrleat-storage-locations-service` | `ingredients.read` → `ctrleat-ingredients` |
| GroceryList | Ingredient.Api | `IngredientApi:BaseUrl` (`http://localhost:5162/`) | `ctrleat-grocery-lists-service` | `ingredients.read` → `ctrleat-ingredients` |
| Recipe | Ingredient.Api | `IngredientApi:BaseUrl` (`http://localhost:5162/`) | `ctrleat-recipes-service` | `ingredients.read` → `ctrleat-ingredients` |
| DailyMealPlan | Ingredient.Api | `LookupServices:IngredientBaseUrl` (`http://localhost:5162/`) | `ctrleat-daily-meal-plans-service` | `ingredients.read` → `ctrleat-ingredients` |
| DailyMealPlan | Recipe.Api | `LookupServices:RecipeBaseUrl` (`http://localhost:5163/`) | `ctrleat-daily-meal-plans-service` | `recipes.read` → `ctrleat-recipes` |

The API URLs are configuration values and can be overridden for other local hosts or future service discovery. The four confidential backend service credentials are provisioned outside source control with `dev/user-identity/run-with-client-secret.ps1` for StorageLocation, GroceryList, DailyMealPlan, and Recipe. Never put secrets in `appsettings*.json`, the checked-in realm, command-line arguments, browser code, or a committed environment file. Exact startup and credential commands are in the [DailyMealPlan walkthrough](Issue-14-demo.md) and [local Keycloak guide](../dev/user-identity/README.md).

The runtime uses real HTTP dependency clients and client-credentials bearer tokens; no simulated response or silent legacy-application fallback remains for these calls. A confirmed missing record keeps the caller's existing missing-reference behavior. Dependency authentication/authorization failures and malformed or mismatched responses map to 502; timeouts, transport failures, and upstream 5xx map to 503. DailyMealPlan additionally maps 408/429 to 503; other callers classify unexpected non-success statuses as invalid responses. These mappings are exercised by automated tests.

Latest Phase 2 validation: `dotnet build CtrlEat.slnx -warnaserror -m:1 -v:q` succeeded; `dotnet test CtrlEat.slnx --no-build -m:1` completed with **289 passed, 0 failed, 0 skipped**, compared with the prior 263-test baseline. This is automated validation only. Live Keycloak token issuance and actual authenticated service-to-service requests for the five connections remain outstanding and must be completed before claiming live authentication is verified.
