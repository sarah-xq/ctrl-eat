# Ingredient API

## Local development

Run the API from the repository root with `dotnet run --project src/Ingredient.Api`. Its launch profile listens on `http://localhost:5162`, and its default SQLite file is `ingredients.db` in the API working directory. Startup applies the Ingredient Data migrations. `GET /health` is public; Ingredient CRUD and search routes require a bearer token.

## Resource-server configuration

The Ingredient API validates signed JWTs against the configured identity-provider issuer and the `ctrleat-ingredients` audience. Tokens must be within their validity period and contain `iss` and `sub`. Scope authorization accepts space-delimited `scope` or `scp` claims.

| Operation | Required scope |
| --- | --- |
| `GET /api/Ingredients` and `GET /api/Ingredients/{id}` | `ingredients.read` |
| `POST /api/Ingredients`, `PUT /api/Ingredients/{id}`, and `DELETE /api/Ingredients/{id}` | `ingredients.write` |
| `GET /health` | Public |

Configure the API with `Authentication:Authority`, `Authentication:Audience`, and `ConnectionStrings:Ingredient` (environment variables can use the `Authentication__` and `ConnectionStrings__` forms). Development permits HTTP metadata for the local issuer only. Production must use the HTTPS identity-provider authority and protected configuration for connection settings.

## Keycloak service identities

The shared `ctrl-eat` realm defines four confidential client-credentials identities that can request only `ingredients.read` for this API and receive the `ctrleat-ingredients` audience. Together with DailyMealPlan's separate Recipe dependency, these establish four of the five authenticated backend connections:

| Calling API | Client ID |
| --- | --- |
| StorageLocation | `ctrleat-storage-locations-service` |
| GroceryList | `ctrleat-grocery-lists-service` |
| DailyMealPlan | `ctrleat-daily-meal-plans-service` |
| Recipe | `ctrleat-recipes-service` |

These service identities have interactive flows disabled and do not receive `ingredients.write`. Keycloak generates each confidential client secret; retrieve it from the Admin Console and supply it using external configuration. StorageLocation, GroceryList, and Recipe read `IngredientApi:ClientId` and `IngredientApi:ClientSecret`; DailyMealPlan reads `DependencyAuthentication:ClientId` and `DependencyAuthentication:ClientSecret` and also uses its Recipe scope for Recipe lookups. Use `dev/user-identity/run-with-client-secret.ps1` with `-Application StorageLocation`, `-Application GroceryList`, `-Application Recipe`, or `-Application DailyMealPlan` to launch the corresponding API and prompt for its secret without echoing or persisting it. The configurable Ingredient URL defaults to `http://localhost:5162/`; DailyMealPlan's Recipe URL defaults to `http://localhost:5163/`. Neither URL requires recompilation to change. Automated tests do not demonstrate live Keycloak communication or actual service-to-service authentication; those remain required manual verification.

## Authenticated dependency connections

| Calling service | Dependency URL setting (local default) | Required scope | Required API audience |
| --- | --- | --- | --- |
| StorageLocation | `IngredientApi:BaseUrl` (`http://localhost:5162/`) | `ingredients.read` | `ctrleat-ingredients` |
| GroceryList | `IngredientApi:BaseUrl` (`http://localhost:5162/`) | `ingredients.read` | `ctrleat-ingredients` |
| Recipe | `IngredientApi:BaseUrl` (`http://localhost:5162/`) | `ingredients.read` | `ctrleat-ingredients` |
| DailyMealPlan | `LookupServices:IngredientBaseUrl` (`http://localhost:5162/`) | `ingredients.read` | `ctrleat-ingredients` |
| DailyMealPlan | `LookupServices:RecipeBaseUrl` (`http://localhost:5163/`) | `recipes.read` | `ctrleat-recipes` |

Set URLs through configuration/environment variables for local or future service discovery. Do not configure a legacy application fallback. Downstream 401/403 responses and malformed or mismatched payloads are dependency errors (502); timeouts, transport failures, throttling, and upstream 5xx are unavailable (503). Confirmed 404s retain each caller's existing missing-reference behavior.

The `ingredients.read` and `ingredients.write` client scopes include the Ingredient audience mapper. Interactive clients must request the appropriate scope to receive the audience and scope claim. The CtrlEat Razor client has both Ingredient scopes assigned as optional, but does not request them until Ingredient pages are implemented. Start Keycloak before Ingredient.Api; start Ingredient.Api before its four backend callers (StorageLocation, GroceryList, Recipe, and DailyMealPlan). Recipe and DailyMealPlan also require their respective service identities and configured API URLs as described in the [Recipe API guide](Recipe-service.md) and [DailyMealPlan walkthrough](Issue-14-demo.md).

## Dependency error handling and validation status

Backend callers treat a confirmed Ingredient 404 according to their existing missing-reference contract. Downstream authentication/authorization failures or malformed/mismatched responses are dependency errors (502); timeouts, transport failures, and upstream 5xx are unavailable (503). DailyMealPlan additionally maps 408/429 to 503; other callers classify unexpected non-success statuses as invalid responses. No caller silently routes to the legacy combined application. The latest strict solution build succeeded and the full test suite passed **289/289** with no failures or skips. This remains automated-only evidence: actual Keycloak-issued tokens and authenticated calls to the live local APIs still need verification.

## Compatibility

The API retains the legacy `/api/Ingredients` CRUD and search contract. Ingredient responses include `id`, `name`, `foodGroup`, `expiryDate`, `calories`, and `createdAt`; `updatedAt` remains internal. Existing HTTP clients can continue parsing their required lookup fields after their service identities and URLs are configured.
