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

The shared `ctrl-eat` realm defines four confidential client-credentials identities that can request only `ingredients.read` for this API and receive the `ctrleat-ingredients` audience:

| Calling API | Client ID |
| --- | --- |
| StorageLocation | `ctrleat-storage-locations-service` |
| GroceryList | `ctrleat-grocery-lists-service` |
| DailyMealPlan | `ctrleat-daily-meal-plans-service` |
| Recipe | `ctrleat-recipes-service` |

These service identities have interactive flows disabled and do not receive `ingredients.write`. Keycloak generates each confidential client secret; retrieve it from the Admin Console and supply it using external configuration. The Recipe token provider reads `IngredientApi:ClientId` and `IngredientApi:ClientSecret`; `dev/user-identity/run-with-client-secret.ps1 -Application Recipe` supplies the Recipe identity and prompts for its secret without echoing it. Token acquisition for StorageLocation, GroceryList, and DailyMealPlan remains part of the later service-integration task. Do not claim those clients make authenticated live calls until that work is completed and verified.

The `ingredients.read` and `ingredients.write` client scopes include the Ingredient audience mapper. Interactive clients must request the appropriate scope to receive the audience and scope claim. The CtrlEat Razor client has both Ingredient scopes assigned as optional, but does not request them until Ingredient pages are implemented.

## Compatibility

The API retains the legacy `/api/Ingredients` CRUD and search contract. Ingredient responses include `id`, `name`, `foodGroup`, `expiryDate`, `calories`, and `createdAt`; `updatedAt` remains internal. Existing HTTP clients can continue parsing their required lookup fields after their service identities and URLs are configured.
