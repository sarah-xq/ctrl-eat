using System.Net;
using CtrlEat.RazorClient.Models;
using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;

namespace CtrlEat.RazorClient.Tests;

public sealed class IngredientApiClientTests
{
    [Fact]
    public async Task SearchEncodesQueryAndDeserializesIngredientDto()
    {
        const string json = "[{\"id\":7,\"name\":\"Green apple\",\"foodGroup\":\"Fruit\",\"expiryDate\":\"2027-01-02T00:00:00\",\"calories\":52.5,\"createdAt\":\"2026-01-02T00:00:00Z\"}]";
        var handler = new RecordingHandler(json);
        var client = Create(handler);

        var result = await client.SearchAsync(null, "Food group & misc", CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("GET", request.Method);
        Assert.Equal("http://ingredients.test/api/Ingredients?name=&foodGroup=Food%20group%20%26%20misc", request.Uri);
        Assert.Equal("Bearer test-token", request.Authorization);
        var ingredient = Assert.Single(result);
        Assert.Equal(7, ingredient.Id);
        Assert.Equal("Green apple", ingredient.Name);
        Assert.Equal("Fruit", ingredient.FoodGroup);
        Assert.Equal(52.5m, ingredient.Calories);
        Assert.Equal(new DateTime(2027, 1, 2), ingredient.ExpiryDate);
    }

    [Fact]
    public async Task GetUsesExpectedRouteAndMapsAllResponseFields()
    {
        var handler = new RecordingHandler(IngredientJson);
        var client = Create(handler);

        var result = await client.GetAsync(7, CancellationToken.None);

        Assert.Equal("http://ingredients.test/api/Ingredients/7", Assert.Single(handler.Requests).Uri);
        Assert.Equal(7, result.Id);
        Assert.Equal("Apple", result.Name);
        Assert.Equal("Fruit", result.FoodGroup);
        Assert.Equal(52.5m, result.Calories);
        Assert.Equal(DateTime.Parse("2027-01-02T00:00:00"), result.ExpiryDate);
        Assert.Equal(DateTime.Parse("2026-01-02T00:00:00Z").ToUniversalTime(), result.CreatedAt);
    }

    [Fact]
    public async Task CreateUpdateAndDeleteUseExpectedMethodsRoutesAndRequestDto()
    {
        var handler = new RecordingHandler(IngredientJson);
        var client = Create(handler);
        var request = new IngredientRequest
        {
            Name = "Apple",
            FoodGroup = "Fruit",
            ExpiryDate = new DateTime(2027, 1, 2),
            Calories = 52.5m
        };

        await client.CreateAsync(request, CancellationToken.None);
        await client.UpdateAsync(7, request, CancellationToken.None);
        await client.DeleteAsync(7, CancellationToken.None);

        Assert.Collection(handler.Requests,
            create =>
            {
                Assert.Equal("POST", create.Method);
                Assert.Equal("http://ingredients.test/api/Ingredients", create.Uri);
                Assert.Contains("\"name\":\"Apple\"", create.Body);
                Assert.Contains("\"foodGroup\":\"Fruit\"", create.Body);
                Assert.Contains("\"calories\":52.5", create.Body);
                Assert.Contains("\"expiryDate\":\"2027-01-02T00:00:00", create.Body);
            },
            update =>
            {
                Assert.Equal("PUT", update.Method);
                Assert.Equal("http://ingredients.test/api/Ingredients/7", update.Uri);
                Assert.Contains("\"foodGroup\":\"Fruit\"", update.Body);
            },
            delete =>
            {
                Assert.Equal("DELETE", delete.Method);
                Assert.Equal("http://ingredients.test/api/Ingredients/7", delete.Uri);
                Assert.Null(delete.Body);
            });
        Assert.All(handler.Requests, requestRecord => Assert.Equal("Bearer test-token", requestRecord.Authorization));
    }

    [Fact]
    public async Task ValidationErrorBodyIsShownToTheUser()
    {
        var client = Create(new RecordingHandler("{\"error\":\"Food group is required\"}", HttpStatusCode.BadRequest));

        var exception = await Assert.ThrowsAsync<IngredientApiException>(() => client.CreateAsync(new IngredientRequest(), CancellationToken.None));

        Assert.Equal(400, exception.StatusCode);
        Assert.Equal("Food group is required", exception.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "no longer authorized")]
    [InlineData(HttpStatusCode.Forbidden, "not allowed")]
    [InlineData(HttpStatusCode.NotFound, "not found")]
    [InlineData(HttpStatusCode.BadGateway, "unavailable")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "unavailable")]
    public async Task AuthorizationNotFoundAndUnavailableResponsesAreReadable(HttpStatusCode status, string messagePart)
    {
        var client = Create(new RecordingHandler("{}", status));

        var exception = await Assert.ThrowsAsync<IngredientApiException>(() => client.GetAsync(7, CancellationToken.None));

        Assert.Equal((int)status, exception.StatusCode);
        Assert.Contains(messagePart, exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MissingTokenDoesNotSendRequest()
    {
        var factory = new TestFactory(new HttpClient(new RecordingHandler("{}")) { BaseAddress = new Uri("http://ingredients.test/") });
        var context = CreateContext(includeToken: false);
        var client = new IngredientApiClient(factory, new HttpContextAccessor { HttpContext = context });

        var exception = await Assert.ThrowsAsync<IngredientApiException>(() => client.SearchAsync(null, null, CancellationToken.None));

        Assert.Equal(401, exception.StatusCode);
        Assert.Equal(0, factory.CallCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NetworkAndTimeoutFailuresMapToUnavailable(bool timeout)
    {
        Exception cause = timeout ? new TaskCanceledException("timed out") : new HttpRequestException("connection refused");
        var client = Create(new ThrowingHandler(cause));

        var exception = await Assert.ThrowsAsync<IngredientApiException>(() => client.GetAsync(7, CancellationToken.None));

        Assert.Equal(503, exception.StatusCode);
        Assert.Contains(timeout ? "timed out" : "unavailable", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    private const string IngredientJson = "{\"id\":7,\"name\":\"Apple\",\"foodGroup\":\"Fruit\",\"expiryDate\":\"2027-01-02T00:00:00\",\"calories\":52.5,\"createdAt\":\"2026-01-02T00:00:00Z\"}";

    private static IngredientApiClient Create(HttpMessageHandler handler) =>
        new(new TestFactory(new HttpClient(handler) { BaseAddress = new Uri("http://ingredients.test/") }),
            new HttpContextAccessor { HttpContext = CreateContext(includeToken: true) });

    private static DefaultHttpContext CreateContext(bool includeToken)
    {
        var context = new DefaultHttpContext();
        context.Features.Set<IAuthenticateResultFeature>(new AuthenticateResultFeature(
            AuthenticateResult.Success(new AuthenticationTicket(new System.Security.Claims.ClaimsPrincipal(), "Cookies"))));
        context.RequestServices = new TokenServiceProvider(includeToken);
        return context;
    }

    private sealed class TestFactory(HttpClient client) : IHttpClientFactory
    {
        public int CallCount { get; private set; }
        public HttpClient CreateClient(string name)
        {
            Assert.Equal("IngredientApi", name);
            CallCount++;
            return client;
        }
    }

    private sealed class TokenServiceProvider(bool includeToken) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(IAuthenticationService)
            ? new TokenAuthenticationService(includeToken)
            : null;
    }

    private sealed class TokenAuthenticationService(bool includeToken) : IAuthenticationService
    {
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme)
        {
            var properties = includeToken
                ? new AuthenticationProperties(new Dictionary<string, string?> { [".Token.access_token"] = "test-token" })
                : new AuthenticationProperties();
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(
                new System.Security.Claims.ClaimsPrincipal(), properties, "Cookies")));
        }
        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
        public Task SignInAsync(HttpContext context, string? scheme, System.Security.Claims.ClaimsPrincipal principal, AuthenticationProperties? properties) => Task.CompletedTask;
        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
    }

    private sealed class AuthenticateResultFeature(AuthenticateResult result) : IAuthenticateResultFeature
    {
        public AuthenticateResult? AuthenticateResult { get; set; } = result;
    }

    private sealed class RecordingHandler(string json, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<RequestRecord> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new RequestRecord(request.Method.Method, request.RequestUri!.AbsoluteUri, request.Headers.Authorization?.ToString(), body));
            return new HttpResponseMessage(status) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
        }
    }

    private sealed class ThrowingHandler(Exception exception) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromException<HttpResponseMessage>(exception);
    }

    private sealed record RequestRecord(string Method, string Uri, string? Authorization, string? Body);
}