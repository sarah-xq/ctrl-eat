# OIDC setup

The server-side Razor client uses authorization-code flow with PKCE and stores the resulting access token in the server-side authentication cookie. Its confidential Keycloak client ID is `ctrleat-razor-client`. Local redirect URIs are `https://localhost:60627/signin-oidc` and `http://localhost:60628/signin-oidc`; the matching `/signout-callback-oidc` URIs are the allowed post-logout redirects. These are exact local URIs, not wildcard patterns.

The Razor app requests `openid profile`, `storage-locations.read`, `storage-locations.write`, `grocery-lists.read`, `grocery-lists.write`, `ingredients.read`, `ingredients.write`, `recipes.read`, and `recipes.write`. The matching API audiences are `ctrleat-storage-locations`, `ctrleat-grocery-lists`, `ctrleat-ingredients`, and `ctrleat-recipes`. The Ingredient and Recipe scopes are configured as optional client scopes for the confidential Razor client. Existing users may need to sign out and sign back in to receive the new scopes.

Keycloak generates the confidential client secret. Retrieve it through the Keycloak Admin Console and supply it as `Authentication:ClientSecret` using an external configuration source. For local interactive runs, `dev/user-identity/run-with-client-secret.ps1 -Application Razor` prompts without echoing the secret and supplies it to the process environment only. Do not place the secret in appsettings, browser code, or source control.

Production must provide HTTPS `Authentication:Authority`, `IngredientApi:BaseUrl`, and `StorageLocationApi:BaseUrl` values and a protected secret source. Local HTTP API endpoints and the HTTP callback are Development-only.
