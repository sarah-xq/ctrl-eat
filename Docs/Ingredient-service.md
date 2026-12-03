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

For each backend caller that needs Ingredient lookups, configure a confidential Keycloak service identity for OAuth 2.0 client credentials. Give it only the `ingredients.read` scope and include the `ctrleat-ingredients` audience in issued access tokens. Do not grant `ingredients.write` to lookup-only callers. Store client IDs and secrets in each caller's external environment/secret store, never in source control. The caller must send the access token as a bearer token to the Ingredient API.

This phase implements the Ingredient resource server and documents this setup only. Creation of shared realm clients/scopes/audience mappers, token acquisition in StorageLocation, GroceryList, DailyMealPlan, and Recipe, and interactive RazorClient scope updates remain separate integration work. Existing checked-in Keycloak realm configuration does not yet include the Ingredient API or the configured RazorClient client; no caller or realm changes are made in this phase.

## Compatibility

The API retains the legacy `/api/Ingredients` CRUD and search contract. Ingredient responses include `id`, `name`, `foodGroup`, `expiryDate`, `calories`, and `createdAt`; `updatedAt` remains internal. Existing HTTP clients can continue parsing their required lookup fields after their service identities and URLs are configured.
