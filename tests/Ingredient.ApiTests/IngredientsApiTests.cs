using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Ingredient.Api.DTOs;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Ingredient.ApiTests;

public sealed class IngredientsApiTests
{
    private const string TestIssuer = "https://ingredient-issuer.test";
    private const string TestAudience = "ingredient-api-tests";

    [Fact]
    public async Task HealthIsPublicAndProtectedRoutesValidateTokensAndSeparateScopes()
    {
        using var host = CreateHost();
        var client = host.Client;

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/Ingredients")).StatusCode);

        using var forgedKey = RSA.Create(2048);
        foreach (var token in new[]
        {
            "not-a-jwt",
            host.CreateToken("ingredients.read", expired: true),
            host.CreateToken("ingredients.read", issuer: "https://wrong-issuer.test"),
            host.CreateToken("ingredients.read", audience: "wrong-audience"),
            host.CreateToken("ingredients.read", otherKey: forgedKey),
            host.CreateToken("ingredients.read", includeSubject: false)
        })
        {
            SetToken(client, token);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/Ingredients")).StatusCode);
        }

        SetToken(client, host.CreateToken("ingredients.read"));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/Ingredients")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync("/api/Ingredients", Request("Rice", "Grains"))).StatusCode);

        SetToken(client, host.CreateToken("ingredients.write"));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/Ingredients")).StatusCode);
        using var created = await client.PostAsJsonAsync("/api/Ingredients", Request("Rice", "Grains"));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
    }

    [Fact]
    public async Task CrudPreservesLegacyRoutesStatusesAndResponseFields()
    {
        using var host = CreateHost();
        SetToken(host.Client, host.CreateToken("ingredients.read ingredients.write"));

        using var createResponse = await host.Client.PostAsJsonAsync(
            "/api/Ingredients",
            Request("  Brown rice  ", "  Grains  ", DateTime.UtcNow.AddDays(1), 123.5m));

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var createdJson = await createResponse.Content.ReadFromJsonAsync<JsonElement>();
        var id = createdJson.GetProperty("id").GetInt32();
        Assert.Equal($"/api/Ingredients/{id}", createResponse.Headers.Location?.AbsolutePath);
        Assert.Equal("Brown rice", createdJson.GetProperty("name").GetString());
        Assert.Equal("Grains", createdJson.GetProperty("foodGroup").GetString());
        Assert.Equal(123.5m, createdJson.GetProperty("calories").GetDecimal());
        Assert.True(createdJson.TryGetProperty("expiryDate", out _));
        Assert.True(createdJson.TryGetProperty("createdAt", out _));
        Assert.False(createdJson.TryGetProperty("updatedAt", out _));

        using var getResponse = await host.Client.GetAsync($"/api/Ingredients/{id}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var fetched = await getResponse.Content.ReadFromJsonAsync<IngredientResponse>();
        Assert.Equal(id, fetched!.Id);

        using var updateResponse = await host.Client.PutAsJsonAsync(
            $"/api/Ingredients/{id}", Request("White rice", "Grains", null, 130));
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        var updated = await updateResponse.Content.ReadFromJsonAsync<IngredientResponse>();
        Assert.Equal("White rice", updated!.Name);
        Assert.Null(updated.ExpiryDate);
        Assert.Equal(130, updated.Calories);

        Assert.Equal(HttpStatusCode.NoContent,
            (await host.Client.DeleteAsync($"/api/Ingredients/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await host.Client.GetAsync($"/api/Ingredients/{id}")).StatusCode);
    }

    [Fact]
    public async Task SearchPreservesPartialNameExactFoodGroupAndNamePriority()
    {
        using var host = CreateHost();
        SetToken(host.Client, host.CreateToken("ingredients.write"));
        (await host.Client.PostAsJsonAsync("/api/Ingredients", Request("Brown rice", "Grains"))).EnsureSuccessStatusCode();
        (await host.Client.PostAsJsonAsync("/api/Ingredients", Request("Rice flour", "Grains"))).EnsureSuccessStatusCode();
        (await host.Client.PostAsJsonAsync("/api/Ingredients", Request("Black beans", "Legumes"))).EnsureSuccessStatusCode();

        SetToken(host.Client, host.CreateToken("ingredients.read"));
        var byName = await host.Client.GetFromJsonAsync<List<IngredientResponse>>("/api/Ingredients?name=rIcE");
        var byFoodGroup = await host.Client.GetFromJsonAsync<List<IngredientResponse>>("/api/Ingredients?foodGroup=gRaInS");
        var both = await host.Client.GetFromJsonAsync<List<IngredientResponse>>(
            "/api/Ingredients?name=rice&foodGroup=Legumes");
        var all = await host.Client.GetFromJsonAsync<List<IngredientResponse>>("/api/Ingredients");

        Assert.Equal(new[] { "Brown rice", "Rice flour" }, byName!.Select(ingredient => ingredient.Name));
        Assert.Equal(new[] { "Brown rice", "Rice flour" }, byFoodGroup!.Select(ingredient => ingredient.Name));
        Assert.Equal(new[] { "Brown rice", "Rice flour" }, both!.Select(ingredient => ingredient.Name));
        Assert.Equal(3, all!.Count);
    }

    [Fact]
    public async Task InvalidRequestsAndMissingResourcesReturnClientErrors()
    {
        using var host = CreateHost();
        SetToken(host.Client, host.CreateToken("ingredients.read ingredients.write"));

        Assert.Equal(HttpStatusCode.BadRequest,
            (await host.Client.PostAsJsonAsync("/api/Ingredients", Request(" ", "Grains"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await host.Client.PostAsJsonAsync("/api/Ingredients", Request("Rice", "Grains", null, -1))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await host.Client.PutAsJsonAsync(
                "/api/Ingredients/1", Request("Rice", "Grains", DateTime.UtcNow.AddDays(-1), 10))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync("/api/Ingredients/999")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await host.Client.PutAsJsonAsync("/api/Ingredients/999", Request("Rice", "Grains"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.DeleteAsync("/api/Ingredients/999")).StatusCode);
    }

    [Fact]
    public async Task ReadPolicyAcceptsScpClaimConvention()
    {
        using var host = CreateHost();
        SetToken(host.Client, host.CreateToken("ingredients.read", scopeClaimType: "scp"));

        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync("/api/Ingredients")).StatusCode);
    }

    private static CreateIngredientRequest Request(
        string name,
        string foodGroup,
        DateTime? expiryDate = null,
        decimal calories = 10) => new()
    {
        Name = name,
        FoodGroup = foodGroup,
        ExpiryDate = expiryDate,
        Calories = calories
    };

    private static void SetToken(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private static TestHost CreateHost() => new();

    private sealed class TestHost : IDisposable
    {
        private readonly string databasePath = Path.Combine(Path.GetTempPath(), $"ingredient-api-{Guid.NewGuid():N}.db");
        private readonly RSA signingKey = RSA.Create(2048);
        private readonly WebApplicationFactory<Program> factory;
        public HttpClient Client { get; }

        public TestHost()
        {
            factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.UseSetting("ConnectionStrings:Ingredient", $"Data Source={databasePath};Pooling=False");
                builder.UseSetting("Authentication:Authority", TestIssuer);
                builder.UseSetting("Authentication:Audience", TestAudience);
                builder.ConfigureTestServices(services =>
                    services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                    {
                        var discovery = new OpenIdConnectConfiguration { Issuer = TestIssuer };
                        discovery.SigningKeys.Add(new RsaSecurityKey(signingKey) { KeyId = "ingredient-test" });
                        options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(discovery);
                    }));
            });
            Client = factory.CreateClient();
        }

        public string CreateToken(
            string scope,
            string issuer = TestIssuer,
            string audience = TestAudience,
            bool expired = false,
            RSA? otherKey = null,
            string scopeClaimType = "scope",
            bool includeSubject = true)
        {
            var now = DateTime.UtcNow;
            var key = new RsaSecurityKey(otherKey ?? signingKey) { KeyId = "ingredient-test" };
            var claims = new List<Claim>();
            if (includeSubject)
            {
                claims.Add(new Claim("sub", "ingredient-test-client"));
            }
            claims.Add(new Claim(scopeClaimType, scope));

            var token = new JwtSecurityToken(
                issuer,
                audience,
                claims,
                now.AddMinutes(-2),
                expired ? now.AddMinutes(-1) : now.AddMinutes(10),
                new SigningCredentials(key, SecurityAlgorithms.RsaSha256));
            return new JwtSecurityTokenHandler().WriteToken(token);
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
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
        }
    }
}
