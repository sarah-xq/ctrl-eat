using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using StorageLocation.Api.Clients;
using StorageLocation.Api.Services;
using StorageLocation.Data;
using StorageLocation.Data.Repositories;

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
        var connectionString = builder.Configuration.GetConnectionString("StorageLocation")
            ?? throw new InvalidOperationException("ConnectionStrings:StorageLocation is required.");
        var databaseProvider = builder.Configuration["Database:Provider"] ?? "Sqlite";
        var ingredientApiBaseUrl = builder.Configuration["IngredientApi:BaseUrl"];
        var localTransport = builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing");
        if (!Uri.TryCreate(ingredientApiBaseUrl, UriKind.Absolute, out var ingredientApiUri)
            || (ingredientApiUri.Scheme is not ("http" or "https")
                && !(localTransport && ingredientApiUri.Scheme == "https+http"))
            || (!localTransport && ingredientApiUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("IngredientApi:BaseUrl must be configured as an absolute HTTP or HTTPS URL.");
        }
        var tokenEndpoint = builder.Configuration["IngredientApi:TokenEndpoint"];
        if (!Uri.TryCreate(tokenEndpoint, UriKind.Absolute, out var tokenEndpointUri)
            || tokenEndpointUri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException("IngredientApi:TokenEndpoint must be configured as an absolute HTTP or HTTPS URL.");
        }

        builder.Services.AddDbContext<StorageLocationDbContext>(options =>
            StorageLocationDatabaseOptions.Configure(options, databaseProvider, connectionString));
        builder.Services.AddHealthChecks().AddDbContextCheck<StorageLocationDbContext>("database");
        builder.Services.AddScoped<IStorageLocationRepository, StorageLocationRepository>();
        builder.Services.AddScoped<StorageLocationService>();
        builder.Services.Configure<IngredientApiOptions>(builder.Configuration.GetSection("IngredientApi"));
        builder.Services.AddSingleton(TimeProvider.System);
        var dependency = builder.Configuration.GetSection("IngredientApi").Get<IngredientApiOptions>() ?? new();
        builder.Services.AddHttpClient<ClientCredentialsIngredientTokenProvider>(client =>
        {
            client.Timeout = dependency.Timeout;
        });
        builder.Services.AddSingleton<IIngredientAccessTokenProvider>(services =>
            services.GetRequiredService<ClientCredentialsIngredientTokenProvider>());
        builder.Services.AddHttpClient<IIngredientClient, HttpIngredientClient>(client =>
        {
            client.BaseAddress = ingredientApiUri;
            client.Timeout = dependency.Timeout;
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
                        {
                            context.Fail("The token must contain iss and sub claims.");
                        }

                        return Task.CompletedTask;
                    }
                };
            });
        builder.Services.AddAuthorization(options =>
        {
            options.AddPolicy("storage-locations.read", policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => !string.IsNullOrWhiteSpace(context.User.FindFirst("sub")?.Value))
                .RequireAssertion(context => HasScope(context.User, "storage-locations.read")));
            options.AddPolicy("storage-locations.write", policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => !string.IsNullOrWhiteSpace(context.User.FindFirst("sub")?.Value))
                .RequireAssertion(context => HasScope(context.User, "storage-locations.write")));
        });

        var app = builder.Build();
        app.UseExceptionHandler(errorApp => errorApp.Run(context =>
        {
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            return Task.CompletedTask;
        }));

        app.UseAuthentication();
        app.UseAuthorization();

        app.MapDefaultEndpoints();
        using (var scope = app.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<StorageLocationDbContext>().Database.Migrate();
        }

        app.MapControllers();
        app.Run();
    }

    private static bool HasScope(ClaimsPrincipal user, string requiredScope) =>
        user.Claims
            .Where(claim => claim.Type is "scope" or "scp")
            .SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Contains(requiredScope, StringComparer.Ordinal);
}
