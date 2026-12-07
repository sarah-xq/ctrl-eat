using System.Net;
using System.Text.Json;
using CtrlEat.RazorClient.Services;

namespace CtrlEat.RazorClient.Tests;

public sealed class UserApiClientTests
{
    [Fact]
    public async Task ProfileGetDeserializesAndForwardsAuthenticatedBearerToken()
    {
        var handler = new UserRecordingHandler(UserTestSupport.JsonResponse("{\"calorieGoal\":2100}"));
        var client = UserTestSupport.CreateClient(handler);

        var profile = await client.GetProfileAsync(CancellationToken.None);

        Assert.Equal(2100, profile.CalorieGoal);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("GET", request.Method);
        Assert.Equal("http://users.test/api/users/me", request.Uri);
        Assert.Equal("Bearer test-token", request.Authorization);
    }

    [Fact]
    public async Task CalorieGoalUpdateUsesExpectedRouteAndJsonContract()
    {
        var handler = new UserRecordingHandler(UserTestSupport.JsonResponse("{\"calorieGoal\":2200}"));
        var client = UserTestSupport.CreateClient(handler);

        var profile = await client.UpdateCalorieGoalAsync(2200, CancellationToken.None);

        Assert.Equal(2200, profile.CalorieGoal);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("PUT", request.Method);
        Assert.Equal("http://users.test/api/users/me/calorie-goal", request.Uri);
        Assert.Equal("Bearer test-token", request.Authorization);
        using var json = JsonDocument.Parse(request.Body!);
        Assert.Equal(2200, json.RootElement.GetProperty("calorieGoal").GetInt32());
    }

    [Fact]
    public async Task PictureUploadUsesMultipartFileFieldAndExpectedRoute()
    {
        var handler = new UserRecordingHandler(UserTestSupport.JsonResponse("{\"format\":\"Png\",\"sizeBytes\":4}"));
        var client = UserTestSupport.CreateClient(handler);
        await using var content = new MemoryStream([0x89, 0x50, 0x4e, 0x47]);

        var result = await client.UploadProfilePictureAsync(
            content, "avatar.png", "image/png", CancellationToken.None);

        Assert.Equal("Png", result.Format);
        Assert.Equal(4, result.SizeBytes);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("PUT", request.Method);
        Assert.Equal("http://users.test/api/users/me/profile-picture", request.Uri);
        Assert.Equal("Bearer test-token", request.Authorization);
        Assert.StartsWith("multipart/form-data;", request.ContentType);
        Assert.Contains("Content-Disposition: form-data; name=file; filename=avatar.png", request.Body);
        Assert.Contains("Content-Type: image/png", request.Body);
    }

    [Fact]
    public async Task PictureGetReturnsOnlyImageBytesFromAuthenticatedMeRoute()
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent([0x89, 0x50, 0x4e, 0x47])
        };
        response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        var handler = new UserRecordingHandler(response);
        var client = UserTestSupport.CreateClient(handler);

        var picture = await client.GetProfilePictureAsync(CancellationToken.None);

        Assert.NotNull(picture);
        Assert.Equal("image/png", picture.ContentType);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4e, 0x47 }, picture.Content);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("GET", request.Method);
        Assert.Equal("http://users.test/api/users/me/profile-picture", request.Uri);
        Assert.Equal("Bearer test-token", request.Authorization);
        Assert.Contains("image/jpeg, image/png, image/webp", request.Accept ?? string.Empty);
    }

    [Fact]
    public async Task MissingPictureReturnsNull()
    {
        var handler = new UserRecordingHandler(UserTestSupport.JsonResponse("{\"error\":\"No profile picture is saved.\"}", HttpStatusCode.NotFound));
        var client = UserTestSupport.CreateClient(handler);

        var picture = await client.GetProfilePictureAsync(CancellationToken.None);

        Assert.Null(picture);
        Assert.Single(handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, 401)]
    [InlineData(HttpStatusCode.Forbidden, 403)]
    public async Task UnauthorizedAndForbiddenResponsesMapToActionableExceptions(HttpStatusCode status, int expectedStatus)
    {
        var handler = new UserRecordingHandler(UserTestSupport.JsonResponse("{}", status));
        var client = UserTestSupport.CreateClient(handler);

        var exception = await Assert.ThrowsAsync<UserApiException>(
            () => client.GetProfileAsync(CancellationToken.None));

        Assert.Equal(expectedStatus, exception.StatusCode);
        Assert.NotEmpty(exception.Message);
    }

    [Fact]
    public async Task InvalidUploadContentTypeIsRejectedWithoutSendingRequest()
    {
        var handler = new UserRecordingHandler(UserTestSupport.JsonResponse("{}"));
        var client = UserTestSupport.CreateClient(handler);
        await using var content = new MemoryStream([1, 2, 3]);

        var exception = await Assert.ThrowsAsync<UserApiException>(() => client.UploadProfilePictureAsync(
            content, "avatar.gif", "image/gif", CancellationToken.None));

        Assert.Equal(400, exception.StatusCode);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task DependencyFailureAndInvalidJsonBecomeGatewayErrors()
    {
        var unavailable = UserTestSupport.CreateClient(new ThrowingUserHandler(new HttpRequestException("connection refused")));
        var unavailableException = await Assert.ThrowsAsync<UserApiException>(
            () => unavailable.GetProfileAsync(CancellationToken.None));
        Assert.Equal(503, unavailableException.StatusCode);

        var invalidResponse = UserTestSupport.CreateClient(
            new UserRecordingHandler(UserTestSupport.JsonResponse("not-json")));
        var invalidResponseException = await Assert.ThrowsAsync<UserApiException>(
            () => invalidResponse.GetProfileAsync(CancellationToken.None));
        Assert.Equal(502, invalidResponseException.StatusCode);
    }
}
