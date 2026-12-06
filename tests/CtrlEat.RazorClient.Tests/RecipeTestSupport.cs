using System.Net;
using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;

namespace CtrlEat.RazorClient.Tests;

internal static class RecipeTestSupport
{
    public static RecipeApiClient CreateRecipeClient(HttpMessageHandler handler) =>
        new(new TestFactory("RecipeApi", new HttpClient(handler) { BaseAddress = new Uri("http://recipes.test/") }),
            new HttpContextAccessor { HttpContext = CreateContext() });

    public static IngredientApiClient CreateIngredientClient(HttpMessageHandler handler) =>
        new(new TestFactory("IngredientApi", new HttpClient(handler) { BaseAddress = new Uri("http://ingredients.test/") }),
            new HttpContextAccessor { HttpContext = CreateContext() });

    public static StorageLocationApiClient CreateStorageLocationClient(HttpMessageHandler handler) =>
        new(new TestFactory("StorageLocationApi", new HttpClient(handler) { BaseAddress = new Uri("http://storage.test/") }),
            new HttpContextAccessor { HttpContext = CreateContext() });

    public static GroceryListApiClient CreateGroceryListClient(HttpMessageHandler handler) =>
        new(new TestFactory("GroceryListApi", new HttpClient(handler) { BaseAddress = new Uri("http://grocery.test/") }),
            new HttpContextAccessor { HttpContext = CreateContext() });

    public static DefaultHttpContext CreateContext()
    {
        var context = new DefaultHttpContext();
        context.Features.Set<IAuthenticateResultFeature>(new AuthenticateResultFeature(
            AuthenticateResult.Success(new AuthenticationTicket(new System.Security.Claims.ClaimsPrincipal(), "Cookies"))));
        context.RequestServices = new TokenServiceProvider();
        return context;
    }

    private sealed class TestFactory(string expectedName, HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            Assert.Equal(expectedName, name);
            return client;
        }
    }

    private sealed class TokenServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(IAuthenticationService) ? new TokenAuthenticationService() : null;
    }

    private sealed class TokenAuthenticationService : IAuthenticationService
    {
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) =>
            Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(
                new System.Security.Claims.ClaimsPrincipal(),
                new AuthenticationProperties(new Dictionary<string, string?> { [".Token.access_token"] = "test-token" }),
                "Cookies")));
        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
        public Task SignInAsync(HttpContext context, string? scheme, System.Security.Claims.ClaimsPrincipal principal, AuthenticationProperties? properties) => Task.CompletedTask;
        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
    }

    private sealed class AuthenticateResultFeature(AuthenticateResult result) : IAuthenticateResultFeature
    {
        public AuthenticateResult? AuthenticateResult { get; set; } = result;
    }
}

internal sealed record RecordedResponse(string Json, HttpStatusCode Status = HttpStatusCode.OK);
internal sealed record RecordedRequest(string Method, string Uri, string? Authorization, string? Body);

internal sealed class RecordingHandler(params RecordedResponse[] responses) : HttpMessageHandler
{
    private readonly RecordedResponse[] responseSet = responses.Length == 0 ? [new RecordedResponse("{}")] : responses;
    public List<RecordedRequest> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new RecordedRequest(request.Method.Method, request.RequestUri!.AbsoluteUri,
            request.Headers.Authorization?.ToString(), body));
        var response = responseSet[Math.Min(Requests.Count - 1, responseSet.Length - 1)];
        return new HttpResponseMessage(response.Status)
        {
            Content = new StringContent(response.Json, System.Text.Encoding.UTF8, "application/json")
        };
    }
}