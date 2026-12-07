# Run the daily meal planner

Use .NET 10 and the same local Keycloak realm as the User service. Start each component from the repository root in its own terminal, in this order:

1. Start Keycloak with `docker compose -f dev/user-identity/compose.yaml up -d`. A fresh import registers the service clients and scopes. An existing realm skips import on restart; reconcile the checked-in realm configuration without replacing the existing volume or users.
2. Start Ingredient.Api with `dotnet run --project src/Ingredient.Api` (port 5162).
3. Start Recipe.Api with `dev/user-identity/run-with-client-secret.ps1 -Application Recipe` (port 5163). Enter the generated `ctrleat-recipes-service` secret at the hidden prompt.
4. Start DailyMealPlan.Api with `dev/user-identity/run-with-client-secret.ps1 -Application DailyMealPlan` (port 5104). It migrates its SQLite database at startup; check `http://localhost:5104/health`.
5. In another terminal, run `dev/user-identity/run-with-client-secret.ps1 -Application Razor` and enter the Razor confidential-client secret at the hidden prompt. Open `https://localhost:60627`, sign in, and navigate to **Daily Meal Plans** or `/MealPlans/Index`. The shared Razor client uses the authenticated user's server-side access token for API requests; it does not use a backend service identity for user operations.

StorageLocation.Api and GroceryList.Api can be started with the same credential script using `-Application StorageLocation` and `-Application GroceryList`, respectively. They are separate callers of Ingredient.Api and are not prerequisites for the meal-plan walkthrough.

## Author and reviewer walkthrough

Create a plan with a date and no meals. Refresh and check the date and zero calories. Edit the date. Try an unknown recipe ID and check that the rejected edit preserves your input and the saved plan. Use a known recipe or ingredient from your local lookup service to check totals. Restart just the meal-plan API and reopen the saved plan. With a separate browser profile, sign in as a second user and check that the first account's plans are inaccessible. Delete the first plan as its owner. Record the checks you actually ran on the PR.

The five authenticated backend dependency connections are StorageLocation → Ingredient, GroceryList → Ingredient, Recipe → Ingredient, DailyMealPlan → Ingredient, and DailyMealPlan → Recipe. Their service identities, scopes, audiences, configurable URLs, and secret provisioning are listed in [Ingredient API](Ingredient-service.md), [Recipe API](Recipe-service.md), and the [local Keycloak guide](../dev/user-identity/README.md).

DailyMealPlan now calls the separate Ingredient and Recipe HTTP APIs with client-credentials bearer tokens; the former simulated/legacy runtime lookup and silent fallback are removed. Tests use deterministic HTTP and token-provider doubles, but they do not prove live Keycloak or service-to-service authentication. Missing referenced records retain the existing 400 response. Dependency authentication/authorization failures and malformed or mismatched responses return 502; timeouts, transport failures, throttling, and unavailable upstreams return 503. Caller cancellation is not treated as an upstream timeout.

Latest automated validation for Phase 2: `dotnet build CtrlEat.slnx -warnaserror -m:1 -v:q` succeeded, and `dotnet test CtrlEat.slnx --no-build -m:1` passed **289 tests, 0 failed, 0 skipped**. This does not replace the required live check: provision the local Keycloak credentials, verify actual issued claims, and exercise each authenticated service-to-service call before claiming live authentication is verified. Keep deployment keys and credentials outside source control.

## Dependency configuration

DailyMealPlan defaults to `http://localhost:5162/` for Ingredient.Api and `http://localhost:5163/` for Recipe.Api. Configure `LookupServices__IngredientBaseUrl` and `LookupServices__RecipeBaseUrl` to change those URLs, including when adopting future service discovery. It calls `GET /api/Ingredients/{id}` and `GET /api/Recipes/{id}`. The Recipe response supplies `name` and `totalCalories`; Ingredient supplies `name` and `calories`. There is no runtime fallback to the legacy application.

The public numeric-user-ID meal-plan route is retired. The tracked JSON file contains an empty array. For an installation with existing records, back up and retain that file, map each numeric account to a verified issuer and subject, and compare counts and calorie totals before switching clients. Unmapped records must remain inaccessible.
