using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using StorageLocation.Api.Clients;

namespace StorageLocation.ApiTests;

public sealed class IngredientTokenProviderTests
{
    [Fact]
    public async Task TokenProviderCachesTokenUntilThirtySecondsBeforeExpiration()
    {
        var handler = new QueueHandler(_ => Json(HttpStatusCode.OK, "{\"access_token\":\"token-one\",\"expires_in\":120}"));
        using var http = new HttpClient(handler);
        var provider = new ClientCredentialsIngredientTokenProvider(http, Options.Create(Settings()), new TestTimeProvider());

        Assert.Equal("token-one", await provider.GetAccessTokenAsync());
        Assert.Equal("token-one", await provider.GetAccessTokenAsync());
        Assert.Equal(1, handler.RequestCount);
        Assert.Contains("grant_type=client_credentials", handler.LastBody);
        Assert.Contains("client_id=storage-service", handler.LastBody);
        Assert.Contains("scope=ingredients.read", handler.LastBody);
    }

    [Fact]
    public async Task TokenProviderRefreshesInsideExpirationWindow()
    {
        var count = 0;
        var handler = new QueueHandler(_ =>
        {
            count++;
            return Json(HttpStatusCode.OK, $"{{\"access_token\":\"token-{count}\",\"expires_in\":120}}");
        });
        using var http = new HttpClient(handler);
        var clock = new TestTimeProvider();
        var provider = new ClientCredentialsIngredientTokenProvider(http, Options.Create(Settings()), clock);

        Assert.Equal("token-1", await provider.GetAccessTokenAsync());
        clock.Advance(TimeSpan.FromSeconds(91));
        Assert.Equal("token-2", await provider.GetAccessTokenAsync());
        Assert.Equal(2, handler.RequestCount);
    }

    [Fact]
    public async Task ConcurrentTokenRequestsShareOneTokenAcquisition()
    {
        var handler = new QueueHandler(async _ =>
        {
            await Task.Delay(25);
            return Json(HttpStatusCode.OK, "{\"access_token\":\"shared-token\",\"expires_in\":120}");
        });
        using var http = new HttpClient(handler);
        var provider = new ClientCredentialsIngredientTokenProvider(http, Options.Create(Settings()), new TestTimeProvider());

        var tokens = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => provider.GetAccessTokenAsync()));

        Assert.All(tokens, token => Assert.Equal("shared-token", token));
        Assert.Equal(1, handler.RequestCount);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task TokenEndpointAuthenticationFailureIsPreserved(HttpStatusCode statusCode)
    {
        using var http = new HttpClient(new QueueHandler(_ => new HttpResponseMessage(statusCode)));
        var provider = new ClientCredentialsIngredientTokenProvider(http, Options.Create(Settings()), new TestTimeProvider());

        var exception = await Assert.ThrowsAsync<IngredientUpstreamAuthorizationException>(
            () => provider.GetAccessTokenAsync());

        Assert.Equal((int)statusCode, exception.StatusCode);
    }

    [Fact]
    public async Task MalformedTokenResponseIsInvalidDependencyResponse()
    {
        using var http = new HttpClient(new QueueHandler(_ => Json(HttpStatusCode.OK, "not-json")));
        var provider = new ClientCredentialsIngredientTokenProvider(http, Options.Create(Settings()), new TestTimeProvider());

        await Assert.ThrowsAsync<IngredientInvalidResponseException>(() => provider.GetAccessTokenAsync());
    }

    private static IngredientApiOptions Settings() => new()
    {
        TokenEndpoint = "http://identity.test/token",
        ClientId = "storage-service",
        ClientSecret = "test-secret",
        Scope = "ingredients.read"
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
        private int requestCount;

        public int RequestCount => Volatile.Read(ref requestCount);
        public string LastBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref requestCount);
            LastBody = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            return await respond(request);
        }

        public QueueHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
            : this(request => Task.FromResult(respond(request)))
        {
        }
    }
}
