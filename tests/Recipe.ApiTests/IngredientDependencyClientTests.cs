using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using Recipe.Api.Dependencies;

namespace Recipe.ApiTests;

public sealed class IngredientDependencyClientTests
{
    [Fact]
    public async Task TokenProviderCachesTokenUntilExpiryWindow()
    {
        var handler = new QueueHandler(_ => Json(HttpStatusCode.OK, "{\"access_token\":\"token-one\",\"expires_in\":120}"));
        using var http = new HttpClient(handler);
        var provider = new ClientCredentialsIngredientTokenProvider(http, Options.Create(Settings()), TimeProvider.System);

        Assert.Equal("token-one", await provider.GetAccessTokenAsync());
        Assert.Equal("token-one", await provider.GetAccessTokenAsync());
        Assert.Equal(1, handler.RequestCount);
        Assert.Contains("grant_type=client_credentials", handler.LastBody);
        Assert.Contains("scope=ingredients.read", handler.LastBody);
        Assert.Contains("client_id=recipe-service", handler.LastBody);
    }

    [Fact]
    public async Task TokenProviderRefreshesExpiredToken()
    {
        var count = 0;
        var handler = new QueueHandler(_ =>
        {
            count++;
            return Json(HttpStatusCode.OK, $"{{\"access_token\":\"token-{count}\",\"expires_in\":1}}");
        });
        using var http = new HttpClient(handler);
        var provider = new ClientCredentialsIngredientTokenProvider(http, Options.Create(Settings()), TimeProvider.System);

        Assert.Equal("token-1", await provider.GetAccessTokenAsync());
        Assert.Equal("token-2", await provider.GetAccessTokenAsync());
    }

    [Fact]
    public async Task IngredientClientSendsBearerTokenAndValidatesReturnedIdentifier()
    {
        var handler = new QueueHandler(_ => Json(HttpStatusCode.OK,
            "{\"id\":7,\"name\":\"Milk\",\"foodGroup\":\"Dairy\",\"calories\":61}"));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://ingredients.test/") };
        var client = new HttpIngredientClient(http, new StaticTokenProvider("service-token"), Options.Create(Settings()));

        var result = await client.GetByIdAsync(7);

        Assert.Equal(new IngredientLookup(7, "Milk", "Dairy", 61), result);
        Assert.Equal("Bearer service-token", handler.Authorization);
        Assert.Equal("/api/Ingredients/7", handler.LastPath);
    }

    [Fact]
    public async Task IngredientClientReturnsNullOnlyForConfirmedNotFound()
    {
        using var http = new HttpClient(new QueueHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)))
        { BaseAddress = new Uri("http://ingredients.test/") };
        var client = new HttpIngredientClient(http, new StaticTokenProvider("token"), Options.Create(Settings()));

        Assert.Null(await client.GetByIdAsync(4));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, IngredientDependencyFailure.AuthenticationRejected)]
    [InlineData(HttpStatusCode.Forbidden, IngredientDependencyFailure.AuthenticationRejected)]
    [InlineData(HttpStatusCode.ServiceUnavailable, IngredientDependencyFailure.Unavailable)]
    [InlineData(HttpStatusCode.BadRequest, IngredientDependencyFailure.InvalidResponse)]
    public async Task IngredientClientClassifiesUpstreamStatusCodes(HttpStatusCode status, IngredientDependencyFailure expected)
    {
        using var http = new HttpClient(new QueueHandler(_ => new HttpResponseMessage(status)))
        { BaseAddress = new Uri("http://ingredients.test/") };
        var client = new HttpIngredientClient(http, new StaticTokenProvider("token"), Options.Create(Settings()));
        var exception = await Assert.ThrowsAsync<IngredientDependencyException>(() => client.GetByIdAsync(7));
        Assert.Equal(expected, exception.Failure);
    }

    [Theory]
    [InlineData("not-json")]
    [InlineData("{\"id\":8,\"name\":\"Milk\",\"foodGroup\":\"Dairy\",\"calories\":61}")]
    [InlineData("{\"id\":7,\"name\":\" \",\"foodGroup\":\"Dairy\",\"calories\":61}")]
    public async Task IngredientClientRejectsMalformedOrMismatchedData(string payload)
    {
        using var http = new HttpClient(new QueueHandler(_ => Json(HttpStatusCode.OK, payload)))
        { BaseAddress = new Uri("http://ingredients.test/") };
        var client = new HttpIngredientClient(http, new StaticTokenProvider("token"), Options.Create(Settings()));

        var exception = await Assert.ThrowsAsync<IngredientDependencyException>(() => client.GetByIdAsync(7));
        Assert.Equal(IngredientDependencyFailure.InvalidResponse, exception.Failure);
    }

    [Fact]
    public async Task IngredientClientMapsTransportFailureToUnavailable()
    {
        using var http = new HttpClient(new QueueHandler(_ => throw new HttpRequestException("offline")))
        { BaseAddress = new Uri("http://ingredients.test/") };
        var client = new HttpIngredientClient(http, new StaticTokenProvider("token"), Options.Create(Settings()));

        var exception = await Assert.ThrowsAsync<IngredientDependencyException>(() => client.GetByIdAsync(7));
        Assert.Equal(IngredientDependencyFailure.Unavailable, exception.Failure);
    }

    [Fact]
    public async Task IngredientClientMapsHttpTimeoutToUnavailable()
    {
        using var http = new HttpClient(new BlockingHandler())
        {
            BaseAddress = new Uri("http://ingredients.test/"),
            Timeout = TimeSpan.FromMilliseconds(50)
        };
        var client = new HttpIngredientClient(http, new StaticTokenProvider("token"), Options.Create(Settings()));

        var exception = await Assert.ThrowsAsync<IngredientDependencyException>(() => client.GetByIdAsync(7));

        Assert.Equal(IngredientDependencyFailure.Unavailable, exception.Failure);
    }

    private static RecipeDependencyOptions Settings() => new()
    {
        BaseUrl = "http://ingredients.test/",
        IngredientPath = "api/Ingredients/",
        TokenEndpoint = "http://identity.test/token",
        ClientId = "recipe-service",
        ClientSecret = "test-secret",
        Scope = "ingredients.read"
    };

    private static HttpResponseMessage Json(HttpStatusCode status, string content) => new(status)
    { Content = new StringContent(content, Encoding.UTF8, "application/json") };

    private sealed class StaticTokenProvider(string token) : IIngredientAccessTokenProvider
    {
        public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default) => Task.FromResult(token);
    }

    private sealed class QueueHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int RequestCount { get; private set; }
        public string LastBody { get; private set; } = string.Empty;
        public string? Authorization { get; private set; }
        public string? LastPath { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            Authorization = request.Headers.Authorization?.ToString();
            LastPath = request.RequestUri?.AbsolutePath;
            if (request.Content is not null) LastBody = await request.Content.ReadAsStringAsync(cancellationToken);
            return respond(request);
        }
    }

    private sealed class BlockingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}
