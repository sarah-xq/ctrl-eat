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
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Data.Sqlite;
using SkiaSharp;
using User.Data;
using User.Domain.Entities;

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
        IProfilePictureStorage? storageService = null) => new WebApplicationFactory<Program>()
        .WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:User", $"Data Source={database};Pooling=False");
            builder.UseSetting("Authentication:Authority", Issuer);
            builder.UseSetting("Authentication:Audience", Audience);
            builder.ConfigureTestServices(services =>
            {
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
        bool includeSubject = true)
    {
        var now = DateTime.UtcNow;
        var key = new RsaSecurityKey(otherKey ?? signingKey) { KeyId = "test" };
        var claims = includeSubject
            ? new[] { new Claim("sub", subject), new Claim("scope", scope) }
            : new[] { new Claim("scope", scope) };
        var jwt = new JwtSecurityToken(issuer, audience,
            claims, now.AddHours(-2),
            expired ? now.AddHours(-1) : now.AddMinutes(10), new SigningCredentials(key, SecurityAlgorithms.RsaSha256));
        return new JwtSecurityTokenHandler().WriteToken(jwt);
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
    public async Task PublicHealthAndInvalidBearerRequests()
    {
        using var host = OpenApi();
        using var client = host.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/users/me")).StatusCode);
        using var forged = RSA.Create(2048);
        foreach (var token in new[] { "garbage", Token(expired: true), Token(issuer: "https://impostor.test"),
            Token(audience: "elsewhere"), Token(otherKey: forged), Token(includeSubject: false) })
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
        var jpeg = CreateImage("image/jpeg");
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
        Assert.True(image.Headers.CacheControl?.Private);
        Assert.True(image.Headers.CacheControl?.NoStore);
        Assert.True(image.Headers.CacheControl?.NoCache);
        Assert.Equal(TimeSpan.Zero, image.Headers.CacheControl?.MaxAge);
        Assert.Equal("nosniff", Assert.Single(image.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal(jpeg, await image.Content.ReadAsByteArrayAsync());

        UseToken(client, Token(subject: "bob"));
        using var otherImage = await client.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.NotFound, otherImage.StatusCode);
        Assert.True(otherImage.Headers.CacheControl?.Private);
        Assert.True(otherImage.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task InvalidProfilePictureDoesNotChangeSavedImage()
    {
        using var host = OpenApi();
        using var client = host.CreateClient();
        UseToken(client, Token(subject: "alice"));

        var valid = CreateImage("image/jpeg");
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
    public async Task StorageFailureReturnsSafeBadGatewayWithoutSecretDetails()
    {
        var storage = new FailingProfilePictureStorage();
        using var host = OpenApi(storage);
        using var client = host.CreateClient();
        UseToken(client, Token(subject: "alice"));
        var jpeg = CreateImage("image/jpeg");
        using var upload = new MultipartFormDataContent();
        var file = new ByteArrayContent(jpeg);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        upload.Add(file, "file", "profile.jpg");

        using var response = await client.PutAsync("/api/users/me/profile-picture", upload);
        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("storage-secret", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("account-key", body, StringComparison.OrdinalIgnoreCase);

        using var read = await client.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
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

        var jpeg = CreateImage("image/jpeg");
        using var upload = new MultipartFormDataContent();
        var file = new ByteArrayContent(jpeg);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        upload.Add(file, "file", "profile.jpg");

        using var uploaded = await deviceA.PutAsync("/api/users/me/profile-picture", upload);
        Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode);

        using var deviceBRead = await deviceB.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.OK, deviceBRead.StatusCode);
        Assert.Equal(jpeg, await deviceBRead.Content.ReadAsByteArrayAsync());

        using var otherRead = await otherUser.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.NotFound, otherRead.StatusCode);

        using var otherUpload = new MultipartFormDataContent();
        var otherFile = new ByteArrayContent(jpeg);
        otherFile.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        otherUpload.Add(otherFile, "file", "profile.jpg");
        using var deniedUpload = await otherUser.PutAsync(
            "/api/users/me/profile-picture",
            otherUpload);
        Assert.Equal(HttpStatusCode.OK, deniedUpload.StatusCode);

        using var deviceBImageAgain = await deviceB.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.OK, deviceBImageAgain.StatusCode);

        using var deviceAImageAgain = await deviceA.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(jpeg, await deviceAImageAgain.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task FailedMetadataReplacementPreservesPreviousPicture()
    {
        using var host = OpenApi();
        using var client = host.CreateClient();
        UseToken(client, Token(subject: "replace-failure"));
        var previousImage = CreateImage("image/jpeg");

        using (var upload = CreateUpload(previousImage, "image/jpeg"))
        {
            Assert.Equal(HttpStatusCode.OK,
                (await client.PutAsync("/api/users/me/profile-picture", upload)).StatusCode);
        }

        await using (var connection = new SqliteConnection($"Data Source={database};Pooling=False"))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "CREATE TRIGGER fail_picture_metadata BEFORE UPDATE OF ProfilePictureStorageKey ON Profiles BEGIN SELECT RAISE(FAIL, 'metadata update rejected'); END;";
            await command.ExecuteNonQueryAsync();
        }

        using (var replacement = CreateUpload(CreateImage("image/jpeg"), "image/jpeg"))
        {
            using var failedResponse = await client.PutAsync("/api/users/me/profile-picture", replacement);
            Assert.Equal(HttpStatusCode.InternalServerError, failedResponse.StatusCode);
        }

        using var read = await client.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(previousImage, await read.Content.ReadAsByteArrayAsync());
        Assert.Single(Directory.GetFiles(pictureDirectory));
    }

    [Fact]
    public async Task SuccessfulSameFormatReplacementRemovesPreviousObjectAfterCommit()
    {
        using var host = OpenApi();
        using var client = host.CreateClient();
        UseToken(client, Token(subject: "replace-success"));
        var previousImage = CreateImage("image/jpeg", SKColors.Red);
        var replacementImage = CreateImage("image/jpeg", SKColors.Blue);

        using (var upload = CreateUpload(previousImage, "image/jpeg"))
        {
            Assert.Equal(HttpStatusCode.OK,
                (await client.PutAsync("/api/users/me/profile-picture", upload)).StatusCode);
        }

        using (var replacement = CreateUpload(replacementImage, "image/jpeg"))
        {
            Assert.Equal(HttpStatusCode.OK,
                (await client.PutAsync("/api/users/me/profile-picture", replacement)).StatusCode);
        }

        using var read = await client.GetAsync("/api/users/me/profile-picture");
        Assert.Equal(replacementImage, await read.Content.ReadAsByteArrayAsync());
        Assert.Single(Directory.GetFiles(pictureDirectory));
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

    private static MultipartFormDataContent CreateUpload(byte[] image, string contentType)
    {
        var upload = new MultipartFormDataContent();
        var file = new ByteArrayContent(image);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        upload.Add(file, "file", "profile.jpg");
        return upload;
    }

    private static byte[] CreateImage(string contentType, SKColor? color = null)
    {
        var format = contentType switch
        {
            "image/jpeg" => SKEncodedImageFormat.Jpeg,
            "image/png" => SKEncodedImageFormat.Png,
            "image/webp" => SKEncodedImageFormat.Webp,
            _ => throw new ArgumentOutOfRangeException(nameof(contentType))
        };
        using var surface = SKSurface.Create(new SKImageInfo(8, 8));
        surface.Canvas.Clear(color ?? SKColors.White);
        using var image = surface.Snapshot();
        using var data = image.Encode(format, 100);
        return data.ToArray();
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
