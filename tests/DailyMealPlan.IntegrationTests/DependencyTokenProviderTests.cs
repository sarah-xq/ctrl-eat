using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using DailyMealPlan.Api.Clients;

namespace DailyMealPlan.IntegrationTests;

public sealed class DependencyTokenProviderTests
{
    [Fact]
    public async Task TokenProviderCachesSeparateTokensByDependencyScope()
    {
        var handler = new QueueHandler(request =>
        {
            var body = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return body.Contains("scope=ingredients.read", StringComparison.Ordinal)
                ? Json(HttpStatusCode.OK, "{\"access_token\":\"ingredient-token\",\"expires_in\":120}")
                : Json(HttpStatusCode.OK, "{\"access_token\":\"recipe-token\",\"expires_in\":120}");
        });
        using var http = new HttpClient(handler);
        var provider = new ClientCredentialsDailyMealPlanTokenProvider(http, Options.Create(Settings()), new TestTimeProvider());

        Assert.Equal("ingredient-token", await provider.GetAccessTokenAsync("ingredients.read"));
        Assert.Equal("ingredient-token", await provider.GetAccessTokenAsync("ingredients.read"));
        Assert.Equal("recipe-token", await provider.GetAccessTokenAsync("recipes.read"));
        Assert.Equal("recipe-token", await provider.GetAccessTokenAsync("recipes.read"));

        var requestBodies = handler.RequestBodies.ToArray();
        Assert.Equal(2, requestBodies.Length);
        Assert.Contains("scope=ingredients.read", requestBodies[0]);
        Assert.Contains("scope=recipes.read", requestBodies[1]);
        Assert.All(requestBodies, body =>
        {
            Assert.Contains("grant_type=client_credentials", body);
            Assert.Contains("client_id=mealplans-service", body);
        });
    }

    [Fact]
    public async Task TokenProviderRefreshesBeforeExpiration()
    {
        var count = 0;
        var handler = new QueueHandler(_ =>
        {
            count++;
            return Json(HttpStatusCode.OK, $"{{\"access_token\":\"ingredient-token-{count}\",\"expires_in\":120}}");
        });
        using var http = new HttpClient(handler);
        var clock = new TestTimeProvider();
        var provider = new ClientCredentialsDailyMealPlanTokenProvider(http, Options.Create(Settings()), clock);

        Assert.Equal("ingredient-token-1", await provider.GetAccessTokenAsync("ingredients.read"));
        clock.Advance(TimeSpan.FromSeconds(91));
        Assert.Equal("ingredient-token-2", await provider.GetAccessTokenAsync("ingredients.read"));
        Assert.Equal(2, handler.RequestBodies.Count);
    }

    [Fact]
    public async Task ConcurrentTokenRequestsForOneScopeShareOneAcquisition()
    {
        var handler = new QueueHandler(async _ =>
        {
            await Task.Delay(25);
            return Json(HttpStatusCode.OK, "{\"access_token\":\"shared-token\",\"expires_in\":120}");
        });
        using var http = new HttpClient(handler);
        var provider = new ClientCredentialsDailyMealPlanTokenProvider(http, Options.Create(Settings()), new TestTimeProvider());

        var tokens = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => provider.GetAccessTokenAsync("recipes.read")));

        Assert.All(tokens, token => Assert.Equal("shared-token", token));
        Assert.Single(handler.RequestBodies);
    }

    [Fact]
    public async Task TokenProviderRejectsScopesOutsideDailyMealPlanPermissions()
    {
        using var http = new HttpClient(new QueueHandler(_ => Json(HttpStatusCode.OK, "{}")));
        var provider = new ClientCredentialsDailyMealPlanTokenProvider(http, Options.Create(Settings()), new TestTimeProvider());

        await Assert.ThrowsAsync<ArgumentException>(() => provider.GetAccessTokenAsync("recipes.write"));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, LookupDependencyFailure.AuthenticationRejected)]
    [InlineData(HttpStatusCode.Forbidden, LookupDependencyFailure.AuthorizationRejected)]
    public async Task TokenProviderClassifiesIdentityEndpointRejections(
        HttpStatusCode statusCode,
        LookupDependencyFailure expected)
    {
        using var http = new HttpClient(new QueueHandler(_ => new HttpResponseMessage(statusCode)));
        var provider = new ClientCredentialsDailyMealPlanTokenProvider(http, Options.Create(Settings()), new TestTimeProvider());

        var exception = await Assert.ThrowsAsync<LookupDependencyFailureException>(
            () => provider.GetAccessTokenAsync("ingredients.read"));

        Assert.Equal(expected, exception.Failure);
    }

    [Fact]
    public async Task MalformedTokenResponseIsInvalidDependencyResponse()
    {
        using var http = new HttpClient(new QueueHandler(_ => Json(HttpStatusCode.OK, "not-json")));
        var provider = new ClientCredentialsDailyMealPlanTokenProvider(http, Options.Create(Settings()), new TestTimeProvider());

        var exception = await Assert.ThrowsAsync<LookupDependencyFailureException>(
            () => provider.GetAccessTokenAsync("ingredients.read"));

        Assert.Equal(LookupDependencyFailure.InvalidResponse, exception.Failure);
    }

    private static DailyMealPlanDependencyOptions Settings() => new()
    {
        TokenEndpoint = "http://identity.test/token",
        ClientId = "mealplans-service",
        ClientSecret = "test-secret"
    };

    private static HttpResponseMessage Json(HttpStatusCode statusCode, string content) => new(statusCode)
    {
        Content = new StringContent(content, Encoding.UTF8, "application/json")
    };

    private sealed class TestTimeProvider : TimeProvider
    {
        private DateTimeOffset now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => now;

        public void Advance(TimeSpan duration) => now = now.Add(duration);
    }

    private sealed class QueueHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public ConcurrentQueue<string> RequestBodies { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            RequestBodies.Enqueue(body);
            return await respond(request);
        }

        public QueueHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
            : this(request => Task.FromResult(respond(request)))
        {
        }
    }
}
