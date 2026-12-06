using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.Extensions.DependencyInjection.Extensions;
using User.Data;
using User.Domain.Entities;
using User.TestSupport;

namespace User.IntegrationTests;

public sealed class UserProfileApiTests : IDisposable
{
    private const string Issuer = "https://issuer.example.test";
    private const string Audience = "ctrleat-users";
    private readonly string database = Path.Combine(Path.GetTempPath(), $"ctrleat-{Guid.NewGuid():N}.db");
    private readonly RSA signingKey = RSA.Create(2048);
    private readonly string pictureDirectory = Path.Combine(
        Path.GetTempPath(),
        $"ctrleat-pictures-{Guid.NewGuid():N}");

    private WebApplicationFactory<Program> OpenApi(
        IProfilePictureStorage? storageService = null,
        string? environment = null,
        ILoggerProvider? loggerProvider = null,
        Dictionary<string, string>? settings = null) => new WebApplicationFactory<Program>()
        .WithWebHostBuilder(builder =>
        {
            if (environment is not null)
            {
                builder.UseEnvironment(environment);
            }

            builder.UseSetting("ConnectionStrings:User", $"Data Source={database};Pooling=False");
            builder.UseSetting("Authentication:Authority", Issuer);
            builder.UseSetting("Authentication:Audience", Audience);
            builder.UseSetting("Cors:ClientOrigin", "https://client.example.test");
            builder.UseSetting("ProfilePictures:StoragePath", pictureDirectory);
            foreach (var setting in settings ?? [])
            {
                builder.UseSetting(setting.Key, setting.Value);
            }

            builder.ConfigureTestServices(services =>
            {
                if (loggerProvider is not null)
                {
                    services.AddSingleton(loggerProvider);
                }

                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    var discovery = new OpenIdConnectConfiguration { Issuer = Issuer };
                    discovery.SigningKeys.Add(new RsaSecurityKey(signingKey) { KeyId = "test" });
                    options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(discovery);
                });
                services.RemoveAll<IProfilePictureStorage>();
                services.AddSingleton<IProfilePictureStorage>(
                    storageService ?? new LocalProfilePictureStorage(pictureDirectory));
            });
        });

    private string Token(string subject = "alice", string scope = "users.read users.write",
        string issuer = Issuer, string audience = Audience, bool expired = false, RSA? otherKey = null,
        bool includeSubject = true, string algorithm = SecurityAlgorithms.RsaSha256)
    {
        var now = DateTime.UtcNow;
        var key = new RsaSecurityKey(otherKey ?? signingKey) { KeyId = "test" };
        var claims = includeSubject
            ? new[] { new Claim("sub", subject), new Claim("scope", scope) }
            : new[] { new Claim("scope", scope) };
        var jwt = new JwtSecurityToken(issuer, audience,
            claims, now.AddHours(-2),
            expired ? now.AddHours(-1) : now.AddMinutes(10), new SigningCredentials(key, algorithm));
        return new JwtSecurityTokenHandler().WriteToken(jwt);
    }

    private static MultipartFormDataContent PictureUpload(
        byte[] content,
        string contentType = "image/jpeg")
    {
        var upload = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        upload.Add(file, "file", "profile.jpg");
        return upload;
    }

    private static void UseToken(HttpClient client, string token) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

    private static async Task<int?> Goal(HttpClient client)
    {
        using var response = await client.GetAsync("/api/users/me");
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("calorieGoal", Assert.Single(json.EnumerateObject()).Name);
        return json.GetProperty("calorieGoal").Deserialize<int?>();
    }

    [Fact]
    public async Task ResponsesCarrySecurityHeadersAndHstsOutsideDevelopment()
    {
        using var host = OpenApi(environment: "Production");
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://api.example.test")
        });

        using var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
        Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
        Assert.Contains(
            "default-src 'none'",
            Assert.Single(response.Headers.GetValues("Content-Security-Policy")));
        Assert.Contains(
            "max-age=",
            Assert.Single(response.Headers.GetValues("Strict-Transport-Security")));
    }

    [Fact]
    public async Task WriteRoutesAreRateLimitedPerAccount()
    {
        using var host = OpenApi(settings: new Dictionary<string, string>
        {
            ["RateLimiting:WritePermitLimit"] = "3"
        });
        using var client = host.CreateClient();
        UseToken(client, Token(subject: "alice"));

        for (var attempt = 0; attempt < 3; attempt++)
        {
            Assert.Equal(
                HttpStatusCode.OK,
                (await client.PutAsJsonAsync(
                    "/api/users/me/calorie-goal",
                    new { calorieGoal = 2000 + attempt })).StatusCode);
        }

        Assert.Equal(
            HttpStatusCode.TooManyRequests,
            (await client.PutAsJsonAsync(
                "/api/users/me/calorie-goal",
                new { calorieGoal = 2100 })).StatusCode);

        using (var upload = PictureUpload(TestImages.Jpeg()))
        {
            Assert.Equal(
                HttpStatusCode.TooManyRequests,
                (await client.PutAsync("/api/users/me/profile-picture", upload)).StatusCode);
        }

        // Another account keeps its own write budget.
        UseToken(client, Token(subject: "bob"));
        Assert.Equal(
            HttpStatusCode.OK,
            (await client.PutAsJsonAsync(
                "/api/users/me/calorie-goal",
                new { calorieGoal = 1900 })).StatusCode);
    }

    [Fact]
    public async Task DevelopmentResponsesCarryHeadersWithoutHsts()
    {
        using var host = OpenApi();
        using var client = host.CreateClient();

        using var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.False(response.Headers.Contains("Strict-Transport-Security"));
    }

    [Fact]
    public async Task PublicHealthAndInvalidBearerRequests()
    {
        using var host = OpenApi();
        using var client = host.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/users/me")).StatusCode);
        using var forged = RSA.Create(2048);
        foreach (var token in new[] { "garbage", Token(expired: true), Token(issuer: "https://impostor.test"),
            Token(audience: "elsewhere"), Token(otherKey: forged), Token(includeSubject: false),
            Token(algorithm: SecurityAlgorithms.RsaSha512), Token(algorithm: SecurityAlgorithms.RsaSsaPssSha256) })
        {
            UseToken(client, token);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/users/me")).StatusCode);
        }
    }

    [Fact]
    public async Task ReadAndWritePermissionsAreIndependent()
    {
        using var host = OpenApi();
        using var client = host.CreateClient();
        UseToken(client, Token(scope: "users.read"));
        Assert.Null(await Goal(client));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/users/me/calorie-goal", new { calorieGoal = 2000 })).StatusCode);
        UseToken(client, Token(scope: "users.write"));
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/users/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/api/users/me/calorie-goal", new { calorieGoal = 2000 })).StatusCode);
    }

    [Fact]
    public async Task InvalidEditsKeepSavedValueAndUsersRemainIsolatedAfterRestart()
    {
        using (var host = OpenApi())
        using (var client = host.CreateClient())
        {
            UseToken(client, Token());
            Assert.Null(await Goal(client));
            (await client.PutAsJsonAsync("/api/users/me/calorie-goal", new { calorieGoal = 2100 })).EnsureSuccessStatusCode();
            foreach (var json in new[] { "{}", "{", "{\"calorieGoal\":null}", "{\"calorieGoal\":0}",
                "{\"calorieGoal\":-1}", "{\"calorieGoal\":2.5}", "{\"calorieGoal\":2147483648}" })
            {
                using var body = new StringContent(json, Encoding.UTF8, "application/json");
                Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsync("/api/users/me/calorie-goal", body)).StatusCode);
            }
            Assert.Equal(2100, await Goal(client));
            UseToken(client, Token(subject: "bob"));
            client.DefaultRequestHeaders.Add("X-User-Id", "alice");
            Assert.Null(await Goal(client));
            (await client.PutAsJsonAsync("/api/users/me/calorie-goal", new { calorieGoal = 1800 })).EnsureSuccessStatusCode();
        }
        using var restarted = OpenApi();
        using var reader = restarted.CreateClient();
        UseToken(reader, Token());
        Assert.Equal(2100, await Goal(reader));
        UseToken(reader, Token(subject: "bob"));
        Assert.Equal(1800, await Goal(reader));
    }

    [Fact]
    public async Task ProfilePictureUploadAndPrivateReadUseAuthenticatedAccount()
    {
        using var host = OpenApi();
        using var client = host.CreateClient();
        UseToken(client, Token(subject: "alice"));
        var jpeg = TestImages.Jpeg();
        using var upload = new MultipartFormDataContent();
        var file = new ByteArrayContent(jpeg);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        upload.Add(file, "file", "profile.jpg");

        using var response = await client.PutAsync("/api/users/me/profile-picture", upload);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var saved = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Jpeg", saved.GetProperty("format").GetString());
        Assert.Equal(jpeg.Length, saved.GetProperty("sizeBytes").GetInt64());

        using var image = await client.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/jpeg", image.Content.Headers.ContentType?.MediaType);
        Assert.Equal(jpeg, await image.Content.ReadAsByteArrayAsync());

        UseToken(client, Token(subject: "bob"));
        using var otherImage = await client.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.NotFound, otherImage.StatusCode);
    }

    [Fact]
    public async Task InvalidProfilePictureDoesNotChangeSavedImage()
    {
        using var host = OpenApi();
        using var client = host.CreateClient();
        UseToken(client, Token(subject: "alice"));

        var valid = TestImages.Jpeg();
        using (var validUpload = new MultipartFormDataContent())
        {
            var file = new ByteArrayContent(valid);
            file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            validUpload.Add(file, "file", "profile.jpg");
            Assert.Equal(HttpStatusCode.OK,
                (await client.PutAsync("/api/users/me/profile-picture", validUpload)).StatusCode);
        }

        using var invalidUpload = new MultipartFormDataContent();
        var spoofed = new ByteArrayContent("GIF89a".Select(character => (byte)character).ToArray());
        spoofed.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        invalidUpload.Add(spoofed, "file", "profile.gif");
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PutAsync("/api/users/me/profile-picture", invalidUpload)).StatusCode);

        using var image = await client.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal(valid, await image.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task OversizedAndUnsupportedUploadsAreRejected()
    {
        using var host = OpenApi();
        using var client = host.CreateClient();
        UseToken(client, Token(subject: "alice"));

        using var unsupported = new MultipartFormDataContent();
        var gif = new ByteArrayContent("GIF89a".Select(character => (byte)character).ToArray());
        gif.Headers.ContentType = new MediaTypeHeaderValue("image/gif");
        unsupported.Add(gif, "file", "profile.gif");
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PutAsync("/api/users/me/profile-picture", unsupported)).StatusCode);

        using var oversized = new MultipartFormDataContent();
        var bytes = new byte[ProfilePictureRules.MaximumSizeBytes + 1];
        var image = new ByteArrayContent(bytes);
        image.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        oversized.Add(image, "file", "profile.png");
        Assert.True((await client.PutAsync("/api/users/me/profile-picture", oversized)).StatusCode
            is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact]
    public async Task PictureRoutesRequireAuthenticationAndScopes()
    {
        using var host = OpenApi();
        using var client = host.CreateClient();
        var image = TestImages.Jpeg();

        // No credentials at all.
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/users/me/profile-picture")).StatusCode);
        using (var anonymousUpload = PictureUpload(image))
        {
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await client.PutAsync("/api/users/me/profile-picture", anonymousUpload)).StatusCode);
        }

        // Expired credentials are rejected on both routes.
        UseToken(client, Token(expired: true));
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/users/me/profile-picture")).StatusCode);
        using (var expiredUpload = PictureUpload(image))
        {
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await client.PutAsync("/api/users/me/profile-picture", expiredUpload)).StatusCode);
        }

        // A read-only token cannot upload, even though it can read.
        UseToken(client, Token(scope: "users.read"));
        using (var readOnlyUpload = PictureUpload(image))
        {
            Assert.Equal(HttpStatusCode.Forbidden,
                (await client.PutAsync("/api/users/me/profile-picture", readOnlyUpload)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.NotFound,
            (await client.GetAsync("/api/users/me/profile-picture")).StatusCode);

        // A write-only token can upload but cannot read the private image back.
        UseToken(client, Token(scope: "users.write"));
        using (var writeUpload = PictureUpload(image))
        {
            Assert.Equal(HttpStatusCode.OK,
                (await client.PutAsync("/api/users/me/profile-picture", writeUpload)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.GetAsync("/api/users/me/profile-picture")).StatusCode);

        // The designated read scope returns the saved bytes.
        UseToken(client, Token(scope: "users.read"));
        using var read = await client.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(image, await read.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task PrivatePictureResponseIsNotCacheable()
    {
        using var host = OpenApi();
        using var client = host.CreateClient();
        UseToken(client, Token(subject: "alice"));

        using (var upload = PictureUpload(TestImages.Jpeg()))
        {
            Assert.Equal(
                HttpStatusCode.OK,
                (await client.PutAsync("/api/users/me/profile-picture", upload)).StatusCode);
        }

        using var image = await client.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        var cacheControl = Assert.Single(image.Headers.GetValues("Cache-Control"));
        Assert.Contains("private", cacheControl, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("no-store", cacheControl, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("nosniff", Assert.Single(image.Headers.GetValues("X-Content-Type-Options")));
        Assert.Contains(
            "Authorization",
            Assert.Single(image.Headers.GetValues("Vary")),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task FiveMebibyteUploadIsAcceptedAndOneByteOverIsRejected()
    {
        using var host = OpenApi();
        using var client = host.CreateClient();
        UseToken(client, Token(subject: "alice"));

        var atLimit = TestImages.JpegOfSize((int)ProfilePictureRules.MaximumSizeBytes);
        using (var upload = PictureUpload(atLimit))
        {
            using var response = await client.PutAsync("/api/users/me/profile-picture", upload);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var saved = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal((long)atLimit.Length, saved.GetProperty("sizeBytes").GetInt64());
        }

        var overLimit = TestImages.JpegOfSize((int)ProfilePictureRules.MaximumSizeBytes + 1);
        using (var upload = PictureUpload(overLimit))
        {
            using var response = await client.PutAsync("/api/users/me/profile-picture", upload);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }

        using var image = await client.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal(atLimit, await image.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task UnhandledFailuresReturnProblemDetailsWithoutInternalDetail()
    {
        var logger = new CollectingLoggerProvider();
        using var host = OpenApi(
            new UnexpectedProfilePictureStorage(),
            environment: "Production",
            loggerProvider: logger);
        using var client = host.CreateClient();
        UseToken(client, Token(subject: "alice"));

        using var upload = PictureUpload(TestImages.Jpeg());
        using var response = await client.PutAsync("/api/users/me/profile-picture", upload);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("internal-secret-detail", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("traceId", body, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(logger.Entries, entry => entry.Level == LogLevel.Error);
    }

    [Fact]
    public async Task AuthenticationFailuresAreLoggedWithoutTokenContent()
    {
        var logger = new CollectingLoggerProvider();
        using var host = OpenApi(loggerProvider: logger);
        using var client = host.CreateClient();
        using var forged = RSA.Create(2048);
        var token = Token(otherKey: forged);
        UseToken(client, token);

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await client.GetAsync("/api/users/me")).StatusCode);

        var warnings = logger.Entries.Where(entry => entry.Level == LogLevel.Warning).ToArray();
        Assert.NotEmpty(warnings);
        Assert.Contains(
            warnings,
            entry => entry.Message.Contains("authentication failed", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(warnings, entry => entry.Message.Contains(token, StringComparison.Ordinal));
    }

    [Fact]
    public async Task StorageFailureReturnsSafeServiceUnavailableWithoutSecretDetails()
    {
        var storage = new FailingProfilePictureStorage();
        using var host = OpenApi(storage);
        using var client = host.CreateClient();
        UseToken(client, Token(subject: "alice"));
        var jpeg = TestImages.Jpeg();
        using var upload = new MultipartFormDataContent();
        var file = new ByteArrayContent(jpeg);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        upload.Add(file, "file", "profile.jpg");

        using var response = await client.PutAsync("/api/users/me/profile-picture", upload);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("storage-secret", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("account-key", body, StringComparison.OrdinalIgnoreCase);

        using var read = await client.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
    }

    [Fact]
    public async Task FailedReplacementPreservesPreviousPictureAndMetadata()
    {
        var storage = new FailingAfterFirstWriteStorage(
            new LocalProfilePictureStorage(pictureDirectory));
        using var host = OpenApi(storage);
        using var client = host.CreateClient();
        UseToken(client, Token(subject: "alice"));

        var first = TestImages.Jpeg();
        using (var firstUpload = new MultipartFormDataContent())
        {
            var file = new ByteArrayContent(first);
            file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            firstUpload.Add(file, "file", "profile.jpg");
            Assert.Equal(HttpStatusCode.OK,
                (await client.PutAsync("/api/users/me/profile-picture", firstUpload)).StatusCode);
        }

        var replacement = TestImages.JpegOfSize(512);
        using (var replacementUpload = new MultipartFormDataContent())
        {
            var file = new ByteArrayContent(replacement);
            file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            replacementUpload.Add(file, "file", "profile.jpg");
            using var failed = await client.PutAsync(
                "/api/users/me/profile-picture", replacementUpload);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, failed.StatusCode);
            Assert.DoesNotContain(
                "storage-secret",
                await failed.Content.ReadAsStringAsync(),
                StringComparison.OrdinalIgnoreCase);
        }

        using var image = await client.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.OK, image.StatusCode);
        Assert.Equal("image/jpeg", image.Content.Headers.ContentType?.MediaType);
        Assert.Equal((long)first.Length, image.Content.Headers.ContentLength);
        Assert.Equal(first, await image.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task CrossDeviceWorkflowUsesIndependentSessionsAndSharedPicture()
    {
        using var host = OpenApi();
        using var deviceA = host.CreateClient();
        using var deviceB = host.CreateClient();
        using var otherUser = host.CreateClient();

        var deviceAToken = Token(subject: "cross-device-user");
        var deviceBToken = Token(subject: "cross-device-user");
        UseToken(deviceA, deviceAToken);
        UseToken(deviceB, deviceBToken);
        UseToken(otherUser, Token(subject: "other-user"));

        // Each account uploads distinct bytes in a distinct format, so a read
        // can only match if it came from that account's own saved object.
        var firstAccountImage = TestImages.Jpeg();
        var secondAccountImage = TestImages.Png();

        using (var upload = PictureUpload(firstAccountImage))
        {
            using var uploaded = await deviceA.PutAsync("/api/users/me/profile-picture", upload);
            Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);
        }

        using var deviceBRead = await deviceB.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.OK, deviceBRead.StatusCode);
        Assert.Equal("image/jpeg", deviceBRead.Content.Headers.ContentType?.MediaType);
        Assert.Equal(firstAccountImage, await deviceBRead.Content.ReadAsByteArrayAsync());

        using var otherRead = await otherUser.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.NotFound, otherRead.StatusCode);

        using (var otherUpload = PictureUpload(secondAccountImage, "image/png"))
        {
            using var secondUpload = await otherUser.PutAsync(
                "/api/users/me/profile-picture",
                otherUpload);
            Assert.Equal(HttpStatusCode.OK, secondUpload.StatusCode);
        }

        using var otherReadAgain = await otherUser.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.OK, otherReadAgain.StatusCode);
        Assert.Equal("image/png", otherReadAgain.Content.Headers.ContentType?.MediaType);
        Assert.Equal(secondAccountImage, await otherReadAgain.Content.ReadAsByteArrayAsync());

        // The first account's independent session still sees its own image.
        using var deviceBImageAgain = await deviceB.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.OK, deviceBImageAgain.StatusCode);
        Assert.Equal("image/jpeg", deviceBImageAgain.Content.Headers.ContentType?.MediaType);
        Assert.Equal(firstAccountImage, await deviceBImageAgain.Content.ReadAsByteArrayAsync());

        using var deviceAImageAgain = await deviceA.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.OK, deviceAImageAgain.StatusCode);
        Assert.Equal(firstAccountImage, await deviceAImageAgain.Content.ReadAsByteArrayAsync());
    }

    public void Dispose()
    {
        signingKey.Dispose();
        File.Delete(database);
        if (Directory.Exists(pictureDirectory))
        {
            Directory.Delete(pictureDirectory, recursive: true);
        }
    }

    private sealed class CollectingLoggerProvider : ILoggerProvider
    {
        private readonly ConcurrentQueue<(LogLevel Level, string Message)> entries = new();

        public IReadOnlyCollection<(LogLevel Level, string Message)> Entries => entries;

        public ILogger CreateLogger(string categoryName) => new Collector(this);

        public void Dispose()
        {
        }

        private sealed class Collector(CollectingLoggerProvider owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                owner.entries.Enqueue((logLevel, formatter(state, exception)));
        }
    }

    private sealed class UnexpectedProfilePictureStorage : IProfilePictureStorage
    {
        public Task<ProfilePictureReference> StoreAsync(
            string accountKey,
            ProfilePictureUpload upload,
            CancellationToken cancellationToken) =>
            throw new InvalidOperationException(
                "internal-secret-detail: unexpected provider response");

        public Task<Stream?> OpenReadAsync(
            ProfilePictureReference picture,
            CancellationToken cancellationToken) =>
            throw new InvalidOperationException(
                "internal-secret-detail: unexpected provider response");

        public Task DeleteAsync(
            ProfilePictureReference picture,
            CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class FailingAfterFirstWriteStorage(IProfilePictureStorage inner)
        : IProfilePictureStorage
    {
        private int stored;

        public Task<ProfilePictureReference> StoreAsync(
            string accountKey,
            ProfilePictureUpload upload,
            CancellationToken cancellationToken)
        {
            if (Interlocked.Increment(ref stored) > 1)
            {
                throw new IOException("storage-secret: provider credentials must not leak");
            }

            return inner.StoreAsync(accountKey, upload, cancellationToken);
        }

        public Task<Stream?> OpenReadAsync(
            ProfilePictureReference picture,
            CancellationToken cancellationToken) =>
            inner.OpenReadAsync(picture, cancellationToken);

        public Task DeleteAsync(
            ProfilePictureReference picture,
            CancellationToken cancellationToken) =>
            inner.DeleteAsync(picture, cancellationToken);
    }

    private sealed class FailingProfilePictureStorage : IProfilePictureStorage
    {
        public Task<ProfilePictureReference> StoreAsync(
            string accountKey,
            ProfilePictureUpload upload,
            CancellationToken cancellationToken)
        {
            throw new IOException("storage-secret: provider credentials must not leak");
        }

        public Task<Stream?> OpenReadAsync(
            ProfilePictureReference picture,
            CancellationToken cancellationToken)
        {
            throw new IOException("storage-secret: provider credentials must not leak");
        }

        public Task DeleteAsync(
            ProfilePictureReference picture,
            CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }
}
