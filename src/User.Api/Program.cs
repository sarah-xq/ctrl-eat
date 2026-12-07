using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using User.Domain.Entities;
using User.Api.Security;
using User.Api.Services;
using User.Data;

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
        var requireHttpsMetadata = builder.Configuration.GetValue<bool?>("Authentication:RequireHttpsMetadata")
            ?? !(builder.Environment.IsDevelopment()
                && Uri.TryCreate(authority, UriKind.Absolute, out var authorityUri)
                && authorityUri.Host is "localhost" or "127.0.0.1" or "::1");
        var databaseProvider = builder.Configuration["Database:Provider"] ?? "Sqlite";
        var connectionString = builder.Configuration.GetConnectionString("User");

        builder.Services.AddDbContext<UserDbContext>(options =>
            UserDatabaseOptions.Configure(options, databaseProvider, connectionString));
        builder.Services.AddHealthChecks().AddDbContextCheck<UserDbContext>("database");
        builder.Services.AddScoped<UserProfileRepository>();
        builder.Services.AddScoped<UserProfileService>();
        builder.Services.AddScoped<UserProfilePictureService>();
        var pictureStoragePath = builder.Environment.IsDevelopment()
            ? builder.Configuration["ProfilePictures:StoragePath"] ?? "profile-pictures"
            : builder.Configuration["ProfilePictures:StoragePath"]
                ?? throw new InvalidOperationException("ProfilePictures:StoragePath is required outside Development.");
        builder.Services.AddSingleton<IProfilePictureStorage>(
            new LocalProfilePictureStorage(Path.GetFullPath(pictureStoragePath)));
        builder.Services.AddControllers();

        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.Authority = authority;
                options.Audience = audience;
                options.MapInboundClaims = false;
                options.RequireHttpsMetadata = requireHttpsMetadata;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    RequireSignedTokens = true,
                    ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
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
            options.AddPolicy(SecurityPolicies.UsersRead, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => !string.IsNullOrWhiteSpace(context.User.FindFirst("sub")?.Value))
                .RequireAssertion(context => HasScope(context.User, "users.read")));
            options.AddPolicy(SecurityPolicies.UsersWrite, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => !string.IsNullOrWhiteSpace(context.User.FindFirst("sub")?.Value))
                .RequireAssertion(context => HasScope(context.User, "users.write")));
        });

        var writePermitLimit = builder.Configuration.GetValue("RateLimiting:WritePermitLimit", 10);
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(RateLimitPolicies.Writes, context =>
            {
                // Budget per authenticated account, with an address fallback
                // for callers that have not authenticated yet.
                var partitionKey = context.User.FindFirst("sub")?.Value
                    ?? context.Connection.RemoteIpAddress?.ToString()
                    ?? "anonymous";
                return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ =>
                    new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = writePermitLimit,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    });
            });
            options.OnRejected = (rejection, _) =>
            {
                rejection.HttpContext.RequestServices
                    .GetRequiredService<ILoggerFactory>()
                    .CreateLogger("User.Api.RateLimiting")
                    .LogWarning(
                        "Write rate limit rejected a request for {Path}.",
                        rejection.HttpContext.Request.Path);
                return ValueTask.CompletedTask;
            };
        });

        var clientOrigin = builder.Environment.IsDevelopment()
            ? "http://localhost:5173"
            : builder.Configuration["Cors:ClientOrigin"]
                ?? throw new InvalidOperationException("Cors:ClientOrigin is required outside Development.");
        builder.Services.AddCors(options => options.AddPolicy("Client", policy =>
            policy.WithOrigins(clientOrigin).AllowAnyHeader().AllowAnyMethod()));

        var app = builder.Build();
        using (var scope = app.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<UserDbContext>().Database.Migrate();
        }

        app.UseCors("Client");
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();
        app.MapDefaultEndpoints();
        app.MapControllers();
        app.Run();
    }

    private static bool HasScope(ClaimsPrincipal user, string requiredScope) =>
        user.Claims
            .Where(claim => claim.Type is "scope" or "scp")
            .SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Contains(requiredScope, StringComparer.Ordinal);
}