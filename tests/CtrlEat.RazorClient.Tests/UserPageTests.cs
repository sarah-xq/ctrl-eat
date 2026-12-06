using System.Net;
using System.Text;
using CtrlEat.RazorClient.Pages.Users;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CtrlEat.RazorClient.Tests;

public sealed class UserPageTests
{
    [Fact]
    public async Task IndexLoadsProfileAndAvailableAuthenticatedClaims()
    {
        var handler = new UserRecordingHandler(UserTestSupport.JsonResponse("{\"calorieGoal\":2000}"));
        var model = UserTestSupport.CreatePageModel(handler);

        var result = await model.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Equal(2000, model.Profile!.CalorieGoal);
        Assert.Equal("test-user", model.DisplayName);
        Assert.Equal("test@example.test", model.Email);
    }

    [Fact]
    public async Task UnauthorizedProfileResponseShowsSignInActionWithoutChallenge()
    {
        var handler = new UserRecordingHandler(UserTestSupport.JsonResponse("{}", HttpStatusCode.Unauthorized));
        var model = UserTestSupport.CreatePageModel(handler);

        var result = await model.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.True(model.SignInRequired);
        Assert.Contains("Sign in again", model.Error);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task ForbiddenProfileResponseShowsErrorWithoutSignInChallenge()
    {
        var handler = new UserRecordingHandler(UserTestSupport.JsonResponse("{}", HttpStatusCode.Forbidden));
        var model = UserTestSupport.CreatePageModel(handler);

        var result = await model.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.False(model.SignInRequired);
        Assert.NotNull(model.Error);
        Assert.NotEmpty(model.Error);
    }

    [Fact]
    public async Task InvalidCalorieGoalDoesNotSubmitUpdate()
    {
        var handler = new UserRecordingHandler(UserTestSupport.JsonResponse("{\"calorieGoal\":2000}"));
        var model = UserTestSupport.CreatePageModel(handler);
        model.CalorieGoal = 0;

        var result = await model.OnPostUpdateCalorieGoalAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Single(handler.Requests);
        Assert.Equal("GET", handler.Requests[0].Method);
        Assert.Contains(model.ModelState, error => error.Key == nameof(model.CalorieGoal));
    }

    [Fact]
    public async Task ValidCalorieGoalUsesApiAndRedirectsAfterSaving()
    {
        var handler = new UserRecordingHandler(UserTestSupport.JsonResponse("{\"calorieGoal\":2200}"));
        var model = UserTestSupport.CreatePageModel(handler);
        model.CalorieGoal = 2200;

        var result = Assert.IsType<RedirectToPageResult>(
            await model.OnPostUpdateCalorieGoalAsync(CancellationToken.None));

        Assert.Null(result.PageName);
        Assert.Equal("PUT", Assert.Single(handler.Requests).Method);
        Assert.Contains("2200", model.Success);
    }

    [Fact]
    public async Task ImageHandlerUsesAuthenticatedMeEndpointAndDisablesCaching()
    {
        var image = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent([0x89, 0x50, 0x4e, 0x47])
        };
        image.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
        var handler = new UserRecordingHandler(image);
        var model = UserTestSupport.CreatePageModel(handler);

        var result = Assert.IsType<FileContentResult>(await model.OnGetProfilePictureAsync(CancellationToken.None));

        Assert.Equal("image/png", result.ContentType);
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4e, 0x47 }, result.FileContents);
        Assert.Equal("private, no-store, no-cache, max-age=0", model.Response.Headers.CacheControl);
        Assert.Equal("no-cache", model.Response.Headers.Pragma);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("GET", request.Method);
        Assert.Equal("http://users.test/api/users/me/profile-picture", request.Uri);
        Assert.Equal("Bearer test-token", request.Authorization);
    }

    [Fact]
    public async Task MissingPictureReturnsNotFoundWithNoStoreHeaders()
    {
        var handler = new UserRecordingHandler(
            UserTestSupport.JsonResponse("{}", HttpStatusCode.NotFound));
        var model = UserTestSupport.CreatePageModel(handler);

        Assert.IsType<NotFoundResult>(await model.OnGetProfilePictureAsync(CancellationToken.None));

        Assert.Equal("private, no-store, no-cache, max-age=0", model.Response.Headers.CacheControl);
    }

    [Fact]
    public async Task InvalidPictureUploadIsRejectedBeforeApiUpload()
    {
        var handler = new UserRecordingHandler(UserTestSupport.JsonResponse("{\"calorieGoal\":2000}"));
        var model = UserTestSupport.CreatePageModel(handler);
        model.ProfilePictureFile = CreateFile("image/gif", "picture.gif");

        var result = await model.OnPostUploadProfilePictureAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Single(handler.Requests);
        Assert.Equal("GET", handler.Requests[0].Method);
        Assert.Contains(model.ModelState, error => error.Key == nameof(model.ProfilePictureFile));
    }

    [Fact]
    public async Task BackendUploadValidationIsShownAndDependencyFailureDoesNotChallenge()
    {
        var invalidUploadHandler = new UserRecordingHandler(
            UserTestSupport.JsonResponse("{\"error\":\"The content is not a complete, supported profile image.\"}", HttpStatusCode.BadRequest),
            UserTestSupport.JsonResponse("{\"calorieGoal\":2000}"));
        var invalidUploadModel = UserTestSupport.CreatePageModel(invalidUploadHandler);
        invalidUploadModel.ProfilePictureFile = CreateFile("image/png", "picture.png");

        var uploadResult = await invalidUploadModel.OnPostUploadProfilePictureAsync(CancellationToken.None);

        Assert.IsType<PageResult>(uploadResult);
        Assert.Contains("complete, supported", invalidUploadModel.Error);
        Assert.Equal("PUT", invalidUploadHandler.Requests[0].Method);

        var dependencyModel = UserTestSupport.CreatePageModel(
            new ThrowingUserHandler(new HttpRequestException("connection refused")));
        var dependencyResult = await dependencyModel.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(dependencyResult);
        Assert.False(dependencyModel.SignInRequired);
        Assert.Contains("unavailable", dependencyModel.Error, StringComparison.OrdinalIgnoreCase);
    }

    private static IFormFile CreateFile(string contentType, string fileName)
    {
        var content = new MemoryStream(Encoding.UTF8.GetBytes("not-a-real-image"));
        var file = new FormFile(content, 0, content.Length, "ProfilePictureFile", fileName)
        {
            Headers = new HeaderDictionary()
        };
        file.Headers.ContentType = contentType;
        return file;
    }
}
