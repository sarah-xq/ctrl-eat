using System.Net;
using CtrlEat.RazorClient.Models;
using CtrlEat.RazorClient.Pages.Ingredients;
using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CtrlEat.RazorClient.Tests;

public sealed class IngredientPageTests
{
    [Theory]
    [InlineData("name", "green apple", "name=green%20apple&foodGroup=")]
    [InlineData("foodGroup", "Leafy greens", "name=&foodGroup=Leafy%20greens")]
    public async Task SearchUsesOnlyTheSelectedCriterion(string searchType, string term, string expectedQuery)
    {
        var handler = new RecordingHandler("[]");
        var model = new IndexModel(CreateApiClient(handler)) { SearchType = searchType, SearchTerm = term };

        await model.OnGetAsync(CancellationToken.None);

        Assert.Equal($"http://ingredients.test/api/Ingredients?{expectedQuery}", handler.RequestUri);
        Assert.Empty(model.ErrorMessage ?? string.Empty);
    }

    [Fact]
    public void SearchFieldsSupportGetBinding()
    {
        foreach (var propertyName in new[] { nameof(IndexModel.SearchType), nameof(IndexModel.SearchTerm) })
        {
            var attribute = typeof(IndexModel).GetProperty(propertyName)!
                .GetCustomAttributes(typeof(BindPropertyAttribute), true)
                .Cast<BindPropertyAttribute>()
                .Single();
            Assert.True(attribute.SupportsGet);
        }
    }

    [Fact]
    public async Task InvalidFormIsRejectedWithoutCallingApi()
    {
        var handler = new RecordingHandler("{}");
        var model = new CreateModel(CreateApiClient(handler))
        {
            Input = new IngredientRequest
            {
                Name = " ",
                FoodGroup = string.Empty,
                Calories = -1,
                ExpiryDate = DateTime.UtcNow.AddDays(-1)
            }
        };

        var result = await model.OnPostAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Empty(handler.RequestUri);
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.Name");
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.FoodGroup");
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.Calories");
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.ExpiryDate");
    }

    [Fact]
    public async Task CreateApiFailurePreservesSubmittedValuesAndShowsAuthorizationError()
    {
        var handler = new RecordingHandler("{\"error\":\"Forbidden\"}", HttpStatusCode.Forbidden);
        var model = new CreateModel(CreateApiClient(handler))
        {
            Input = new IngredientRequest
            {
                Name = "  Apple  ",
                FoodGroup = " Fruit ",
                Calories = 52,
                ExpiryDate = DateTime.UtcNow.AddDays(5).Date
            }
        };

        var result = await model.OnPostAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Equal("Apple", model.Input.Name);
        Assert.Equal("Fruit", model.Input.FoodGroup);
        Assert.Equal(52, model.Input.Calories);
        Assert.Contains("not allowed", model.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SuccessfulCreateRedirectsToDetails()
    {
        var handler = new RecordingHandler("{\"id\":7,\"name\":\"Apple\",\"foodGroup\":\"Fruit\",\"calories\":52,\"createdAt\":\"2026-01-02T00:00:00Z\"}");
        var model = new CreateModel(CreateApiClient(handler))
        {
            Input = new IngredientRequest { Name = "Apple", FoodGroup = "Fruit", Calories = 52 }
        };

        var result = Assert.IsType<RedirectToPageResult>(await model.OnPostAsync(CancellationToken.None));

        Assert.Equal("Details", result.PageName);
        Assert.Equal(7, result.RouteValues!["id"]);
    }

    private static IngredientApiClient CreateApiClient(RecordingHandler handler)
    {
        var context = new DefaultHttpContext();
        context.Features.Set<IAuthenticateResultFeature>(new AuthenticateResultFeature(
            AuthenticateResult.Success(new AuthenticationTicket(new System.Security.Claims.ClaimsPrincipal(), "Cookies"))));
        context.RequestServices = new TokenServiceProvider();
        return new IngredientApiClient(new TestFactory(new HttpClient(handler) { BaseAddress = new Uri("http://ingredients.test/") }),
            new HttpContextAccessor { HttpContext = context });
    }

    private sealed class TestFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            Assert.Equal("IngredientApi", name);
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

    private sealed class RecordingHandler(string json, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public string RequestUri { get; private set; } = string.Empty;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri!.AbsoluteUri;
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
            });
        }
    }
}