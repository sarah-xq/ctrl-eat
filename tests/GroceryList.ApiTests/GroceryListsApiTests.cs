using System.Net;
using System.Net.Http.Json;
using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using GroceryList.Api.Clients;
using GroceryList.Api.DTOs;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using GroceryList.Data;

namespace GroceryList.ApiTests;

public sealed class GroceryListsApiTests
{
    private const string TestIssuer = "https://grocery-issuer.test";
    private const string TestAudience = "grocery-api-tests";

    [Fact]
    public async Task CreateGetUpdateAndDeleteUseTheAgreedRoutesAndResponseFields()
    {
        using var host = CreateHost();
        var client = host.Client;

        using var createResponse = await client.PostAsJsonAsync("/api/GroceryLists", Request(
            new DateTime(2026, 11, 12, 14, 30, 0), [1, 2, 1]));

        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<GroceryListResponse>();
        Assert.NotNull(created);
        Assert.True(created.Id > 0);
        Assert.Equal(new DateTime(2026, 11, 12), created.Date);
        Assert.True(created.CreatedAt > DateTime.MinValue);
        Assert.Equal(new[] { 1, 2 }, created.Ingredients.Select(ingredient => ingredient.Id));
        Assert.Equal("Milk", created.Ingredients[0].Name);
        Assert.Equal("Dairy", created.Ingredients[0].FoodGroup);
        Assert.Equal(150m, created.Ingredients[0].Calories);
        Assert.NotNull(createResponse.Headers.Location);

        using var getResponse = await client.GetAsync($"/api/GroceryLists/{created.Id}");
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        var fetched = await getResponse.Content.ReadFromJsonAsync<GroceryListResponse>();
        Assert.Equal(created.Id, fetched!.Id);

        using var updateResponse = await client.PutAsJsonAsync(
            $"/api/GroceryLists/{created.Id}", Request(new DateTime(2026, 11, 13, 9, 0, 0), [2]));
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);
        var updated = await updateResponse.Content.ReadFromJsonAsync<GroceryListResponse>();
        Assert.Equal(new DateTime(2026, 11, 13), updated!.Date);
        Assert.Equal(new[] { 2 }, updated.Ingredients.Select(ingredient => ingredient.Id));

        using var deleteResponse = await client.DeleteAsync($"/api/GroceryLists/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync($"/api/GroceryLists/{created.Id}")).StatusCode);
    }

    [Fact]
    public async Task GetGroceryListsFiltersByDateOnly()
    {
        using var host = CreateHost();
        var client = host.Client;
        await client.PostAsJsonAsync("/api/GroceryLists", Request(new DateTime(2026, 11, 12, 10, 0, 0)));
        await client.PostAsJsonAsync("/api/GroceryLists", Request(new DateTime(2026, 11, 12, 20, 0, 0)));
        await client.PostAsJsonAsync("/api/GroceryLists", Request(new DateTime(2026, 11, 13, 10, 0, 0)));

        using var response = await client.GetAsync("/api/GroceryLists?date=2026-11-12T23:15:00");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var results = await response.Content.ReadFromJsonAsync<List<GroceryListResponse>>();

        Assert.Equal(2, results!.Count);
        Assert.All(results, result => Assert.Equal(new DateTime(2026, 11, 12), result.Date));
    }

    [Fact]
    public async Task NullAndEmptyIngredientIdsAreAccepted()
    {
        using var host = CreateHost();
        var client = host.Client;

        using var nullResponse = await client.PostAsJsonAsync("/api/GroceryLists", Request(new DateTime(2026, 11, 12), null));
        using var emptyResponse = await client.PostAsJsonAsync("/api/GroceryLists", Request(new DateTime(2026, 11, 13), []));

        Assert.Equal(HttpStatusCode.Created, nullResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Created, emptyResponse.StatusCode);
        Assert.Empty((await nullResponse.Content.ReadFromJsonAsync<GroceryListResponse>())!.Ingredients);
        Assert.Empty((await emptyResponse.Content.ReadFromJsonAsync<GroceryListResponse>())!.Ingredients);
    }

    [Fact]
    public async Task NonpositiveIngredientIdsReturnBadRequest()
    {
        using var host = CreateHost();
        var client = host.Client;

        using var zeroResponse = await client.PostAsJsonAsync("/api/GroceryLists", Request(new DateTime(2026, 11, 12), [0]));
        using var negativeResponse = await client.PostAsJsonAsync("/api/GroceryLists", Request(new DateTime(2026, 11, 12), [-1]));

        Assert.Equal(HttpStatusCode.BadRequest, zeroResponse.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, negativeResponse.StatusCode);
    }

    [Fact]
    public async Task MissingDateReturnsBadRequestWithoutPersistingGroceryList()
    {
        using var host = CreateHost();
        var client = host.Client;

        using var response = await client.PostAsJsonAsync("/api/GroceryLists", new { ingredientIds = Array.Empty<int>() });
        using var listResponse = await client.GetAsync("/api/GroceryLists");
        var lists = await listResponse.Content.ReadFromJsonAsync<List<GroceryListResponse>>();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(lists!);
    }

    [Fact]
    public async Task MissingIngredientsReturnBadRequestWithoutPersistingCreateOrUpdate()
    {
        using var host = CreateHost();
        var client = host.Client;
        using var createResponse = await client.PostAsJsonAsync("/api/GroceryLists", Request(new DateTime(2026, 11, 12)));
        var created = await createResponse.Content.ReadFromJsonAsync<GroceryListResponse>();

        using var invalidCreate = await client.PostAsJsonAsync("/api/GroceryLists", Request(new DateTime(2026, 11, 13), [999]));
        using var invalidUpdate = await client.PutAsJsonAsync($"/api/GroceryLists/{created!.Id}", Request(new DateTime(2026, 11, 14), [999]));
        using var unchangedResponse = await client.GetAsync($"/api/GroceryLists/{created.Id}");
        var unchanged = await unchangedResponse.Content.ReadFromJsonAsync<GroceryListResponse>();

        Assert.Equal(HttpStatusCode.BadRequest, invalidCreate.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalidUpdate.StatusCode);
        Assert.Equal(new DateTime(2026, 11, 12), unchanged!.Date);
    }

    [Fact]
    public async Task MissingGroceryListIdsReturnNotFoundForGetUpdateAndDelete()
    {
        using var host = CreateHost();
        var client = host.Client;
        const int missingId = 999;

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/GroceryLists/{missingId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.PutAsJsonAsync($"/api/GroceryLists/{missingId}", Request(new DateTime(2026, 11, 12)))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/GroceryLists/{missingId}")).StatusCode);
    }

    [Fact]
    public async Task UnavailableIngredientDependencyReturnsServiceUnavailable()
    {
        using var host = CreateHost(new FakeIngredientClient(_ => throw new IngredientLookupUnavailableException()));

        using var response = await host.Client.PostAsJsonAsync(
            "/api/GroceryLists", Request(new DateTime(2026, 11, 12), [1]));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task MissingAndInvalidTokensReturnUnauthorized()
    {
        using var host = CreateHost();
        host.Client.DefaultRequestHeaders.Authorization = null;

        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync("/api/GroceryLists")).StatusCode);

        host.Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-jwt");
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync("/api/GroceryLists")).StatusCode);
    }

    [Fact]
    public async Task ExpiredWrongIssuerAndWrongAudienceTokensReturnUnauthorized()
    {
        using var host = CreateHost();

        host.SetToken("grocery-lists.read", expired: true);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync("/api/GroceryLists")).StatusCode);

        host.SetToken("grocery-lists.read", issuer: "https://wrong-issuer.test");
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync("/api/GroceryLists")).StatusCode);

        host.SetToken("grocery-lists.read", audience: "wrong-audience");
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync("/api/GroceryLists")).StatusCode);
    }

    [Fact]
    public async Task ValidTokenWithoutRequiredScopeReturnsForbidden()
    {
        using var host = CreateHost();
        host.SetToken("profile.read");

        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.GetAsync("/api/GroceryLists")).StatusCode);
    }

    [Fact]
    public async Task ReadScopedTokenCanReadButCannotWrite()
    {
        using var host = CreateHost();
        host.SetToken("grocery-lists.read");

        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync("/api/GroceryLists")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await host.Client.PostAsJsonAsync("/api/GroceryLists", Request(new DateTime(2026, 11, 12)))).StatusCode);
    }

    [Fact]
    public async Task ReadPolicyAcceptsScpClaimConvention()
    {
        using var host = CreateHost();
        host.SetToken("grocery-lists.read", scopeClaimType: "scp");

        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync("/api/GroceryLists")).StatusCode);
    }

    [Fact]
    public async Task WriteScopedTokenCanCreateUpdateAndDelete()
    {
        using var host = CreateHost();
        host.SetToken("grocery-lists.write");

        using var createResponse = await host.Client.PostAsJsonAsync(
            "/api/GroceryLists", Request(new DateTime(2026, 11, 12)));
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<GroceryListResponse>();

        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.GetAsync("/api/GroceryLists")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await host.Client.PutAsJsonAsync($"/api/GroceryLists/{created!.Id}", Request(new DateTime(2026, 11, 13)))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await host.Client.DeleteAsync($"/api/GroceryLists/{created.Id}")).StatusCode);
    }

    [Fact]
    public async Task HealthIsPublicWithoutToken()
    {
        using var host = CreateHost();
        host.Client.DefaultRequestHeaders.Authorization = null;

        using var response = await host.Client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task IngredientTimeoutReturnsServiceUnavailable()
    {
        using var host = CreateHost(new FakeIngredientClient(_ => throw new TimeoutException()));

        using var response = await host.Client.PostAsJsonAsync(
            "/api/GroceryLists", Request(new DateTime(2026, 11, 12), [1]));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task IngredientAuthorizationFailureReturnsBadGateway()
    {
        using var host = CreateHost(new FakeIngredientClient(_ => throw new IngredientUpstreamAuthorizationException(403)));

        using var response = await host.Client.PostAsJsonAsync(
            "/api/GroceryLists", Request(new DateTime(2026, 11, 12), [1]));

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
    }

    [Fact]
    public async Task InvalidIngredientResponseReturnsBadGatewayWithoutExposingDependencyDetails()
    {
        using var host = CreateHost(new FakeIngredientClient(_ =>
            throw new IngredientInvalidResponseException("synthetic dependency details")));

        using var response = await host.Client.PostAsJsonAsync(
            "/api/GroceryLists", Request(new DateTime(2026, 11, 12), [1]));
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Contains("invalid response", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("synthetic dependency details", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DeleteDoesNotCallIngredientClient()
    {
        var ingredientClient = new FakeIngredientClient();
        using var host = CreateHost(ingredientClient);
        using var createResponse = await host.Client.PostAsJsonAsync(
            "/api/GroceryLists", Request(new DateTime(2026, 11, 12), [1]));
        var created = await createResponse.Content.ReadFromJsonAsync<GroceryListResponse>();
        ingredientClient.ResetCallCount();

        using var deleteResponse = await host.Client.DeleteAsync($"/api/GroceryLists/{created!.Id}");

        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);
        Assert.Equal(0, ingredientClient.CallCount);
    }

    [Fact]
    public async Task TestingEnvironmentUsesDeterministicTestDouble()
    {
        using var host = CreateHost();

        using var response = await host.Client.PostAsJsonAsync(
            "/api/GroceryLists", Request(new DateTime(2026, 11, 12), [1]));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task ProductionEnvironmentUsesConfiguredDependencyAndDoesNotSimulateIngredients()
    {
        using var host = CreateHost(environment: "Production", ingredientApiBaseUrl: "https://127.0.0.1:1/");

        using var response = await host.Client.PostAsJsonAsync(
            "/api/GroceryLists", Request(new DateTime(2026, 11, 12), [1]));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    private static object Request(DateTime date, int[]? ingredientIds = null) => new
    {
        IngredientIds = ingredientIds,
        Date = date
    };

    private static TestHost CreateHost(
        FakeIngredientClient? ingredientClient = null,
        string environment = "Testing",
        string? ingredientApiBaseUrl = null)
    {
        var signingKey = RSA.Create(2048);
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("Authentication:Authority", TestIssuer);
            builder.UseSetting("Authentication:Audience", TestAudience);
            builder.UseSetting("IngredientApi:BaseUrl", ingredientApiBaseUrl ?? "http://ingredient.test/");
            builder.UseSetting("IngredientApi:TokenEndpoint", "http://127.0.0.1:1/token");
            builder.UseSetting("IngredientApi:ClientId", "grocery-test-service");
            builder.UseSetting("IngredientApi:ClientSecret", "test-secret");
            if (ingredientApiBaseUrl is not null)
            {
                builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                    new Dictionary<string, string?> { ["IngredientApi:BaseUrl"] = ingredientApiBaseUrl }));
            }

            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<DbContextOptions<GroceryListDbContext>>();
                services.RemoveAll<GroceryListDbContext>();
                var connection = new SqliteConnection("Data Source=:memory:");
                connection.Open();
                services.AddSingleton(connection);
                services.AddDbContext<GroceryListDbContext>((provider, options) =>
                    options.UseSqlite(provider.GetRequiredService<SqliteConnection>()));
                if (ingredientClient is not null || environment == "Testing")
                {
                    services.RemoveAll<IIngredientClient>();
                    services.AddSingleton<IIngredientClient>(ingredientClient ?? new FakeIngredientClient());
                }

                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    var discovery = new OpenIdConnectConfiguration { Issuer = TestIssuer };
                    discovery.SigningKeys.Add(new RsaSecurityKey(signingKey) { KeyId = "grocery-test" });
                    options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(discovery);
                });
            });
        });
        var host = new TestHost(factory, ingredientClient, signingKey);
        host.SetToken("grocery-lists.read grocery-lists.write");
        return host;
    }

    private sealed class TestHost(
        WebApplicationFactory<Program> factory,
        FakeIngredientClient? ingredientClient,
        RSA signingKey) : IDisposable
    {
        public HttpClient Client { get; } = factory.CreateClient();

        public void SetToken(
            string scope,
            bool expired = false,
            string issuer = TestIssuer,
            string audience = TestAudience,
            string scopeClaimType = "scope")
        {
            var now = DateTime.UtcNow;
            var credentials = new SigningCredentials(
                new RsaSecurityKey(signingKey) { KeyId = "grocery-test" },
                SecurityAlgorithms.RsaSha256);
            var token = new JwtSecurityToken(
                issuer,
                audience,
                [new Claim("sub", "grocery-test-user"), new Claim(scopeClaimType, scope)],
                now.AddMinutes(-2),
                expired ? now.AddMinutes(-1) : now.AddMinutes(10),
                credentials);
            var serialized = new JwtSecurityTokenHandler().WriteToken(token);
            Client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", serialized);
        }

        public void Dispose()
        {
            Client.Dispose();
            factory.Dispose();
            signingKey.Dispose();
            ingredientClient?.ResetCallCount();
        }
    }

    private sealed class FakeIngredientClient(Func<int, IngredientLookupResult?>? lookup = null) : IIngredientClient
    {
        private int callCount;

        public int CallCount => Volatile.Read(ref callCount);

        public Task<IngredientLookupResult?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Interlocked.Increment(ref callCount);
            return Task.FromResult(lookup is not null
                ? lookup(id)
                : id switch
                {
                    1 => new IngredientLookupResult(1, "Milk", "Dairy", 150m),
                    2 => new IngredientLookupResult(2, "Apple", "Fruit", 95m),
                    _ => null
                });
        }

        public void ResetCallCount() => Interlocked.Exchange(ref callCount, 0);
    }
}
