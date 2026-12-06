using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace CtrlEat.RazorClient.Tests;

public sealed class AuthenticationTests : IDisposable
{
    private const string Authority = "https://identity.test/realms/ctrl-eat";
    private const string AuthorizationEndpointPath = "/realms/ctrl-eat/protocol/openid-connect/auth";
    private const string CallbackUri = "https://localhost:60627/signin-oidc";
    private const string EndSessionEndpointPath = "/realms/ctrl-eat/protocol/openid-connect/logout";
    private const string SignOutCallbackUri = "https://localhost:60627/signout-callback-oidc";
    private readonly WebApplicationFactory<Program> factory = new WebApplicationFactory<Program>()
        .WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("Authentication:Authority", Authority);
            builder.UseSetting("Authentication:ClientId", "ctrleat-razor-client");
            builder.UseSetting("Authentication:ClientSecret", "test-secret");
            builder.UseSetting("IngredientApi:BaseUrl", "https://ingredient.test/");
            builder.UseSetting("RecipeApi:BaseUrl", "https://recipe.test/");
            builder.UseSetting("StorageLocationApi:BaseUrl", "https://storage-location.test/");
            builder.UseSetting("GroceryListApi:BaseUrl", "https://grocery-list.test/");
            builder.UseSetting("DailyMealPlanApi:BaseUrl", "https://meal-plans.test/");
            builder.UseSetting("UserApi:BaseUrl", "https://user.test/");
            builder.ConfigureTestServices(services =>
                services.PostConfigure<OpenIdConnectOptions>(
                    OpenIdConnectDefaults.AuthenticationScheme,
                    options =>
                    {
                        options.PushedAuthorizationBehavior = PushedAuthorizationBehavior.Disable;
                        var configuration = new OpenIdConnectConfiguration
                        {
                            Issuer = Authority,
                            AuthorizationEndpoint = $"{Authority}/protocol/openid-connect/auth",
                            EndSessionEndpoint = $"{Authority}/protocol/openid-connect/logout"
                        };
                        options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(configuration);
                    }));
        });

    [Fact]
    public async Task AnonymousHomeAndDirectPageNavigationStartKeycloakAuthentication()
    {
        using var client = CreateClient();

        foreach (var path in new[] { "/", "/MealPlans/Edit" })
        {
            using var response = await client.GetAsync(path);

            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            var location = Assert.IsType<Uri>(response.Headers.Location);
            Assert.Equal("identity.test", location.Host);
            Assert.Equal(AuthorizationEndpointPath, location.AbsolutePath);
            Assert.Equal(CallbackUri, Query(location)["redirect_uri"].ToString());
        }
    }

    [Fact]
    public async Task AuthenticatedCookieCanOpenHomeAndDirectPageNormally()
    {
        using var client = CreateClient();
        AddAuthenticationCookie(client);

        foreach (var path in new[] { "/", "/MealPlans/Edit" })
        {
            using var response = await client.GetAsync(path);

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
    }

    [Fact]
    public async Task HealthAndStaticAssetsRemainAnonymous()
    {
        using var client = CreateClient();

        using var health = await client.GetAsync("/health");
        using var stylesheet = await client.GetAsync("/css/site.css");
        using var accessDenied = await client.GetAsync("/AccessDenied");

        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal(HttpStatusCode.OK, stylesheet.StatusCode);
        Assert.Equal(HttpStatusCode.OK, accessDenied.StatusCode);
    }

    [Fact]
    public void OpenIdConnectCallbackPathsRemainRegistered()
    {
        var options = factory.Services
            .GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>()
            .Get(OpenIdConnectDefaults.AuthenticationScheme);

        Assert.Equal("/signin-oidc", options.CallbackPath);
        Assert.Equal("/signout-callback-oidc", options.SignedOutCallbackPath);
    }

    [Fact]
    public async Task LogoutClearsCookieEndsKeycloakSessionAndStartsFreshLogin()
    {
        using var client = CreateClient();
        AddAuthenticationCookie(client);

        using var logout = await client.GetAsync("/logout");

        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        Assert.Contains(logout.Headers.GetValues("Set-Cookie"), value =>
            value.Contains("expires=", StringComparison.OrdinalIgnoreCase));
        var logoutLocation = Assert.IsType<Uri>(logout.Headers.Location);
        Assert.Equal(EndSessionEndpointPath, logoutLocation.AbsolutePath);
        Assert.Equal(SignOutCallbackUri, Query(logoutLocation)["post_logout_redirect_uri"].ToString());

        using var login = await client.GetAsync("/login");

        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var loginLocation = Assert.IsType<Uri>(login.Headers.Location);
        Assert.Equal(AuthorizationEndpointPath, loginLocation.AbsolutePath);
        var loginQuery = Query(loginLocation);
        Assert.Equal("login", loginQuery["prompt"].ToString());
        Assert.Equal(CallbackUri, loginQuery["redirect_uri"].ToString());
        var oidcOptions = factory.Services
            .GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>()
            .Get(OpenIdConnectDefaults.AuthenticationScheme);
        var authenticationProperties = oidcOptions.StateDataFormat!.Unprotect(loginQuery["state"].ToString());
        Assert.Equal("/StorageLocations", authenticationProperties?.RedirectUri);
    }

    public void Dispose() => factory.Dispose();

    private HttpClient CreateClient() => factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost:60627"),
        AllowAutoRedirect = false,
        HandleCookies = false
    });

    private void AddAuthenticationCookie(HttpClient client)
    {
        var options = factory.Services
            .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(CookieAuthenticationDefaults.AuthenticationScheme);
        var now = DateTimeOffset.UtcNow;
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "test-user")],
            CookieAuthenticationDefaults.AuthenticationScheme));
        var ticket = new AuthenticationTicket(
            principal,
            new AuthenticationProperties { IssuedUtc = now, ExpiresUtc = now.AddMinutes(5) },
            CookieAuthenticationDefaults.AuthenticationScheme);
        var cookieName = options.Cookie.Name ?? ".AspNetCore.Cookies";
        client.DefaultRequestHeaders.Add("Cookie", $"{cookieName}={options.TicketDataFormat!.Protect(ticket)}");
    }

    private static Dictionary<string, StringValues> Query(Uri uri) => QueryHelpers.ParseQuery(uri.Query);
}