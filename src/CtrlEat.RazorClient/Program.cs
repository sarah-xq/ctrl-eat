using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using CtrlEat.RazorClient.Services;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
var localTransport = builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing");

builder.Services.AddRazorPages(options =>
{
    options.Conventions.AuthorizeFolder("/StorageLocations");
    options.Conventions.AuthorizeFolder("/GroceryLists");
    options.Conventions.AuthorizeFolder("/Ingredients");
    options.Conventions.AuthorizeFolder("/Recipes");
    options.Conventions.AuthorizeFolder("/MealPlans");
    options.Conventions.AuthorizeFolder("/Users");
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

var authority = builder.Configuration["Authentication:Authority"]
    ?? throw new InvalidOperationException("Authentication:Authority is required.");
var clientId = builder.Configuration["Authentication:ClientId"]
    ?? throw new InvalidOperationException("Authentication:ClientId is required.");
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
.AddCookie(options => options.AccessDeniedPath = "/AccessDenied")
.AddOpenIdConnect(options =>
{
    options.Authority = authority;
    options.ClientId = clientId;
    options.ClientSecret = builder.Configuration["Authentication:ClientSecret"];
    options.ResponseType = "code";
    options.UsePkce = true;
    options.PushedAuthorizationBehavior = PushedAuthorizationBehavior.Require;
    options.SaveTokens = true;
    options.GetClaimsFromUserInfoEndpoint = false;
    options.RequireHttpsMetadata = builder.Configuration.GetValue("Authentication:RequireHttpsMetadata", true);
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
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/login", () => Results.Challenge(new AuthenticationProperties { RedirectUri = "/StorageLocations" }))
    .AllowAnonymous();
app.MapGet("/logout", async (HttpContext context) =>
{
    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    await context.SignOutAsync(OpenIdConnectDefaults.AuthenticationScheme, new AuthenticationProperties { RedirectUri = "/" });
});
app.MapRazorPages();
app.MapDefaultEndpoints();
app.Run();

public partial class Program { }