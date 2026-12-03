using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Recipe.Api.Dependencies;
using Recipe.Api.DTOs;
using Recipe.Data;

namespace Recipe.ApiTests;

public sealed class RecipesApiTests
{
    private const string Issuer = "https://recipe-issuer.test";
    private const string Audience = "recipe-api-tests";

    [Fact]
    public async Task HealthIsPublicAndPoliciesAndJwtValidationAreIndependent()
    {
        using var host = new TestHost();
        var client = host.Client;
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/Recipes")).StatusCode);
        using var forged = RSA.Create(2048);
        foreach (var token in new[]
        {
            "malformed", host.CreateToken("recipes.read", expired: true),
            host.CreateToken("recipes.read", issuer: "https://wrong.test"),
            host.CreateToken("recipes.read", audience: "wrong-audience"),
            host.CreateToken("recipes.read", key: forged), host.CreateToken("recipes.read", includeSubject: false)
        })
        {
            SetToken(client, token);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/Recipes")).StatusCode);
        }

        SetToken(client, host.CreateToken("recipes.read"));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/Recipes")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/Recipes", ValidRequest())).StatusCode);
        SetToken(client, host.CreateToken("recipes.write"));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/Recipes")).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/Recipes", ValidRequest())).StatusCode);
    }

    [Fact]
    public async Task CrudAndDailyMealPlanLookupContractArePreserved()
    {
        using var host = new TestHost();
        SetToken(host.Client, host.CreateToken("recipes.read recipes.write"));
        using var createdResponse = await host.Client.PostAsJsonAsync("/api/Recipes", ValidRequest());
        Assert.Equal(HttpStatusCode.Created, createdResponse.StatusCode);
        var created = await createdResponse.Content.ReadFromJsonAsync<JsonElement>();
        var id = created.GetProperty("id").GetInt32();
        Assert.Equal("Rice bowl", created.GetProperty("name").GetString());
        Assert.True(created.TryGetProperty("totalCalories", out _));
        Assert.True(created.GetProperty("ingredients")[0].GetProperty("ingredientAvailable").GetBoolean());
        Assert.Equal($"/api/Recipes/{id}", createdResponse.Headers.Location?.AbsolutePath);

        using var getResponse = await host.Client.GetAsync($"/api/Recipes/{id}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var lookup = await getResponse.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(id, lookup.GetProperty("id").GetInt32());
        Assert.Equal("Rice bowl", lookup.GetProperty("name").GetString());
        Assert.Equal(100m, lookup.GetProperty("totalCalories").GetDecimal());

        Assert.Equal(HttpStatusCode.OK, (await host.Client.PutAsJsonAsync($"/api/Recipes/{id}", ValidRequest("Updated bowl"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.PostAsJsonAsync($"/api/Recipes/{id}/ingredients", new RecipeIngredientRequest { IngredientId = 2, Quantity = 1, Unit = "cup" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.DeleteAsync($"/api/Recipes/{id}/ingredients/2")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.DeleteAsync($"/api/Recipes/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync($"/api/Recipes/{id}")).StatusCode);
    }

    [Fact]
    public async Task MissingIngredientReadIsVisibleAndUpdateCanRemoveStaleReference()
    {
        using var host = new TestHost();
        SetToken(host.Client, host.CreateToken("recipes.read recipes.write"));
        using var created = await host.Client.PostAsJsonAsync("/api/Recipes", ValidRequest());
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        host.Ingredients.MissingIds.Add(1);
        var missing = await host.Client.GetFromJsonAsync<JsonElement>($"/api/Recipes/{id}");
        var ingredient = missing.GetProperty("ingredients")[0];
        Assert.False(ingredient.GetProperty("ingredientAvailable").GetBoolean());
        Assert.Equal(1, ingredient.GetProperty("ingredientId").GetInt32());
        Assert.Equal(string.Empty, ingredient.GetProperty("ingredientName").GetString());
        Assert.Equal(100m, missing.GetProperty("totalCalories").GetDecimal());

        using var updated = await host.Client.PutAsJsonAsync($"/api/Recipes/{id}", ValidRequest("Edited", includeMissing: false));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
    }

    [Fact]
    public async Task InvalidIngredientAndDependencyFailuresHaveDistinctPublicStatuses()
    {
        using var host = new TestHost();
        SetToken(host.Client, host.CreateToken("recipes.read recipes.write"));
        host.Ingredients.MissingIds.Add(1);
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Client.PostAsJsonAsync("/api/Recipes", ValidRequest())).StatusCode);

        host.Ingredients.Failure = IngredientDependencyFailure.Unavailable;
        using var unavailable = await host.Client.PostAsJsonAsync("/api/Recipes", ValidRequest());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
        Assert.DoesNotContain("offline", await unavailable.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        host.Ingredients.Failure = IngredientDependencyFailure.AuthenticationRejected;
        Assert.Equal(HttpStatusCode.BadGateway, (await host.Client.PostAsJsonAsync("/api/Recipes", ValidRequest())).StatusCode);
        host.Ingredients.Failure = IngredientDependencyFailure.InvalidResponse;
        Assert.Equal(HttpStatusCode.BadGateway, (await host.Client.PostAsJsonAsync("/api/Recipes", ValidRequest())).StatusCode);
    }

    [Fact]
    public async Task SearchByNameAndAuthorReturnsDailyMealPlanFields()
    {
        using var host = new TestHost();
        SetToken(host.Client, host.CreateToken("recipes.read recipes.write"));
        (await host.Client.PostAsJsonAsync("/api/Recipes", ValidRequest("Brown rice", "Alex"))).EnsureSuccessStatusCode();
        (await host.Client.PostAsJsonAsync("/api/Recipes", ValidRequest("Rice flour", "Sam"))).EnsureSuccessStatusCode();
        SetToken(host.Client, host.CreateToken("recipes.read"));
        var search = await host.Client.GetFromJsonAsync<List<JsonElement>>("/api/Recipes?name=rice&author=Sam");
        Assert.Equal(2, search!.Count);
        Assert.All(search, item => Assert.True(item.TryGetProperty("totalCalories", out _)));
        var byAuthor = await host.Client.GetFromJsonAsync<List<JsonElement>>("/api/Recipes?author=Alex");
        Assert.Equal("Brown rice", Assert.Single(byAuthor!).GetProperty("name").GetString());
    }

    private static CreateRecipeRequest ValidRequest(string name = "Rice bowl", string author = "Chef", bool includeMissing = true) => new()
    {
        Name = name,
        Author = author,
        TotalTimeMinutes = 30,
        CookTimeMinutes = 10,
        Description = "Rice",
        Ingredients = includeMissing
            ? [new RecipeIngredientRequest { IngredientId = 1, Quantity = 2, Unit = "g" }]
            : [new RecipeIngredientRequest { IngredientId = 2, Quantity = 1, Unit = "cup" }]
    };

    private static void SetToken(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private sealed class FakeIngredientClient : IIngredientClient
    {
        public HashSet<int> MissingIds { get; } = [];
        public IngredientDependencyFailure? Failure { get; set; }

        public Task<IngredientLookup?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            if (Failure is { } failure)
                throw new IngredientDependencyException(failure, "synthetic failure detail");
            if (MissingIds.Contains(id)) return Task.FromResult<IngredientLookup?>(null);
            return Task.FromResult<IngredientLookup?>(new IngredientLookup(id, $"Ingredient {id}", "Grains", 50));
        }
    }

    private sealed class TestHost : IDisposable
    {
        private readonly string databasePath = Path.Combine(Path.GetTempPath(), $"recipe-api-{Guid.NewGuid():N}.db");
        private readonly RSA signingKey = RSA.Create(2048);
        private readonly WebApplicationFactory<Program> factory;
        public HttpClient Client { get; }
        public FakeIngredientClient Ingredients { get; } = new();

        public TestHost()
        {
            factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.UseSetting("ConnectionStrings:Recipe", $"Data Source={databasePath};Pooling=False");
                builder.UseSetting("Authentication:Authority", Issuer);
                builder.UseSetting("Authentication:Audience", Audience);
                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<DbContextOptions<RecipeDbContext>>();
                    services.RemoveAll<RecipeDbContext>();
                    services.AddDbContext<RecipeDbContext>(options => options.UseSqlite($"Data Source={databasePath};Pooling=False"));
                    services.RemoveAll<IIngredientClient>();
                    services.AddSingleton<IIngredientClient>(Ingredients);
                    services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                    {
                        var discovery = new OpenIdConnectConfiguration { Issuer = Issuer };
                        discovery.SigningKeys.Add(new RsaSecurityKey(signingKey) { KeyId = "recipe-test" });
                        options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(discovery);
                    });
                });
            });
            Client = factory.CreateClient();
        }

        public string CreateToken(string scope, string issuer = Issuer, string audience = Audience,
            bool expired = false, RSA? key = null, bool includeSubject = true)
        {
            var now = DateTime.UtcNow;
            var claims = new List<Claim>();
            if (includeSubject) claims.Add(new Claim("sub", "recipe-test-client"));
            claims.Add(new Claim("scope", scope));
            var jwt = new JwtSecurityToken(issuer, audience, claims, now.AddMinutes(-2),
                expired ? now.AddMinutes(-1) : now.AddMinutes(10),
                new SigningCredentials(new RsaSecurityKey(key ?? signingKey) { KeyId = "recipe-test" }, SecurityAlgorithms.RsaSha256));
            return new JwtSecurityTokenHandler().WriteToken(jwt);
        }

        public void Dispose()
        {
            Client.Dispose();
            factory.Dispose();
            signingKey.Dispose();
            SqliteConnection.ClearAllPools();
            foreach (var suffix in new[] { string.Empty, "-shm", "-wal" })
            {
                var path = databasePath + suffix;
                if (File.Exists(path)) File.Delete(path);
            }
        }
    }
}
