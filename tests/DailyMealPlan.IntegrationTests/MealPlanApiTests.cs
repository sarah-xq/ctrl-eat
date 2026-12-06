using DailyMealPlan.Domain.Models;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DailyMealPlan.IntegrationTests;

public sealed class MealPlanApiTests : IDisposable
{
    private const string Issuer = "https://issuer.example.test";
    private const string Audience = "ctrleat-mealplans";
    private readonly string database = Path.Combine(Path.GetTempPath(), $"ctrleat-{Guid.NewGuid():N}.db");
    private readonly RSA signingKey = RSA.Create(2048);

    private WebApplicationFactory<Program> OpenApi() => new WebApplicationFactory<Program>()
        .WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:DailyMealPlan", $"Data Source={database};Pooling=False");
            builder.UseSetting("Authentication:Authority", Issuer);
            builder.UseSetting("Authentication:Audience", Audience);
            builder.UseSetting("LookupServices:IngredientBaseUrl", "http://ingredient.test/");
            builder.UseSetting("LookupServices:RecipeBaseUrl", "http://recipe.test/");
            builder.UseSetting("DependencyAuthentication:TokenEndpoint", "http://identity.test/token");
            builder.UseSetting("DependencyAuthentication:ClientId", "mealplans-test-service");
            builder.UseSetting("DependencyAuthentication:ClientSecret", "test-secret");
            builder.ConfigureTestServices(services =>
            {
                services.ConfigureHttpClientDefaults(client => client.ConfigurePrimaryHttpMessageHandler(() => new LookupHandler()));
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    var discovery = new OpenIdConnectConfiguration { Issuer = Issuer };
                    discovery.SigningKeys.Add(new RsaSecurityKey(signingKey) { KeyId = "test" });
                    options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(discovery);
                });
            });
        });

    private string Token(string subject = "alice", string scope = "daily-meal-plans.read daily-meal-plans.write",
        string issuer = Issuer, string audience = Audience, bool expired = false, RSA? otherKey = null)
    {
        var now = DateTime.UtcNow;
        var key = new RsaSecurityKey(otherKey ?? signingKey) { KeyId = "test" };
        var jwt = new JwtSecurityToken(issuer, audience,
            [new Claim("sub", subject), new Claim("scope", scope)], now.AddHours(-2),
            expired ? now.AddHours(-1) : now.AddMinutes(10), new SigningCredentials(key, SecurityAlgorithms.RsaSha256));
        return new JwtSecurityTokenHandler().WriteToken(jwt);
    }

    private static void UseToken(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private const string Plans = "/api/daily-meal-plans";
    private static readonly object EmptyPlan = new { date = "2026-11-05", snacks = Array.Empty<object>() };

    private sealed class LookupHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Post && path.EndsWith("/token", StringComparison.Ordinal))
            {
                var body = await request.Content!.ReadAsStringAsync(token);
                Assert.Contains("grant_type=client_credentials", body);
                Assert.Contains("client_id=mealplans-test-service", body);
                Assert.Contains("client_secret=test-secret", body);
                if (body.Contains("scope=ingredients.read", StringComparison.Ordinal))
                {
                    Assert.DoesNotContain("recipes.read", body);
                    return TokenResponse("ingredients-test-token");
                }

                Assert.Contains("scope=recipes.read", body);
                Assert.DoesNotContain("ingredients.read", body);
                return TokenResponse("recipes-test-token");
            }

            if (path.StartsWith("/api/Ingredients/", StringComparison.Ordinal))
            {
                Assert.Equal("Bearer ingredients-test-token", request.Headers.Authorization?.ToString());
            }
            else if (path.StartsWith("/api/Recipes/", StringComparison.Ordinal))
            {
                Assert.Equal("Bearer recipes-test-token", request.Headers.Authorization?.ToString());
            }

            return path switch
            {
                "/api/Recipes/1" => Json(HttpStatusCode.OK, new { id = 1, name = "Soup", totalCalories = 40 }),
                "/api/Ingredients/1" => Json(HttpStatusCode.OK, new { id = 1, name = "Rice", calories = 40 }),
                "/api/Recipes/503" or "/api/Ingredients/503" => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable),
                "/api/Recipes/408" or "/api/Ingredients/408" => new HttpResponseMessage(HttpStatusCode.RequestTimeout),
                "/api/Recipes/401" or "/api/Ingredients/401" => new HttpResponseMessage(HttpStatusCode.Unauthorized),
                "/api/Recipes/403" or "/api/Ingredients/403" => new HttpResponseMessage(HttpStatusCode.Forbidden),
                "/api/Recipes/502" or "/api/Ingredients/502" => new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("not-json", Encoding.UTF8, "application/json")
                },
                "/api/Recipes/504" => Json(HttpStatusCode.OK, new { id = 999, name = "Wrong", totalCalories = 1 }),
                "/api/Ingredients/504" => Json(HttpStatusCode.OK, new { id = 999, name = "Wrong", calories = 1 }),
                "/api/Recipes/505" => Json(HttpStatusCode.OK, new { id = 505, totalCalories = 1 }),
                "/api/Ingredients/505" => Json(HttpStatusCode.OK, new { id = 505, calories = 1 }),
                "/api/Recipes/500" or "/api/Ingredients/500" => throw new HttpRequestException("synthetic transport failure"),
                "/api/Recipes/509" or "/api/Ingredients/509" => throw new TaskCanceledException("synthetic timeout"),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound)
            };
        }

        private static HttpResponseMessage TokenResponse(string token) =>
            Json(HttpStatusCode.OK, new { access_token = token, expires_in = 120 });

        private static HttpResponseMessage Json(HttpStatusCode status, object payload) => new(status)
        {
            Content = JsonContent.Create(payload)
        };
    }

    [Theory]
    [InlineData("breakfastRecipeId")]
    [InlineData("lunchRecipeId")]
    [InlineData("dinnerRecipeId")]
    public async Task MissingMealRecipeReferenceReturnsBadRequestWithoutPersistence(string field)
    {
        using var host = OpenApi();
        using var client = host.CreateClient();
        UseToken(client, Token());

        using var response = await client.PostAsJsonAsync(Plans, new Dictionary<string, object?>
        {
            ["date"] = "2026-11-06",
            [field] = 999
        });
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(field, body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("recipe", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("999", body, StringComparison.Ordinal);
        var plans = await client.GetFromJsonAsync<JsonElement[]>(Plans);
        Assert.NotNull(plans);
        Assert.Empty(plans);
    }

    [Theory]
    [InlineData(true, "recipe")]
    [InlineData(false, "ingredient")]
    public async Task MissingSnackReferenceRemainsBadRequestWithReferenceTypeDetails(
        bool isRecipe,
        string referenceType)
    {
        using var host = OpenApi();
        using var client = host.CreateClient();
        UseToken(client, Token());

        using var response = await client.PostAsJsonAsync(Plans, new
        {
            date = "2026-11-06",
            snacks = new[] { new { isRecipe, itemId = 999, quantity = 1m, unit = "cup" } }
        });
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Snacks[0].ItemId", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(referenceType, body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("999", body, StringComparison.Ordinal);
        var plans = await client.GetFromJsonAsync<JsonElement[]>(Plans);
        Assert.NotNull(plans);
        Assert.Empty(plans);
    }

    [Fact]
    public async Task UpdatingMissingMealPlanReturnsNotFound()
    {
        using var host = OpenApi();
        using var client = host.CreateClient();
        UseToken(client, Token());

        using var response = await client.PutAsJsonAsync(Plans + "/999", EmptyPlan);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var plans = await client.GetFromJsonAsync<JsonElement[]>(Plans);
        Assert.NotNull(plans);
        Assert.Empty(plans);
    }

    [Theory]
    [InlineData(true, 401, HttpStatusCode.BadGateway)]
    [InlineData(true, 403, HttpStatusCode.BadGateway)]
    [InlineData(true, 502, HttpStatusCode.BadGateway)]
    [InlineData(true, 504, HttpStatusCode.BadGateway)]
    [InlineData(true, 505, HttpStatusCode.BadGateway)]
    [InlineData(false, 401, HttpStatusCode.BadGateway)]
    [InlineData(false, 403, HttpStatusCode.BadGateway)]
    [InlineData(false, 502, HttpStatusCode.BadGateway)]
    [InlineData(false, 504, HttpStatusCode.BadGateway)]
    [InlineData(false, 505, HttpStatusCode.BadGateway)]
    [InlineData(true, 408, HttpStatusCode.ServiceUnavailable)]
    [InlineData(true, 503, HttpStatusCode.ServiceUnavailable)]
    [InlineData(true, 500, HttpStatusCode.ServiceUnavailable)]
    [InlineData(true, 509, HttpStatusCode.ServiceUnavailable)]
    [InlineData(false, 408, HttpStatusCode.ServiceUnavailable)]
    [InlineData(false, 503, HttpStatusCode.ServiceUnavailable)]
    [InlineData(false, 500, HttpStatusCode.ServiceUnavailable)]
    [InlineData(false, 509, HttpStatusCode.ServiceUnavailable)]
    public async Task DependencyFailuresAreMappedWithoutLeakingUpstreamDetails(
        bool isRecipe,
        int itemId,
        HttpStatusCode expectedStatus)
    {
        using var host = OpenApi();
        using var client = host.CreateClient();
        UseToken(client, Token());

        using var response = await client.PostAsJsonAsync(Plans, new
        {
            date = "2026-11-06",
            snacks = new[] { new { isRecipe, itemId, quantity = 1m, unit = "serving" } }
        });
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.DoesNotContain("not-json", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("synthetic", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task HealthTokenValidationAndSeparateScopes()
    {
        using var host = OpenApi();
        using var client = host.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Plans)).StatusCode);
        using var forged = RSA.Create(2048);
        foreach (var token in new[] { "garbage", Token(expired: true), Token(issuer: "https://impostor.test"),
            Token(audience: "ctrleat-users"), Token(otherKey: forged) })
        {
            UseToken(client, token);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Plans)).StatusCode);
        }
        UseToken(client, Token(scope: "daily-meal-plans.read"));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Plans)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Plans, EmptyPlan)).StatusCode);
        UseToken(client, Token(scope: "daily-meal-plans.write"));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Plans)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(Plans, EmptyPlan)).StatusCode);
    }

    [Fact]
    public async Task OwnerAndSavedCaloriesSurviveLookupFailuresAndRestart()
    {
        string item;
        using (var host = OpenApi())
        using (var client = host.CreateClient())
        {
            UseToken(client, Token());
            var creation = await client.PostAsJsonAsync(Plans, new {
                date = "2026-11-05", userId = "bob", breakfastRecipeId = 1, lunchRecipeId = 1, dinnerRecipeId = 1,
                snacks = new[] { new { isRecipe = true, itemId = 1, quantity = 0.5m, unit = "serving" },
                                new { isRecipe = false, itemId = 1, quantity = 2m, unit = "cup" } }
            });
            Assert.Equal(HttpStatusCode.Created, creation.StatusCode);
            var created = await creation.Content.ReadFromJsonAsync<JsonElement>();
            item = Plans + "/" + created.GetProperty("id").GetInt32();
            Assert.Equal(220m, created.GetProperty("totalCalories").GetDecimal());
            var invalid = await client.PutAsJsonAsync(item, new { date = "2026-11-06", lunchRecipeId = 999 });
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            Assert.Contains("lunch", await invalid.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.PutAsJsonAsync(item, new { date = "2026-11-06", dinnerRecipeId = 503 })).StatusCode);
            UseToken(client, Token("bob"));
            Assert.Empty((await client.GetFromJsonAsync<JsonElement[]>(Plans + "?date=2026-11-05"))!);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(item)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(item, EmptyPlan)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(item)).StatusCode);
            Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync(Plans, EmptyPlan)).StatusCode);
        }
        using var restarted = OpenApi();
        using var reader = restarted.CreateClient();
        UseToken(reader, Token());
        var persisted = Assert.Single((await reader.GetFromJsonAsync<JsonElement[]>(Plans + "?date=2026-11-05"))!);
        Assert.Equal(220m, persisted.GetProperty("totalCalories").GetDecimal());
        Assert.Empty((await reader.GetFromJsonAsync<JsonElement[]>(Plans + "?date=2026-11-06"))!);
        (await reader.PutAsJsonAsync(item, EmptyPlan)).EnsureSuccessStatusCode();
        var cleared = await reader.GetFromJsonAsync<JsonElement>(item);
        Assert.Equal(0m, cleared.GetProperty("totalCalories").GetDecimal());
        Assert.Empty(cleared.GetProperty("snacks").EnumerateArray());
        Assert.Equal(HttpStatusCode.NoContent, (await reader.DeleteAsync(item)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await reader.GetAsync(item)).StatusCode);
    }

    public void Dispose()
    {
        signingKey.Dispose();
        File.Delete(database);
    }
}
