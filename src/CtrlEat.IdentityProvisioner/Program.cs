using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

var settings = new IdentityProvisioningSettings(
    Required("IdentityProvisioning__BaseUrl").TrimEnd('/'),
    Required("IdentityProvisioning__AdminUsername"),
    Required("IdentityProvisioning__AdminPassword"),
    new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["ctrleat-razor-client"] = Required("IdentityProvisioning__RazorClientSecret"),
        ["ctrleat-recipes-service"] = Required("IdentityProvisioning__RecipeClientSecret"),
        ["ctrleat-storage-locations-service"] = Required("IdentityProvisioning__StorageLocationClientSecret"),
        ["ctrleat-grocery-lists-service"] = Required("IdentityProvisioning__GroceryListClientSecret"),
        ["ctrleat-daily-meal-plans-service"] = Required("IdentityProvisioning__DailyMealPlanClientSecret")
    },
    OptionalHttpsOrigin("IdentityProvisioning__RazorPublicBaseUrl"));

try
{
    using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    await new KeycloakProvisioner(client, settings).RunAsync();
    Console.WriteLine("Keycloak realm verified and confidential client credentials synchronized.");
    return 0;
}
catch (InvalidOperationException exception)
{
    Console.Error.WriteLine(
        $"Keycloak identity provisioning failed: {exception.Message}");

    return 1;
}
catch (Exception exception)
{
    Console.Error.WriteLine(
        $"Keycloak identity provisioning failed ({exception.GetType().Name}); " +
        "response bodies and credentials were suppressed.");

    return 1;
}

static string Required(string name) =>
    Environment.GetEnvironmentVariable(name)
    ?? throw new InvalidOperationException($"Required configuration '{name}' is missing.");

static string? OptionalHttpsOrigin(string name)
{
    var value = Environment.GetEnvironmentVariable(name);
    if (string.IsNullOrWhiteSpace(value))
    {
        return null;
    }

    if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
        || uri.Scheme != Uri.UriSchemeHttps
        || uri.AbsolutePath != "/"
        || uri.Host.Contains('*')
        || !string.IsNullOrEmpty(uri.Query)
        || !string.IsNullOrEmpty(uri.Fragment)
        || uri.IsLoopback)
    {
        throw new InvalidOperationException($"Optional configuration '{name}' must be an HTTPS origin without a path.");
    }

    return uri.GetLeftPart(UriPartial.Authority);
}

sealed record IdentityProvisioningSettings(
    string BaseUrl,
    string AdminUsername,
    string AdminPassword,
    IReadOnlyDictionary<string, string> ClientSecrets,
    string? RazorPublicBaseUrl);

sealed class KeycloakProvisioner(HttpClient client, IdentityProvisioningSettings settings)
{
    private const string Realm = "ctrl-eat";
    private const string AdminRealm = "/admin/realms/" + Realm;
    private readonly string adminTokenEndpoint =
    $"{settings.BaseUrl}/realms/master/protocol/openid-connect/token";

    private readonly string serviceTokenEndpoint =
        $"{settings.BaseUrl}/realms/ctrl-eat/protocol/openid-connect/token";
    private string? adminAccessToken;

    private static readonly IReadOnlyDictionary<string, string> ApiAudiences =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["storage-locations.read"] = "ctrleat-storage-locations",
            ["storage-locations.write"] = "ctrleat-storage-locations",
            ["grocery-lists.read"] = "ctrleat-grocery-lists",
            ["grocery-lists.write"] = "ctrleat-grocery-lists",
            ["ingredients.read"] = "ctrleat-ingredients",
            ["ingredients.write"] = "ctrleat-ingredients",
            ["recipes.read"] = "ctrleat-recipes",
            ["recipes.write"] = "ctrleat-recipes",
            ["users.read"] = "ctrleat-users",
            ["users.write"] = "ctrleat-users",
            ["daily-meal-plans.read"] = "ctrleat-mealplans",
            ["daily-meal-plans.write"] = "ctrleat-mealplans"
        };

    private static readonly IReadOnlyDictionary<string, string[]> ClientScopes =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["ctrleat-client"] = ["users.read", "users.write"],
            ["ctrleat-mealplans-client"] = ["daily-meal-plans.read", "daily-meal-plans.write"],
            ["ctrleat-razor-client"] =
            [
                "storage-locations.read", "storage-locations.write",
                "grocery-lists.read", "grocery-lists.write",
                "ingredients.read", "ingredients.write",
                "recipes.read", "recipes.write",
                "users.read", "users.write",
                "daily-meal-plans.read", "daily-meal-plans.write"
            ],
            ["ctrleat-storage-locations-service"] = ["ingredients.read"],
            ["ctrleat-grocery-lists-service"] = ["ingredients.read"],
            ["ctrleat-daily-meal-plans-service"] = ["ingredients.read", "recipes.read"],
            ["ctrleat-recipes-service"] = ["ingredients.read"]
        };

    private static readonly IReadOnlyDictionary<string, string[]> ServiceTokenScopes =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["ctrleat-storage-locations-service"] = ["ingredients.read"],
            ["ctrleat-grocery-lists-service"] = ["ingredients.read"],
            ["ctrleat-daily-meal-plans-service"] = ["ingredients.read", "recipes.read"],
            ["ctrleat-recipes-service"] = ["ingredients.read"]
        };

    public async Task RunAsync()
    {
        adminAccessToken = await GetAdminAccessTokenAsync();
        await VerifyOpenIdConfigurationAsync();
        var clients = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        foreach (var clientId in ExpectedClientIds)
        {
            clients.Add(clientId, await GetClientAsync(clientId));
        }

        if (settings.RazorPublicBaseUrl is not null)
        {
            clients["ctrleat-razor-client"] = await SynchronizeRazorRedirectsAsync(clients["ctrleat-razor-client"]);
        }

        foreach (var (clientId, secret) in settings.ClientSecrets)
        {
            var clientUuid = GetString(clients[clientId], "id");
            var clientPath = $"{AdminRealm}/clients/{clientUuid}";
            var representation = await GetJsonAsync(clientPath);
            representation["secret"] = secret;
            await SendJsonAsync(HttpMethod.Put, clientPath, representation);
            var storedSecret = await GetJsonAsync($"{clientPath}/client-secret");
            Require(GetString(storedSecret, "value") == secret,
                $"Client secret synchronization failed for '{clientId}'.");
        }

        await VerifyClientsAsync(clients);
        await VerifyScopesAsync();
        await VerifyServiceTokensAsync();
    }

    private async Task<JsonObject> SynchronizeRazorRedirectsAsync(JsonObject clientRepresentation)
    {
        var clientUuid = GetString(clientRepresentation, "id");
        var clientPath = $"{AdminRealm}/clients/{clientUuid}";
        var representation = await GetJsonAsync(clientPath);
        var razorOrigin = settings.RazorPublicBaseUrl!;
        var signInCallback = $"{razorOrigin}/signin-oidc";
        var signOutCallback = $"{razorOrigin}/signout-callback-oidc";

        representation["redirectUris"] = new JsonArray(JsonValue.Create(signInCallback));
        representation["webOrigins"] = new JsonArray(JsonValue.Create(razorOrigin));
        var attributes = representation["attributes"] as JsonObject;
        if (attributes is null)
        {
            attributes = new JsonObject();
            representation["attributes"] = attributes;
        }

        attributes["post.logout.redirect.uris"] = signOutCallback;
        await SendJsonAsync(HttpMethod.Put, clientPath, representation);

        var storedRepresentation = await GetJsonAsync(clientPath);
        Require(GetStrings(storedRepresentation, "redirectUris").SequenceEqual([signInCallback]),
            "Keycloak did not persist the exact configured HTTPS sign-in callback.");
        Require(GetStrings(storedRepresentation, "webOrigins").SequenceEqual([razorOrigin]),
            "Keycloak did not persist the exact configured HTTPS web origin.");
        Require((storedRepresentation["attributes"] as JsonObject)?["post.logout.redirect.uris"]?.GetValue<string>()
                == signOutCallback,
            "Keycloak did not persist the exact configured HTTPS post-logout callback.");

        return storedRepresentation;
    }

    private async Task VerifyOpenIdConfigurationAsync()
    {
        using var response = await client.GetAsync($"{settings.BaseUrl}/realms/{Realm}/.well-known/openid-configuration");
        await EnsureSuccessAsync(response, "Keycloak OpenID discovery request failed");
        using var discovery = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        var root = discovery.RootElement;
        Require(root.GetProperty("issuer").GetString() == $"{settings.BaseUrl}/realms/{Realm}",
            "Keycloak discovery issuer does not match the configured local issuer.");
        Require(root.TryGetProperty("pushed_authorization_request_endpoint", out var parEndpoint)
                && Uri.TryCreate(parEndpoint.GetString(), UriKind.Absolute, out _),
            "Keycloak discovery does not advertise a valid PAR endpoint.");
    }

    private static readonly string[] ExpectedClientIds =
    [
        "ctrleat-client",
        "ctrleat-mealplans-client",
        "ctrleat-razor-client",
        "ctrleat-storage-locations-service",
        "ctrleat-grocery-lists-service",
        "ctrleat-daily-meal-plans-service",
        "ctrleat-recipes-service"
    ];

    private async Task<string> GetAdminAccessTokenAsync()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, adminTokenEndpoint)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "password",
                ["client_id"] = "admin-cli",
                ["username"] = settings.AdminUsername,
                ["password"] = settings.AdminPassword
            })
        };

        using var response = await client.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"Keycloak bootstrap administrator authentication failed ({(int)response.StatusCode}).");
        }

        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        return json.RootElement.GetProperty("access_token").GetString()
            ?? throw new InvalidOperationException("Keycloak returned no administrator access token.");
    }

    private async Task VerifyClientsAsync(IReadOnlyDictionary<string, JsonObject> clients)
    {
        foreach (var (clientId, clientRepresentation) in clients)
        {
            Require(GetBoolean(clientRepresentation, "enabled"), $"Client '{clientId}' is disabled.");
            if (clientId == "ctrleat-razor-client" && settings.RazorPublicBaseUrl is not null)
            {
                Require(GetStrings(clientRepresentation, "redirectUris")
                        .SequenceEqual([$"{settings.RazorPublicBaseUrl}/signin-oidc"]),
                    "The Razor client must have only the exact configured HTTPS sign-in callback.");
                Require(GetStrings(clientRepresentation, "webOrigins")
                        .SequenceEqual([settings.RazorPublicBaseUrl]),
                    "The Razor client must have only the exact configured HTTPS web origin.");
                Require((clientRepresentation["attributes"] as JsonObject)?["post.logout.redirect.uris"]?.GetValue<string>()
                        == $"{settings.RazorPublicBaseUrl}/signout-callback-oidc",
                    "The Razor client must have only the exact configured HTTPS post-logout callback.");
            }

            var isConfidential = settings.ClientSecrets.ContainsKey(clientId);
            Require(GetBoolean(clientRepresentation, "publicClient") != isConfidential,
                $"Client '{clientId}' has an unexpected public/confidential setting.");
            if (isConfidential)
            {
                Require(GetString(clientRepresentation, "clientAuthenticatorType") == "client-secret",
                    $"Client '{clientId}' must use client-secret authentication.");
            }
            Require(GetBoolean(clientRepresentation, "standardFlowEnabled") == (clientId is "ctrleat-client" or "ctrleat-mealplans-client" or "ctrleat-razor-client"),
                $"Client '{clientId}' has an unexpected authorization-code flow setting.");
            Require(!GetBoolean(clientRepresentation, "implicitFlowEnabled") && !GetBoolean(clientRepresentation, "directAccessGrantsEnabled"),
                $"Client '{clientId}' has an unexpected interactive grant enabled.");
            Require(!GetBoolean(clientRepresentation, "fullScopeAllowed"),
                $"Client '{clientId}' must not allow full scope.");
            if (clientId.EndsWith("-service", StringComparison.Ordinal))
            {
                Require(GetBoolean(clientRepresentation, "serviceAccountsEnabled"),
                    $"Service client '{clientId}' has no service account.");
            }

            var attributes = clientRepresentation["attributes"] as JsonObject;
            Require(attributes?["pkce.code.challenge.method"]?.GetValue<string>() == "S256"
                    || clientId.EndsWith("-service", StringComparison.Ordinal),
                $"Interactive client '{clientId}' must require PKCE S256.");

            var clientUuid = GetString(clientRepresentation, "id");
            var defaultScopes = await GetScopeNamesAsync($"{AdminRealm}/clients/{clientUuid}/default-client-scopes");
            var optionalScopes = await GetScopeNamesAsync($"{AdminRealm}/clients/{clientUuid}/optional-client-scopes");
            var expectedDefaultScopes = clientId is "ctrleat-client" or "ctrleat-mealplans-client" or "ctrleat-razor-client"
                ? new[] { "basic", "profile" }
                : [];
            var expectedOptionalScopes = ClientScopes[clientId];
            Require(SetEquals(defaultScopes, expectedDefaultScopes), $"Client '{clientId}' has unexpected default scopes.");
            Require(SetEquals(optionalScopes, expectedOptionalScopes), $"Client '{clientId}' has unexpected optional scopes.");
        }
    }

    private async Task VerifyScopesAsync()
    {
        var scopeNodes = await GetArrayAsync($"{AdminRealm}/client-scopes");
        var relevantScopes = scopeNodes
            .OfType<JsonObject>()
            .Where(scope => ApiAudiences.ContainsKey(GetString(scope, "name"))
                || GetString(scope, "name") is "basic" or "profile")
            .ToDictionary(scope => GetString(scope, "name"), StringComparer.Ordinal);
        Require(relevantScopes.Count == 14, "The imported realm must contain exactly fourteen required client scopes.");

        foreach (var (scopeName, audience) in ApiAudiences)
        {
            var scope = relevantScopes[scopeName];
            Require((scope["attributes"] as JsonObject)?["include.in.token.scope"]?.GetValue<string>() == "true",
                $"Scope '{scopeName}' must be included in the token scope claim.");
            var scopeId = GetString(scope, "id");
            var mappers = await GetArrayAsync($"{AdminRealm}/client-scopes/{scopeId}/protocol-mappers/models");
            var audienceMappers = mappers.OfType<JsonObject>()
                .Where(mapper => GetString(mapper, "protocolMapper") == "oidc-audience-mapper"
                    && (mapper["config"] as JsonObject)?["included.custom.audience"]?.GetValue<string>() == audience
                    && (mapper["config"] as JsonObject)?["access.token.claim"]?.GetValue<string>() == "true"
                    && (mapper["config"] as JsonObject)?["id.token.claim"]?.GetValue<string>() == "false")
                .ToArray();
            Require(audienceMappers.Length == 1, $"Scope '{scopeName}' must contain exactly one correct audience mapper.");
        }
    }

    private async Task VerifyServiceTokensAsync()
    {
        foreach (var (clientId, scopes) in ServiceTokenScopes)
        {
            var secret = settings.ClientSecrets[clientId];
            using var request = new HttpRequestMessage(HttpMethod.Post, serviceTokenEndpoint)
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials",
                    ["client_id"] = clientId,
                    ["client_secret"] = secret,
                    ["scope"] = string.Join(' ', scopes)
                })
            };
            using var response = await client.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"Service client '{clientId}' credential verification failed ({(int)response.StatusCode}).");
            }

            using var tokenJson = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
            var accessToken = tokenJson.RootElement.GetProperty("access_token").GetString()
                ?? throw new InvalidOperationException($"Service client '{clientId}' returned no access token.");
            VerifyTokenClaims(clientId, accessToken, scopes);
        }
    }

    private void VerifyTokenClaims(string clientId, string accessToken, IReadOnlyCollection<string> expectedScopes)
    {
        var parts = accessToken.Split('.');
        Require(parts.Length == 3, $"Service token for '{clientId}' is not a JWT.");
        var payload = parts[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + ((4 - payload.Length % 4) % 4), '=');
        using var token = JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
        var root = token.RootElement;
        Require(root.GetProperty("iss").GetString() == $"{settings.BaseUrl}/realms/{Realm}",
            $"Service token issuer for '{clientId}' is incorrect.");
        var tokenScopes = (root.GetProperty("scope").GetString() ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        Require(SetEquals(tokenScopes, expectedScopes), $"Service token scopes for '{clientId}' are incorrect.");
        var audiences = root.GetProperty("aud").ValueKind == JsonValueKind.Array
            ? root.GetProperty("aud").EnumerateArray().Select(value => value.GetString() ?? string.Empty)
            : [root.GetProperty("aud").GetString() ?? string.Empty];
        var expectedAudiences = expectedScopes.Select(scope => ApiAudiences[scope]).Distinct(StringComparer.Ordinal);
        Require(SetEquals(audiences, expectedAudiences), $"Service token audiences for '{clientId}' are incorrect.");
        Require(root.TryGetProperty("sub", out var subject) && !string.IsNullOrWhiteSpace(subject.GetString()),
            $"Service token for '{clientId}' has no subject.");
    }

    private async Task<JsonObject> GetClientAsync(string clientId)
    {
        var clients = await GetArrayAsync($"{AdminRealm}/clients?clientId={Uri.EscapeDataString(clientId)}");
        var matches = clients.OfType<JsonObject>()
            .Where(candidate => GetString(candidate, "clientId") == clientId)
            .ToArray();
        Require(matches.Length == 1, $"Expected exactly one Keycloak client named '{clientId}'.");
        return matches[0];
    }

    private async Task<string[]> GetScopeNamesAsync(string path)
    {
        var scopes = await GetArrayAsync(path);
        return scopes.OfType<JsonObject>().Select(scope => GetString(scope, "name")).ToArray();
    }

    private async Task<JsonArray> GetArrayAsync(string path)
    {
        using var request = CreateAdminRequest(HttpMethod.Get, path);
        using var response = await client.SendAsync(request);
        await EnsureSuccessAsync(response, "Keycloak Admin API request failed");
        return (JsonArray)(await JsonNode.ParseAsync(await response.Content.ReadAsStreamAsync())
            ?? throw new InvalidOperationException("Keycloak returned an empty Admin API response."));
    }

    private async Task<JsonObject> GetJsonAsync(string path)
    {
        using var request = CreateAdminRequest(HttpMethod.Get, path);
        using var response = await client.SendAsync(request);
        await EnsureSuccessAsync(response, "Keycloak Admin API request failed");
        return (JsonObject)(await JsonNode.ParseAsync(await response.Content.ReadAsStreamAsync())
            ?? throw new InvalidOperationException("Keycloak returned an empty Admin API response."));
    }

    private async Task SendJsonAsync(HttpMethod method, string path, JsonNode body)
    {
        using var request = CreateAdminRequest(method, path);
        request.Content = JsonContent.Create(body);
        using var response = await client.SendAsync(request);
        await EnsureSuccessAsync(response, "Keycloak Admin API update failed");
    }

    private HttpRequestMessage CreateAdminRequest(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, $"{settings.BaseUrl}{path}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", adminAccessToken);
        return request;
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, string message)
    {
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"{message} ({(int)response.StatusCode}).");
        }

        await Task.CompletedTask;
    }

    private static string GetString(JsonObject value, string name) =>
        value[name]?.GetValue<string>() ?? throw new InvalidOperationException($"Keycloak response is missing '{name}'.");

    private static string[] GetStrings(JsonObject value, string name) =>
        value[name] is JsonArray array
            ? array.Select(node => node?.GetValue<string>() ?? string.Empty).ToArray()
            : [];

    private static bool GetBoolean(JsonObject value, string name) =>
        value[name]?.GetValue<bool>() ?? false;

    private static bool SetEquals(IEnumerable<string> left, IEnumerable<string> right) =>
        new HashSet<string>(left, StringComparer.Ordinal).SetEquals(right);

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
