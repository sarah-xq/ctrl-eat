# Recipe API

## Local startup

From the repository root, run `dotnet run --project src/Recipe.Api`. The development launch profile listens at `http://localhost:5163`. Recipe uses its own SQLite database (`recipes.db` under the API content root by default); startup applies the Recipe Data EF Core migrations. Override `ConnectionStrings:Recipe` (or `ConnectionStrings__Recipe`) to select another database file. `GET /health` is public and does not require Keycloak.

## Routes and contracts

All routes retain the legacy `/api/Recipes` casing. Read routes require `recipes.read`; writes require `recipes.write`.

| Method and route | Behavior |
| --- | --- |
| `GET /api/Recipes?id=&name=&author=` | Search; ID has priority, then partial name, then partial author, otherwise all records. |
| `GET /api/Recipes/{id}` | Retrieve a recipe or 404. |
| `POST /api/Recipes` | Create; returns 201 and a `Location` header. |
| `PUT /api/Recipes/{id}` | Replace recipe fields and ingredient list; returns 200 or 404. |
| `DELETE /api/Recipes/{id}` | Delete recipe and its recipe-owned ingredient rows; returns 204 or 404. |
| `POST /api/Recipes/{recipeId}/ingredients` | Add one validated Ingredient reference; returns 200. |
| `DELETE /api/Recipes/{recipeId}/ingredients/{ingredientId}` | Remove one association; at least one ingredient must remain. |
| `GET /health` | Public health response `{ "status": "ok" }`. |

Create/update JSON uses `name`, optional `author`, `totalTimeMinutes`, `cookTimeMinutes`, `description`, and `ingredients` entries (`ingredientId`, positive `quantity`, non-empty `unit`). Names are required, total time must be positive, cooking time cannot exceed total time, and at least one ingredient is required. Ingredient IDs are checked through Ingredient API before writes. The legacy formula remains `Ingredient.calories * quantity`, without unit conversion. Recipe `totalCalories` is stored at write time and does not change when an Ingredient is later modified or deleted.

Responses preserve legacy Recipe properties including `id`, `name`, `author`, `totalTimeMinutes`, `cookTimeMinutes`, `description`, `totalCalories`, `ingredients`, and `createdAt`. Ingredient entries retain `ingredientId`, `ingredientName`, `foodGroup`, `quantity`, `unit`, and `caloriesPerUnit`. The additive `ingredientAvailable` boolean reports availability; consumers that ignore unknown JSON fields remain compatible. For a confirmed deleted Ingredient, the API keeps the association, returns empty name/group, uses the saved calorie snapshot for `caloriesPerUnit`, and sets `ingredientAvailable` to `false`. Temporary dependency failures are errors, never interpreted as deletion.

## Authentication and authorization

Recipe validates signed JWT bearer tokens for issuer (`Authentication:Authority`), audience (`Authentication:Audience`, default `ctrleat-recipes`), signature, and lifetime with no clock skew. Tokens must have `iss` and `sub`; authorization accepts the required scope in a space-delimited `scope` or `scp` claim.

| Route class | Scope |
| --- | --- |
| `GET /api/Recipes` and `GET /api/Recipes/{id}` | `recipes.read` |
| `POST`, `PUT`, `DELETE /api/Recipes/{id}` and ingredient association writes | `recipes.write` |
| `GET /health` | Public |

Supply authority, audience, and database connection through configuration. HTTP metadata is permitted for a local development authority; production must use HTTPS and protect configuration.

## Ingredient API dependency and client credentials

Recipe performs REST lookups only; it has no reference to or access to Ingredient Domain/Data or the Ingredient database. Configure `IngredientApi:BaseUrl` (default `http://localhost:5162/`), `IngredientApi:IngredientPath`, `IngredientApi:TokenEndpoint`, `IngredientApi:ClientId`, `IngredientApi:ClientSecret`, `IngredientApi:Scope` (default `ingredients.read`), and `IngredientApi:Timeout`. Environment variables use `IngredientApi__...` names. Never commit service secrets or access tokens; use a secret store/environment injection. The token provider requests OAuth 2.0 `client_credentials`, caches tokens until 30 seconds before expiry, and sends the token as a bearer token to `GET /api/Ingredients/{id}`.

The shared Keycloak realm defines the confidential service identity `ctrleat-recipes-service`. It can request only `ingredients.read` and receives the `ctrleat-ingredients` audience; interactive authentication flows are disabled. The token provider reads `IngredientApi:ClientId` and `IngredientApi:ClientSecret`. Retrieve the generated secret from Keycloak and supply it externally; `dev/user-identity/run-with-client-secret.ps1 -Application Recipe` prompts for it without echoing it or persisting it in the repository. Do not grant the service client write scopes or unrelated audiences. Recipe is one of five authenticated backend dependency connections: StorageLocation ? Ingredient, GroceryList ? Ingredient, Recipe ? Ingredient, DailyMealPlan ? Ingredient, and DailyMealPlan ? Recipe. Automated tests use local test doubles; they do not prove live Keycloak or actual service-to-service authentication.

Dependency outcomes are distinct: a confirmed Ingredient 404 is a missing reference; timeout, network failure or upstream 5xx means dependency unavailable (503); upstream 401/403 means dependency authentication/authorization failure (502); malformed, mismatched or unexpected responses are invalid dependency responses (502). Caller cancellation is not treated as an upstream timeout.

## Persistence and limitations

Recipe records and their association rows are owned by the independent Recipe SQLite database. `IngredientId` is not a foreign key, and deleting an Ingredient does not cascade into Recipe. Deleting a Recipe cascades only its own association rows. Stored calories are snapshots used to preserve totals and useful response values when an Ingredient is later unavailable.

No distributed transaction or cross-service database access is used. Service-to-service authentication requires the separately provisioned Keycloak client and externally supplied credentials; no live authenticated communication is claimed until it is manually verified. The Recipe API URL is configurable by its caller; for DailyMealPlan, set `LookupServices:RecipeBaseUrl` (default `http://localhost:5163/`). DailyMealPlan requests only `recipes.read` for this API and requires the `ctrleat-recipes` audience. The latest strict build succeeded and all 289 solution tests passed (0 failed, 0 skipped); these results do not replace the outstanding live Keycloak and service-to-service verification.
