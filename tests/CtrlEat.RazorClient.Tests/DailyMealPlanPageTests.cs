using System.Net;
using CtrlEat.RazorClient.Models;
using CtrlEat.RazorClient.Pages.MealPlans;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CtrlEat.RazorClient.Tests;

public sealed class DailyMealPlanPageTests
{
    [Fact]
    public async Task IndexListsDateFilteredPlansAndDisplaysApiCalculatedCalories()
    {
        var handler = new RecordingHandler(new RecordedResponse($"[{DailyMealPlanJson}]"));
        var model = new IndexModel(DailyMealPlanTestSupport.CreateClient(handler))
        {
            Date = new DateOnly(2026, 3, 5)
        };

        var result = await model.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("GET", request.Method);
        Assert.Equal("http://mealplans.test/api/daily-meal-plans?date=2026-03-05", request.Uri);
        Assert.Equal(425.5m, Assert.Single(model.Plans).TotalCalories);
    }

    [Fact]
    public async Task CreateSubmitsRecipeAssociationsAndSnackAndRedirectsToList()
    {
        var handler = new RecordingHandler(new RecordedResponse(DailyMealPlanJson));
        var model = new EditModel(DailyMealPlanTestSupport.CreateClient(handler))
        {
            Input = new EditorInput
            {
                Date = new DateOnly(2026, 3, 5),
                BreakfastRecipeId = 1,
                LunchRecipeId = 2,
                DinnerRecipeId = 3,
                Snacks = [new EditorSnackInput { ItemId = 4, Quantity = 1.25m, Unit = " cups " }]
            }
        };

        var result = Assert.IsType<RedirectToPageResult>(await model.OnPostAsync(CancellationToken.None));

        Assert.Equal("/MealPlans/Index", result.PageName);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("POST", request.Method);
        Assert.Equal("Bearer test-token", request.Authorization);
        Assert.Contains("\"breakfastRecipeId\":1", request.Body);
        Assert.Contains("\"lunchRecipeId\":2", request.Body);
        Assert.Contains("\"dinnerRecipeId\":3", request.Body);
        Assert.Contains("\"unit\":\"cups\"", request.Body);
        Assert.DoesNotContain("totalCalories", request.Body);
    }

    [Fact]
    public async Task EditLoadsExistingPlanAndSubmitsUpdate()
    {
        var handler = new RecordingHandler(
            new RecordedResponse(DailyMealPlanJson),
            new RecordedResponse(DailyMealPlanJson));
        var model = new EditModel(DailyMealPlanTestSupport.CreateClient(handler)) { Id = 9 };

        Assert.IsType<PageResult>(await model.OnGetAsync(CancellationToken.None));
        Assert.Equal(1, model.Input.BreakfastRecipeId);
        Assert.Equal("cups", Assert.Single(model.Input.Snacks).Unit);
        var result = Assert.IsType<RedirectToPageResult>(await model.OnPostAsync(CancellationToken.None));

        Assert.Equal("/MealPlans/Index", result.PageName);
        Assert.Collection(handler.Requests,
            get =>
            {
                Assert.Equal("GET", get.Method);
                Assert.Equal("http://mealplans.test/api/daily-meal-plans/9", get.Uri);
            },
            update =>
            {
                Assert.Equal("PUT", update.Method);
                Assert.Equal("http://mealplans.test/api/daily-meal-plans/9", update.Uri);
            });
    }

    [Fact]
    public async Task DeleteSubmitsPostActionAndReturnsToFilteredList()
    {
        var handler = new RecordingHandler(new RecordedResponse("{}", HttpStatusCode.NoContent));
        var model = new IndexModel(DailyMealPlanTestSupport.CreateClient(handler))
        {
            Date = new DateOnly(2026, 3, 5)
        };

        var result = Assert.IsType<RedirectToPageResult>(await model.OnPostDeleteAsync(9, CancellationToken.None));

        Assert.Null(result.PageName);
        Assert.Equal("2026-03-05", result.RouteValues!["date"]);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("DELETE", request.Method);
        Assert.Equal("http://mealplans.test/api/daily-meal-plans/9", request.Uri);
    }

    [Fact]
    public async Task InvalidDateAndSnackQuantityReturnFieldErrorsWithoutCallingApi()
    {
        var handler = new RecordingHandler(new RecordedResponse(DailyMealPlanJson));
        var model = new EditModel(DailyMealPlanTestSupport.CreateClient(handler))
        {
            Input = new EditorInput
            {
                Snacks = [new EditorSnackInput { ItemId = 4, Quantity = 0, Unit = "cups" }]
            }
        };

        var result = await model.OnPostAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Empty(handler.Requests);
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.Date");
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.Snacks[0].Quantity");
    }

    [Fact]
    public async Task UnauthorizedListShowsSessionErrorWithoutRechallenging()
    {
        var handler = new RecordingHandler(new RecordedResponse("{}", HttpStatusCode.Unauthorized));
        var model = new IndexModel(DailyMealPlanTestSupport.CreateClient(handler));

        var result = await model.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Contains("Sign in again", model.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task UnauthorizedDeleteDoesNotRetryListOrChallenge()
    {
        var handler = new RecordingHandler(new RecordedResponse("{}", HttpStatusCode.Unauthorized));
        var model = new IndexModel(DailyMealPlanTestSupport.CreateClient(handler));

        var result = await model.OnPostDeleteAsync(9, CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Contains("Sign in again", model.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task UnauthorizedEditDisplaysSessionErrorWithoutChallenge()
    {
        var handler = new RecordingHandler(new RecordedResponse("{}", HttpStatusCode.Unauthorized));
        var model = new EditModel(DailyMealPlanTestSupport.CreateClient(handler)) { Id = 9 };

        var result = await model.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Contains("Sign in again", model.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task ForbiddenListShowsPermissionMessage()
    {
        var handler = new RecordingHandler(new RecordedResponse("{}", HttpStatusCode.Forbidden));
        var model = new IndexModel(DailyMealPlanTestSupport.CreateClient(handler));

        var result = await model.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Contains("permission", model.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ApiUnitValidationFailurePreservesFormAndDisplaysFieldError()
    {
        var handler = new RecordingHandler(new RecordedResponse(
            "{\"error\":\"Unit is invalid.\",\"field\":\"Snacks[0].Unit\"}", HttpStatusCode.BadRequest));
        var model = new EditModel(DailyMealPlanTestSupport.CreateClient(handler))
        {
            Input = new EditorInput
            {
                Date = new DateOnly(2026, 3, 5),
                Snacks = [new EditorSnackInput { ItemId = 4, Quantity = 1, Unit = "scoops" }]
            }
        };

        var result = await model.OnPostAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Equal("scoops", Assert.Single(model.Input.Snacks).Unit);
        Assert.Contains("Snacks[0].Unit", model.Error);
        Assert.Contains(model.ModelState, entry => entry.Key == string.Empty);
    }

    [Fact]
    public async Task DependencyUnavailableIsShownWithoutLeakingTransportDetails()
    {
        var handler = new ThrowingHandler(new HttpRequestException("private upstream address"));
        var model = new IndexModel(DailyMealPlanTestSupport.CreateClient(handler));

        var result = await model.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Contains("unavailable", model.Error, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("private upstream address", model.Error);
    }

    private sealed class ThrowingHandler(Exception exception) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(exception);
    }

    private const string DailyMealPlanJson = "{\"id\":9,\"date\":\"2026-03-05\",\"breakfastRecipeId\":1,\"lunchRecipeId\":2,\"dinnerRecipeId\":3,\"snacks\":[{\"id\":7,\"isRecipe\":false,\"itemId\":4,\"name\":\"Apple\",\"quantity\":1.25,\"unit\":\"cups\",\"calories\":78.5}],\"totalCalories\":425.5,\"createdAt\":\"2026-03-05T00:00:00Z\",\"updatedAt\":\"2026-03-05T00:00:00Z\"}";
}