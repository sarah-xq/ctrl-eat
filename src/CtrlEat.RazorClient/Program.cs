using System.Net;
using IPNetwork = System.Net.IPNetwork;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.HttpOverrides;
using CtrlEat.RazorClient.Services;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
var localTransport = builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing");
var azureHttpsIngress = builder.Configuration.GetValue("AzureIngress:Enabled", false);
var publicOrigin = azureHttpsIngress
    ? GetRequiredCanonicalHttpsOrigin(builder.Configuration["AzureIngress:PublicOrigin"])
    : null;
foreach (var setting in new[]
{
    "IngredientApi:BaseUrl", "RecipeApi:BaseUrl", "StorageLocationApi:BaseUrl",
    "GroceryListApi:BaseUrl", "DailyMealPlanApi:BaseUrl", "UserApi:BaseUrl"
})
{
    var value = builder.Configuration[setting];
    if (!Uri.TryCreate(value, UriKind.Absolute, out var apiUri)
        || (apiUri.Scheme is not ("http" or "https")
            && !(localTransport && apiUri.Scheme == "https+http"))
        || (!localTransport && apiUri.Scheme != Uri.UriSchemeHttps))
    {
        throw new InvalidOperationException(
            $"{setting} must be an absolute HTTPS URL outside Development and Testing.");
    }
}

if (!localTransport && !azureHttpsIngress)
{
    var trustedNetworks = (builder.Configuration["ForwardedHeaders:KnownIPNetworks"] ?? string.Empty)
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
        .Select(cidr =>
        {
            try
            {
                return IPNetwork.Parse(cidr);
            }
            catch (FormatException exception)
            {
                throw new InvalidOperationException(
                    "ForwardedHeaders:KnownIPNetworks contains an invalid CIDR.", exception);
            }
        })
        .ToArray();
    if (trustedNetworks.Length == 0
        || trustedNetworks.Any(network => network.PrefixLength == 0))
    {
        throw new InvalidOperationException(
            "ForwardedHeaders:KnownIPNetworks must contain verified, non-default trusted ACA ingress proxy CIDR(s) outside Development and Testing.");
    }

    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        foreach (var network in trustedNetworks)
        {
            options.KnownIPNetworks.Add(network);
        }
    });
}

builder.Services.AddRazorPages(options =>
{
    options.Conventions.AuthorizeFolder("/");
    options.Conventions.AllowAnonymousToPage("/AccessDenied");
    options.Conventions.AllowAnonymousToPage("/Error");
});
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient("IngredientApi", client =>
{
    var baseUrl = builder.Configuration["IngredientApi:BaseUrl"]
        ?? throw new InvalidOperationException("IngredientApi:BaseUrl is required.");
    if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var apiUri)
        || (apiUri.Scheme is not ("http" or "https")
            && !(localTransport && apiUri.Scheme == "https+http"))
        || (!localTransport && apiUri.Scheme != Uri.UriSchemeHttps))
    {
        throw new InvalidOperationException("IngredientApi:BaseUrl must be an HTTPS URL outside Development and Testing.");
    }
    client.BaseAddress = apiUri;
    client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
});
builder.Services.AddScoped<IngredientApiClient>();
builder.Services.AddHttpClient("RecipeApi", client =>
{
    var baseUrl = builder.Configuration["RecipeApi:BaseUrl"]
        ?? throw new InvalidOperationException("RecipeApi:BaseUrl is required.");
    if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var apiUri)
        || (apiUri.Scheme is not ("http" or "https")
            && !(localTransport && apiUri.Scheme == "https+http"))
        || (!localTransport && apiUri.Scheme != Uri.UriSchemeHttps))
    {
        throw new InvalidOperationException("RecipeApi:BaseUrl must be an HTTPS URL outside Development and Testing.");
    }
    client.BaseAddress = apiUri;
    client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
});
builder.Services.AddScoped<RecipeApiClient>();
builder.Services.AddHttpClient("StorageLocationApi", client =>
{
    var baseUrl = builder.Configuration["StorageLocationApi:BaseUrl"]
        ?? throw new InvalidOperationException("StorageLocationApi:BaseUrl is required.");
    if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var apiUri)
        || (apiUri.Scheme is not ("http" or "https")
            && !(localTransport && apiUri.Scheme == "https+http"))
        || (!localTransport && apiUri.Scheme != Uri.UriSchemeHttps))
    {
        throw new InvalidOperationException("StorageLocationApi:BaseUrl must be an HTTPS URL outside Development and Testing.");
    }
    client.BaseAddress = apiUri;
    client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
});
builder.Services.AddScoped<StorageLocationApiClient>();
builder.Services.AddHttpClient("GroceryListApi", client =>
{
    var baseUrl = builder.Configuration["GroceryListApi:BaseUrl"]
        ?? throw new InvalidOperationException("GroceryListApi:BaseUrl is required.");
    if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var apiUri)
        || (apiUri.Scheme is not ("http" or "https")
            && !(localTransport && apiUri.Scheme == "https+http"))
        || (!localTransport && apiUri.Scheme != Uri.UriSchemeHttps))
    {
        throw new InvalidOperationException("GroceryListApi:BaseUrl must be an HTTPS URL outside Development and Testing.");
    }
    client.BaseAddress = apiUri;
    client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
});
builder.Services.AddScoped<GroceryListApiClient>();
builder.Services.AddHttpClient("DailyMealPlanApi", client =>
{
    var baseUrl = builder.Configuration["DailyMealPlanApi:BaseUrl"]
        ?? throw new InvalidOperationException("DailyMealPlanApi:BaseUrl is required.");
    if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var apiUri)
        || (apiUri.Scheme is not ("http" or "https")
            && !(localTransport && apiUri.Scheme == "https+http"))
        || (!localTransport && apiUri.Scheme != Uri.UriSchemeHttps))
    {
        throw new InvalidOperationException("DailyMealPlanApi:BaseUrl must be an HTTPS URL outside Development and Testing.");
    }
    client.BaseAddress = apiUri;
    client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
});
builder.Services.AddScoped<DailyMealPlanApiClient>();
builder.Services.AddHttpClient("UserApi", client =>
{
    var baseUrl = builder.Configuration["UserApi:BaseUrl"]
        ?? throw new InvalidOperationException("UserApi:BaseUrl is required.");
    if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var apiUri)
        || (apiUri.Scheme is not ("http" or "https")
            && !(localTransport && apiUri.Scheme == "https+http"))
        || (!localTransport && apiUri.Scheme != Uri.UriSchemeHttps))
    {
        throw new InvalidOperationException("UserApi:BaseUrl must be an HTTPS URL outside Development and Testing.");
    }
    client.BaseAddress = apiUri;
});
builder.Services.AddScoped<UserApiClient>();

var authority = builder.Configuration["Authentication:Authority"];
if (string.IsNullOrWhiteSpace(authority))
{
    throw new InvalidOperationException("Authentication:Authority is required.");
}
var clientId = builder.Configuration["Authentication:ClientId"];
if (string.IsNullOrWhiteSpace(clientId))
{
    throw new InvalidOperationException("Authentication:ClientId is required.");
}
var clientSecret = builder.Configuration["Authentication:ClientSecret"];
if (!localTransport && string.IsNullOrWhiteSpace(clientSecret))
{
    throw new InvalidOperationException("Authentication:ClientSecret is required outside Development and Testing.");
}
if (!localTransport && !builder.Configuration.GetValue("Authentication:RequireHttpsMetadata", true))
{
    throw new InvalidOperationException(
        "Authentication:RequireHttpsMetadata must be true outside Development and Testing.");
}
if (!builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing")
    && (!Uri.TryCreate(authority, UriKind.Absolute, out var authorityUri) || authorityUri.Scheme != Uri.UriSchemeHttps))
{
    throw new InvalidOperationException("Authentication:Authority must be an HTTPS URL outside Development and Testing.");
}

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultSignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
})
.AddCookie(options =>
{
    options.AccessDeniedPath = "/AccessDenied";
    if (azureHttpsIngress)
    {
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    }
})
.AddOpenIdConnect(options =>
{
    options.Authority = authority;
    options.ClientId = clientId;
    options.ClientSecret = clientSecret;
    options.ResponseType = "code";
    options.UsePkce = true;
    options.PushedAuthorizationBehavior = PushedAuthorizationBehavior.Require;
    options.SaveTokens = true;
    options.GetClaimsFromUserInfoEndpoint = false;
    options.RequireHttpsMetadata = azureHttpsIngress
        || builder.Configuration.GetValue("Authentication:RequireHttpsMetadata", true);
    if (azureHttpsIngress)
    {
        options.CorrelationCookie.SecurePolicy = CookieSecurePolicy.Always;
        options.NonceCookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Events.OnRedirectToIdentityProvider = context =>
        {
            context.ProtocolMessage.RedirectUri = new Uri(publicOrigin!, context.Options.CallbackPath).AbsoluteUri;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToIdentityProviderForSignOut = context =>
        {
            context.ProtocolMessage.PostLogoutRedirectUri = new Uri(publicOrigin!, context.Options.SignedOutCallbackPath).AbsoluteUri;
            return Task.CompletedTask;
        };
    }
    options.Scope.Clear();
    foreach (var scope in (builder.Configuration["Authentication:Scopes"]
        ?? "openid profile storage-locations.read storage-locations.write grocery-lists.read grocery-lists.write ingredients.read ingredients.write recipes.read recipes.write users.read users.write daily-meal-plans.read daily-meal-plans.write").Split(' ', StringSplitOptions.RemoveEmptyEntries))
    {
        options.Scope.Add(scope);
    }
    options.TokenValidationParameters.NameClaimType = "preferred_username";
});
builder.Services.AddAuthorization();

var app = builder.Build();
if (azureHttpsIngress)
{
    app.Use(async (context, next) =>
    {
        if (context.Request.Path == "/health" || context.Request.Path == "/alive")
        {
            await next();
            return;
        }

        var requestHost = context.Request.Host;
        if (!requestHost.Host.Equals(publicOrigin!.Host, StringComparison.OrdinalIgnoreCase)
            || (requestHost.Port is not null && requestHost.Port != publicOrigin.Port))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        await next();
    });
}
else if (!localTransport)
{
    app.UseForwardedHeaders();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}
if (!azureHttpsIngress)
{
    app.UseHttpsRedirection();
}
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/login", () =>
{
    var properties = new AuthenticationProperties { RedirectUri = "/StorageLocations" };
    properties.Parameters["prompt"] = "login";
    return Results.Challenge(properties);
})
    .AllowAnonymous();
app.MapGet("/logout", async (HttpContext context) =>
{
    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    await context.SignOutAsync(OpenIdConnectDefaults.AuthenticationScheme, new AuthenticationProperties { RedirectUri = "/login" });
}).AllowAnonymous();
app.MapRazorPages();
app.MapDefaultEndpoints();
app.Run();

static Uri GetRequiredCanonicalHttpsOrigin(string? value)
{
    if (!Uri.TryCreate(value, UriKind.Absolute, out var origin)
        || origin.Scheme != Uri.UriSchemeHttps
        || !origin.IsDefaultPort
        || !string.IsNullOrEmpty(origin.UserInfo)
        || origin.AbsolutePath != "/"
        || !string.IsNullOrEmpty(origin.Query)
        || !string.IsNullOrEmpty(origin.Fragment)
        || origin.IsLoopback
        || origin.Host.Contains('*')
        || Uri.CheckHostName(origin.Host) == UriHostNameType.Unknown)
    {
        throw new InvalidOperationException(
            "AzureIngress:PublicOrigin must be a public HTTPS origin without a path, query, fragment, credentials, or non-default port.");
    }

    return new Uri(origin.GetLeftPart(UriPartial.Authority), UriKind.Absolute);
}

public partial class Program { }