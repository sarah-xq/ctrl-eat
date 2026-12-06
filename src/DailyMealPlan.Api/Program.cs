using System.Security.Claims;
using DailyMealPlan.Api.Clients;
using DailyMealPlan.Api.Services;
using DailyMealPlan.Data;
using DailyMealPlan.Data.Repositories;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

public partial class Program
{
    public static void Main(string[] args)
    {
        var builder = WebApplication.CreateBuilder(args);
        builder.AddServiceDefaults();
        var authority = builder.Configuration["Authentication:Authority"]
            ?? throw new InvalidOperationException("Authentication:Authority is required.");
        var audience = builder.Configuration["Authentication:Audience"]
            ?? "ctrleat-mealplans";
        var databaseProvider = builder.Configuration["Database:Provider"] ?? "Sqlite";
        var connectionString = builder.Configuration.GetConnectionString("DailyMealPlan");
        if (string.Equals(databaseProvider, "Sqlite", StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrWhiteSpace(connectionString))
        {
            connectionString = "Data Source=daily-meal-plans.db";
        }
        var localTransport = builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing");
        var ingredientUrl = builder.Configuration["LookupServices:IngredientBaseUrl"];
        if (!Uri.TryCreate(ingredientUrl, UriKind.Absolute, out var ingredientUri)
            || (ingredientUri.Scheme is not ("http" or "https")
                && !(localTransport && ingredientUri.Scheme == "https+http"))
            || (!localTransport && ingredientUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("LookupServices:IngredientBaseUrl must be an absolute HTTP or HTTPS URL.");
        }

        var recipeUrl = builder.Configuration["LookupServices:RecipeBaseUrl"];
        if (!Uri.TryCreate(recipeUrl, UriKind.Absolute, out var recipeUri)
            || (recipeUri.Scheme is not ("http" or "https")
                && !(localTransport && recipeUri.Scheme == "https+http"))
            || (!localTransport && recipeUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("LookupServices:RecipeBaseUrl must be an absolute HTTP or HTTPS URL.");
        }

        var dependencies = builder.Configuration.GetSection("DependencyAuthentication")
            .Get<DailyMealPlanDependencyOptions>() ?? new();
        if (!Uri.TryCreate(dependencies.TokenEndpoint, UriKind.Absolute, out var tokenEndpointUri)
            || tokenEndpointUri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException("DependencyAuthentication:TokenEndpoint must be an absolute HTTP or HTTPS URL.");
        }

        builder.Services.AddDbContext<DailyMealPlanDbContext>(options =>
            DailyMealPlanDatabaseOptions.Configure(options, databaseProvider, connectionString));
        builder.Services.AddHealthChecks().AddDbContextCheck<DailyMealPlanDbContext>("database");
        builder.Services.AddScoped<IDailyMealPlanRepository, EfDailyMealPlanRepository>();
        builder.Services.AddScoped<DailyMealPlanService>();

        builder.Services.Configure<DailyMealPlanDependencyOptions>(
            builder.Configuration.GetSection("DependencyAuthentication"));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddHttpClient<ClientCredentialsDailyMealPlanTokenProvider>(client =>
            client.Timeout = dependencies.Timeout);
        builder.Services.AddSingleton<IDailyMealPlanAccessTokenProvider>(services =>
            services.GetRequiredService<ClientCredentialsDailyMealPlanTokenProvider>());
        builder.Services.AddHttpClient<RecipeLookupClient>(client =>
        {
            client.BaseAddress = recipeUri;
            client.Timeout = dependencies.Timeout;
        });
        builder.Services.AddHttpClient<IngredientLookupClient>(client =>
        {
            client.BaseAddress = ingredientUri;
            client.Timeout = dependencies.Timeout;
        });

        builder.Services.AddControllers();
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Authority = authority;
                options.Audience = audience;
                options.MapInboundClaims = false;
                options.RequireHttpsMetadata = !(builder.Environment.IsDevelopment()
                    && Uri.TryCreate(authority, UriKind.Absolute, out var authorityUri)
                    && authorityUri.Host is "localhost" or "127.0.0.1" or "::1");
                options.TokenValidationParameters = new TokenValidationParameters
                {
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
                        {
                            context.Fail("The token must contain iss and sub claims.");
                        }

                        return Task.CompletedTask;
                    }
                };
            });

        builder.Services.AddAuthorization(options =>
        {
            options.AddPolicy("daily-meal-plans.read", policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => HasIdentity(context.User))
                .RequireAssertion(context => HasScope(context.User, "daily-meal-plans.read")));
            options.AddPolicy("daily-meal-plans.write", policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => HasIdentity(context.User))
                .RequireAssertion(context => HasScope(context.User, "daily-meal-plans.write")));
        });

        var app = builder.Build();
        using (var scope = app.Services.CreateScope())
        {
            scope.ServiceProvider
                .GetRequiredService<DailyMealPlanDbContext>()
                .Database.Migrate();
        }

        app.UseAuthentication();
        app.UseAuthorization();
        app.MapDefaultEndpoints();
        app.MapControllers();
        app.Run();
    }

    private static bool HasIdentity(ClaimsPrincipal user) =>
        !string.IsNullOrWhiteSpace(user.FindFirst("iss")?.Value)
        && !string.IsNullOrWhiteSpace(user.FindFirst("sub")?.Value);

    private static bool HasScope(ClaimsPrincipal user, string requiredScope) =>
        user.Claims
            .Where(claim => claim.Type is "scope" or "scp")
            .SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Contains(requiredScope, StringComparer.Ordinal);
}