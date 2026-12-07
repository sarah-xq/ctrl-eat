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
        var recipeHandler = new RecordingHandler(new RecordedResponse(DailyMealPlanTestSupport.RecipeListJson));
        var model = CreateIndexModel(handler, recipeHandler);
        model.Date = new DateOnly(2026, 3, 5);

        var result = await model.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("GET", request.Method);
        Assert.Equal("http://mealplans.test/api/daily-meal-plans?date=2026-03-05", request.Uri);
        Assert.Equal(425.5m, Assert.Single(model.Plans).TotalCalories);
        var recipeRequest = Assert.Single(recipeHandler.Requests);
        Assert.Equal("Bearer test-token", recipeRequest.Authorization);
        Assert.Equal("http://recipes.test/api/Recipes?name=&author=", recipeRequest.Uri);
        Assert.Equal("Breakfast recipe", model.GetRecipeName(1));
        Assert.Equal("2", IndexModel.FormatSnackQuantity(2.00m));
        Assert.Equal("1.25", IndexModel.FormatSnackQuantity(1.25m));
    }

    [Fact]
    public async Task IndexShowsNotSelectedForOptionalMealsAndUnavailableForDeletedRecipes()
    {
        var planJson = DailyMealPlanJson.Replace("\"breakfastRecipeId\":1", "\"breakfastRecipeId\":null")
            .Replace("\"lunchRecipeId\":2", "\"lunchRecipeId\":99");
        var model = CreateIndexModel(
            new RecordingHandler(new RecordedResponse($"[{planJson}]")),
            new RecordingHandler(new RecordedResponse(DailyMealPlanTestSupport.RecipeListJson)));

        await model.OnGetAsync(CancellationToken.None);

        Assert.Equal("Not selected", model.GetRecipeName(Assert.Single(model.Plans).BreakfastRecipeId));
        Assert.Equal("Unavailable recipe", model.GetRecipeName(99));
    }

    [Fact]
    public async Task IndexPreservesPlansAndCaloriesWhenRecipeCatalogIsUnavailable()
    {
        var model = CreateIndexModel(
            new RecordingHandler(new RecordedResponse($"[{DailyMealPlanJson}]")),
            new RecordingHandler(new RecordedResponse("{}", HttpStatusCode.ServiceUnavailable)));

        var result = await model.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Equal(425.5m, Assert.Single(model.Plans).TotalCalories);
        Assert.NotNull(model.RecipeOptionsError);
        Assert.Equal("Unavailable recipe", model.GetRecipeName(1));
    }

    [Fact]
    public async Task CreateSubmitsRecipeAssociationsAndSnackAndRedirectsToList()
    {
        var handler = new RecordingHandler(new RecordedResponse(DailyMealPlanJson));
        var model = DailyMealPlanTestSupport.CreateEditModel(DailyMealPlanTestSupport.CreateClient(handler));
        model.Input = new EditorInput
        {
            Date = new DateOnly(2026, 3, 5),
            BreakfastRecipeId = 1,
            LunchRecipeId = 2,
            DinnerRecipeId = 3,
            Snacks =
            [
                new EditorSnackInput { ItemId = 4, Quantity = 1.25m, Unit = " cups " },
                new EditorSnackInput { IsRecipe = true, ItemId = 1, Quantity = 1, Unit = "serving" }
            ]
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
        Assert.Contains("\"isRecipe\":true,\"itemId\":1", request.Body);
        Assert.DoesNotContain("totalCalories", request.Body);
    }

    [Fact]
    public async Task EditLoadsExistingPlanAndSubmitsUpdate()
    {
        var handler = new RecordingHandler(
            new RecordedResponse(DailyMealPlanJson),
            new RecordedResponse(DailyMealPlanJson));
        var model = DailyMealPlanTestSupport.CreateEditModel(DailyMealPlanTestSupport.CreateClient(handler));
        model.Id = 9;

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
        var model = CreateIndexModel(handler, new RecordingHandler(new RecordedResponse(DailyMealPlanTestSupport.RecipeListJson)));
        model.Date = new DateOnly(2026, 3, 5);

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
        var model = DailyMealPlanTestSupport.CreateEditModel(DailyMealPlanTestSupport.CreateClient(handler));
        model.Input = new EditorInput
        {
            Snacks = [new EditorSnackInput { ItemId = 4, Quantity = 0, Unit = "cups" }]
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
        var model = CreateIndexModel(handler, new RecordingHandler(new RecordedResponse(DailyMealPlanTestSupport.RecipeListJson)));

        var result = await model.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Contains("Sign in again", model.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task UnauthorizedDeleteDoesNotRetryListOrChallenge()
    {
        var handler = new RecordingHandler(new RecordedResponse("{}", HttpStatusCode.Unauthorized));
        var model = CreateIndexModel(handler, new RecordingHandler(new RecordedResponse(DailyMealPlanTestSupport.RecipeListJson)));

        var result = await model.OnPostDeleteAsync(9, CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Contains("Sign in again", model.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task FailedEditLoadOffersRetryBeforeRenderingAnEditor()
    {
        var handler = new RecordingHandler(new RecordedResponse("{}", HttpStatusCode.ServiceUnavailable));
        var model = DailyMealPlanTestSupport.CreateEditModel(DailyMealPlanTestSupport.CreateClient(handler));
        model.Id = 9;

        Assert.IsType<PageResult>(await model.OnGetAsync(CancellationToken.None));
        Assert.True(model.LoadFailed);
        Assert.Equal("GET", Assert.Single(handler.Requests).Method);
    }

    [Fact]
    public async Task UnauthorizedEditDisplaysSessionErrorWithoutChallenge()
    {
        var handler = new RecordingHandler(new RecordedResponse("{}", HttpStatusCode.Unauthorized));
        var model = DailyMealPlanTestSupport.CreateEditModel(DailyMealPlanTestSupport.CreateClient(handler));
        model.Id = 9;

        var result = await model.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Contains("Sign in again", model.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task ForbiddenListShowsPermissionMessage()
    {
        var handler = new RecordingHandler(new RecordedResponse("{}", HttpStatusCode.Forbidden));
        var model = CreateIndexModel(handler, new RecordingHandler(new RecordedResponse(DailyMealPlanTestSupport.RecipeListJson)));

        var result = await model.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Contains("permission", model.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ApiUnitValidationFailurePreservesFormAndDisplaysFieldError()
    {
        var handler = new RecordingHandler(new RecordedResponse(
            "{\"error\":\"Unit is invalid.\",\"field\":\"Snacks[0].Unit\"}", HttpStatusCode.BadRequest));
        var model = DailyMealPlanTestSupport.CreateEditModel(DailyMealPlanTestSupport.CreateClient(handler));
        model.Input = new EditorInput
        {
            Date = new DateOnly(2026, 3, 5),
            Snacks = [new EditorSnackInput { ItemId = 4, Quantity = 1, Unit = "scoops" }]
        };

        var result = await model.OnPostAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Equal("scoops", Assert.Single(model.Input.Snacks).Unit);
        Assert.Contains("Snacks[0].Unit", model.Error);
        Assert.Contains(model.ModelState, entry => entry.Key == string.Empty);
    }

    [Fact]
    public async Task EditLoadsNamedSelectionsAndPreservesCurrentIds()
    {
        var handler = new RecordingHandler(new RecordedResponse(DailyMealPlanJson));
        var model = DailyMealPlanTestSupport.CreateEditModel(DailyMealPlanTestSupport.CreateClient(handler));
        model.Id = 9;

        await model.OnGetAsync(CancellationToken.None);

        Assert.Equal(new[] { "Apple" }, model.AvailableIngredients.Select(ingredient => ingredient.Name));
        Assert.Equal(new[] { "Breakfast recipe", "Dinner recipe", "Lunch recipe" }, model.AvailableRecipes.Select(recipe => recipe.Name));
        Assert.Equal(1, model.Input.BreakfastRecipeId);
        Assert.Equal(4, Assert.Single(model.Input.Snacks).ItemId);
    }

    [Fact]
    public async Task SnackRecipeMustComeFromRecipeChoicesRatherThanIngredientChoices()
    {
        var handler = new RecordingHandler(new RecordedResponse(DailyMealPlanJson));
        var model = DailyMealPlanTestSupport.CreateEditModel(DailyMealPlanTestSupport.CreateClient(handler));
        model.Input = new EditorInput
        {
            Date = new DateOnly(2026, 3, 5),
            Snacks = [new EditorSnackInput { IsRecipe = true, ItemId = 4, Quantity = 1 }]
        };

        var result = await model.OnPostAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.Snacks[0].ItemId");
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task EmptyCatalogsAllowOptionalMealsAndShowNoLookupError()
    {
        var handler = new RecordingHandler(new RecordedResponse(DailyMealPlanJson));
        var model = new EditModel(
            DailyMealPlanTestSupport.CreateClient(handler),
            RecipeTestSupport.CreateIngredientClient(new RecordingHandler(new RecordedResponse("[]"))),
            RecipeTestSupport.CreateRecipeClient(new RecordingHandler(new RecordedResponse("[]"))))
        {
            Input = new EditorInput { Date = new DateOnly(2026, 3, 5) }
        };

        var result = await model.OnPostAsync(CancellationToken.None);

        Assert.IsType<RedirectToPageResult>(result);
        Assert.Empty(model.AvailableRecipes);
        Assert.Empty(model.AvailableIngredients);
        Assert.Empty(model.ModelState);
    }

    [Fact]
    public async Task FailedCatalogRequestsAreShownWithoutRedirectingOrDiscardingFormValues()
    {
        var model = new EditModel(
            DailyMealPlanTestSupport.CreateClient(new RecordingHandler(new RecordedResponse(DailyMealPlanJson))),
            RecipeTestSupport.CreateIngredientClient(new RecordingHandler(new RecordedResponse("{}", HttpStatusCode.ServiceUnavailable))),
            RecipeTestSupport.CreateRecipeClient(new RecordingHandler(new RecordedResponse("{}", HttpStatusCode.Unauthorized))))
        {
            Input = new EditorInput
            {
                BreakfastRecipeId = 7,
                Snacks = [new EditorSnackInput { ItemId = 8, Quantity = 1 }]
            }
        };

        var result = await model.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.NotNull(model.RecipeOptionsError);
        Assert.NotNull(model.IngredientOptionsError);
        Assert.Equal(7, model.Input.BreakfastRecipeId);
        Assert.Equal(8, Assert.Single(model.Input.Snacks).ItemId);
    }

    [Fact]
    public async Task DependencyUnavailableIsShownWithoutLeakingTransportDetails()
    {
        var handler = new ThrowingHandler(new HttpRequestException("private upstream address"));
        var model = CreateIndexModel(handler, new RecordingHandler(new RecordedResponse(DailyMealPlanTestSupport.RecipeListJson)));

        var result = await model.OnGetAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Contains("unavailable", model.Error, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("private upstream address", model.Error);
    }

    private static IndexModel CreateIndexModel(HttpMessageHandler mealPlanHandler, HttpMessageHandler recipeHandler) =>
        new(DailyMealPlanTestSupport.CreateClient(mealPlanHandler), RecipeTestSupport.CreateRecipeClient(recipeHandler));

    private sealed class ThrowingHandler(Exception exception) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(exception);
    }

    private const string DailyMealPlanJson = "{\"id\":9,\"date\":\"2026-03-05\",\"breakfastRecipeId\":1,\"lunchRecipeId\":2,\"dinnerRecipeId\":3,\"snacks\":[{\"id\":7,\"isRecipe\":false,\"itemId\":4,\"name\":\"Apple\",\"quantity\":1.25,\"unit\":\"cups\",\"calories\":78.5}],\"totalCalories\":425.5,\"createdAt\":\"2026-03-05T00:00:00Z\",\"updatedAt\":\"2026-03-05T00:00:00Z\"}";
}