using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Recipe.Api;
using Recipe.Api.Dependencies;
using Recipe.Api.Services;
using Recipe.Data;
using Recipe.Data.Repositories;

public partial class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddServiceDefaults();
        var authority = builder.Configuration["Authentication:Authority"]
            ?? throw new InvalidOperationException("Authentication:Authority is required.");
        var audience = builder.Configuration["Authentication:Audience"]
            ?? throw new InvalidOperationException("Authentication:Audience is required.");
        var connectionString = builder.Configuration.GetConnectionString("Recipe")
            ?? throw new InvalidOperationException("ConnectionStrings:Recipe is required.");
        var databaseProvider = builder.Configuration["Database:Provider"] ?? "Sqlite";
        var dependency = builder.Configuration.GetSection("IngredientApi").Get<RecipeDependencyOptions>() ?? new();
        var localTransport = builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing");
        if (!Uri.TryCreate(dependency.BaseUrl, UriKind.Absolute, out var ingredientBaseUri)
            || (ingredientBaseUri.Scheme is not ("http" or "https")
                && !(localTransport && ingredientBaseUri.Scheme == "https+http"))
            || (!localTransport && ingredientBaseUri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException("IngredientApi:BaseUrl must be an absolute HTTP or HTTPS URL.");
        if (!Uri.TryCreate(dependency.TokenEndpoint, UriKind.Absolute, out var tokenEndpointUri)
            || tokenEndpointUri.Scheme is not ("http" or "https"))
            throw new InvalidOperationException("IngredientApi:TokenEndpoint must be an absolute HTTP or HTTPS URL.");

        builder.Services.Configure<RecipeDependencyOptions>(builder.Configuration.GetSection("IngredientApi"));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddDbContext<RecipeDbContext>(options =>
            RecipeDatabaseOptions.Configure(options, databaseProvider, connectionString));
        builder.Services.AddHealthChecks().AddDbContextCheck<RecipeDbContext>("database");
        builder.Services.AddScoped<IRecipeRepository, RecipeRepository>();
        builder.Services.AddScoped<RecipeService>();
        builder.Services.AddExceptionHandler<DependencyExceptionHandler>();
        builder.Services.AddProblemDetails();
        builder.Services.AddControllers();
        builder.Services.AddHttpClient<ClientCredentialsIngredientTokenProvider>(client =>
        {
            client.Timeout = dependency.Timeout;
        });
        builder.Services.AddSingleton<IIngredientAccessTokenProvider>(services =>
            services.GetRequiredService<ClientCredentialsIngredientTokenProvider>());
        builder.Services.AddHttpClient<IIngredientClient, HttpIngredientClient>(client =>
        {
            client.BaseAddress = ingredientBaseUri;
            client.Timeout = dependency.Timeout;
        });
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.Authority = authority;
            options.Audience = audience;
            options.MapInboundClaims = false;
            options.RequireHttpsMetadata = builder.Configuration.GetValue<bool?>("Authentication:RequireHttpsMetadata")
                ?? !(builder.Environment.IsDevelopment()
                    && Uri.TryCreate(authority, UriKind.Absolute, out var issuerUri)
                    && issuerUri.Host is "localhost" or "127.0.0.1" or "::1");
            options.TokenValidationParameters = new TokenValidationParameters
            {
                AuthenticationType = JwtBearerDefaults.AuthenticationScheme,
                ValidateIssuerSigningKey = true,
                RequireSignedTokens = true,
                ValidateIssuer = true,
                ValidIssuer = authority.TrimEnd('/'),
                ValidateAudience = true,
                ValidAudience = audience,
                ValidateLifetime = true,
                ClockSkew = TimeSpan.Zero,
                NameClaimType = "sub",
                RoleClaimType = ClaimTypes.Role
            };
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = context =>
                {
                    if (string.IsNullOrWhiteSpace(context.Principal?.FindFirst("iss")?.Value)
                        || string.IsNullOrWhiteSpace(context.Principal.FindFirst("sub")?.Value))
                        context.Fail("The token must contain iss and sub claims.");
                    return Task.CompletedTask;
                }
            };
        });
        builder.Services.AddAuthorization(options =>
        {
            options.AddPolicy("recipes.read", policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => !string.IsNullOrWhiteSpace(context.User.FindFirst("sub")?.Value))
                .RequireAssertion(context => HasScope(context.User, "recipes.read")));
            options.AddPolicy("recipes.write", policy => policy.RequireAuthenticatedUser()
                .RequireAssertion(context => !string.IsNullOrWhiteSpace(context.User.FindFirst("sub")?.Value))
                .RequireAssertion(context => HasScope(context.User, "recipes.write")));
        });

        var app = builder.Build();
        app.UseExceptionHandler();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapDefaultEndpoints();
        using (var scope = app.Services.CreateScope())
            scope.ServiceProvider.GetRequiredService<RecipeDbContext>().Database.Migrate();
        app.MapControllers();
        app.Run();
    }

    private static bool HasScope(ClaimsPrincipal user, string requiredScope) => user.Claims
        .Where(claim => claim.Type is "scope" or "scp")
        .SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        .Contains(requiredScope, StringComparer.Ordinal);
}
