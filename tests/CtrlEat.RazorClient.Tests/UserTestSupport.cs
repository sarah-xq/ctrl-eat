using System.Security.Claims;
using CtrlEat.RazorClient.Pages.Users;
using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;

namespace CtrlEat.RazorClient.Tests;

internal static class UserTestSupport
{
    public static UserApiClient CreateClient(HttpMessageHandler handler) =>
        new(new TestFactory(new HttpClient(handler) { BaseAddress = new Uri("http://users.test/") }),
            new HttpContextAccessor { HttpContext = RecipeTestSupport.CreateContext() });

    public static IndexModel CreatePageModel(HttpMessageHandler handler)
    {
        var model = new IndexModel(CreateClient(handler));
        InitializePage(model);
        return model;
    }

    public static void InitializePage(IndexModel model)
    {
        var context = new DefaultHttpContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim("preferred_username", "test-user"),
            new Claim("email", "test@example.test")
        ], "test"));
        model.PageContext = new PageContext(new ActionContext(context, new RouteData(), new PageActionDescriptor()));
        model.TempData = new TempDataDictionary(context, new TestTempDataProvider());
    }

    public static HttpResponseMessage JsonResponse(
        string body,
        System.Net.HttpStatusCode statusCode = System.Net.HttpStatusCode.OK) =>
        new(statusCode) { Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json") };

    private sealed class TestFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            Assert.Equal("UserApi", name);
            return client;
        }
    }

    private sealed class TestTempDataProvider : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }
}

internal sealed record UserRecordedRequest(
    string Method,
    string Uri,
    string? Authorization,
    string? Accept,
    string? ContentType,
    string? Body);

internal sealed class UserRecordingHandler(params HttpResponseMessage[] responses) : HttpMessageHandler
{
    public List<UserRecordedRequest> Requests { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new UserRecordedRequest(
            request.Method.Method,
            request.RequestUri!.AbsoluteUri,
            request.Headers.Authorization?.ToString(),
            request.Headers.Accept.ToString(),
            request.Content?.Headers.ContentType?.ToString(),
            body));
        return responses[Math.Min(Requests.Count - 1, responses.Length - 1)];
    }
}

internal sealed class ThrowingUserHandler(Exception exception) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromException<HttpResponseMessage>(exception);
}
