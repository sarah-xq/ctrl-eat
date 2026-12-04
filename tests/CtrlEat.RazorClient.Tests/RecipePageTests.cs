using System.Net;
using CtrlEat.RazorClient.Pages.Recipes;
using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CtrlEat.RazorClient.Tests;

public sealed class RecipePageTests
{
    [Theory]
    [InlineData("name", "Tomato soup", "name=Tomato%20soup&author=")]
    [InlineData("author", "A. Cook & Co", "name=&author=A.%20Cook%20%26%20Co")]
    public async Task SearchUsesOnlySelectedNameOrAuthorFilter(string searchBy, string term, string expectedQuery)
    {
        var recipeHandler = new RecordingHandler(new RecordedResponse("[]"));
        var model = new IndexModel(RecipeTestSupport.CreateRecipeClient(recipeHandler)) { SearchBy = searchBy, SearchTerm = term };

        await model.OnGetAsync(CancellationToken.None);

        Assert.Equal($"http://recipes.test/api/Recipes?{expectedQuery}", Assert.Single(recipeHandler.Requests).Uri);
        Assert.Null(model.ErrorMessage);
    }

    [Fact]
    public async Task CreateSubmitsAllSelectedIngredientRowsAndRedirectsToDetails()
    {
        var recipeHandler = new RecordingHandler(new RecordedResponse(RecipeJson));
        var model = CreateModel(recipeHandler, new RecordingHandler(new RecordedResponse(IngredientListJson)));
        model.Input = new RecipeEditorInput
        {
            Name = "Tomato soup",
            Author = "A. Cook",
            TotalTimeMinutes = 30,
            CookTimeMinutes = 20,
            Description = "Simple soup",
            Ingredients =
            [
                new RecipeIngredientEditorInput { IngredientId = 1, Quantity = 2m, Unit = "cups" },
                new RecipeIngredientEditorInput { IngredientId = 2, Quantity = 0.5m, Unit = "teaspoon" }
            ]
        };

        var result = Assert.IsType<RedirectToPageResult>(await model.OnPostAsync(CancellationToken.None));

        Assert.Equal("Details", result.PageName);
        Assert.Equal(11, result.RouteValues!["id"]);
        var request = Assert.Single(recipeHandler.Requests);
        Assert.Equal("POST", request.Method);
        Assert.Contains("\"ingredients\":[{\"ingredientId\":1,\"quantity\":2,\"unit\":\"cups\"},{\"ingredientId\":2,\"quantity\":0.5,\"unit\":\"teaspoon\"}]", request.Body);
        Assert.DoesNotContain("totalCalories", request.Body);
        Assert.Equal("Bearer test-token", request.Authorization);
    }

    [Fact]
    public async Task InvalidFormIsReturnedWithFieldErrorsWithoutSubmittingRecipe()
    {
        var recipeHandler = new RecordingHandler(new RecordedResponse(RecipeJson));
        var model = CreateModel(recipeHandler, new RecordingHandler(new RecordedResponse(IngredientListJson)));
        model.Input = new RecipeEditorInput
        {
            Name = " ",
            TotalTimeMinutes = 0,
            CookTimeMinutes = 3,
            Ingredients = [new RecipeIngredientEditorInput { IngredientId = 1, Quantity = 0, Unit = " " }]
        };

        var result = await model.OnPostAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Empty(recipeHandler.Requests);
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.Name");
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.TotalTimeMinutes");
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.CookTimeMinutes");
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.Ingredients[0].Quantity");
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.Ingredients[0].Unit");
    }

    [Fact]
    public async Task RecipeApiFailurePreservesSubmittedFieldsAndIngredientRows()
    {
        var recipeHandler = new RecordingHandler(new RecordedResponse("{\"error\":\"Not permitted\"}", HttpStatusCode.Forbidden));
        var model = CreateModel(recipeHandler, new RecordingHandler(new RecordedResponse(IngredientListJson)));
        model.Input = new RecipeEditorInput
        {
            Name = "Soup draft",
            Author = "Test cook",
            TotalTimeMinutes = 25,
            CookTimeMinutes = 10,
            Description = "Keep this text",
            Ingredients = [new RecipeIngredientEditorInput { IngredientId = 2, Quantity = 1.25m, Unit = "cups" }]
        };

        var result = await model.OnPostAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Equal("Soup draft", model.Input.Name);
        Assert.Equal("Test cook", model.Input.Author);
        Assert.Equal("Keep this text", model.Input.Description);
        var row = Assert.Single(model.Input.Ingredients);
        Assert.Equal(2, row.IngredientId);
        Assert.Equal(1.25m, row.Quantity);
        Assert.Equal("cups", row.Unit);
        Assert.Contains("not allowed", model.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MissingIngredientIsMarkedAndCanBeRemovedBeforeSaving()
    {
        var recipeHandler = new RecordingHandler(
            new RecordedResponse(RecipeWithMissingIngredientJson),
            new RecordedResponse(RecipeJson));
        var ingredientHandler = new RecordingHandler(new RecordedResponse(IngredientListJson));
        var model = new EditModel(RecipeTestSupport.CreateRecipeClient(recipeHandler), RecipeTestSupport.CreateIngredientClient(ingredientHandler)) { Id = 12 };

        await model.OnGetAsync(CancellationToken.None);

        Assert.Contains(9, model.MissingIngredientIds);
        Assert.Equal(2, model.Input.Ingredients.Count);
        model.Input.Ingredients.RemoveAll(ingredient => ingredient.IngredientId == 9);

        var result = Assert.IsType<RedirectToPageResult>(await model.OnPostAsync(CancellationToken.None));

        Assert.Equal("Details", result.PageName);
        var update = Assert.Single(recipeHandler.Requests.Skip(1));
        Assert.Equal("PUT", update.Method);
        Assert.Contains("\"ingredientId\":1", update.Body);
        Assert.DoesNotContain("\"ingredientId\":9", update.Body);
    }

    [Fact]
    public async Task IngredientApiFailureIsShownAsTemporaryAndDoesNotMarkIngredientDeleted()
    {
        var recipeHandler = new RecordingHandler(new RecordedResponse(RecipeJson));
        var ingredientHandler = new RecordingHandler(new RecordedResponse(
            "{\"error\":\"The Ingredient API is unavailable. Try again later.\"}", HttpStatusCode.ServiceUnavailable));
        var model = new EditModel(RecipeTestSupport.CreateRecipeClient(recipeHandler), RecipeTestSupport.CreateIngredientClient(ingredientHandler)) { Id = 11 };

        await model.OnGetAsync(CancellationToken.None);

        Assert.Contains("temporarily unavailable", model.IngredientOptionsError, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(1, model.MissingIngredientIds);
        Assert.True(model.Loaded);
    }

    [Fact]
    public async Task NewlyMissingIngredientIsRejectedWithReplaceGuidance()
    {
        var recipeHandler = new RecordingHandler(new RecordedResponse(RecipeJson));
        var model = CreateModel(recipeHandler, new RecordingHandler(new RecordedResponse(IngredientListJson)));
        model.Input = new RecipeEditorInput
        {
            Name = "Soup",
            TotalTimeMinutes = 30,
            Ingredients = [new RecipeIngredientEditorInput { IngredientId = 99, Quantity = 1, Unit = "cup" }]
        };

        var result = await model.OnPostAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Contains(99, model.MissingIngredientIds);
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.Ingredients[0].IngredientId");
        Assert.Empty(recipeHandler.Requests);
    }

    private static CreateModel CreateModel(RecordingHandler recipeHandler, RecordingHandler ingredientHandler) =>
        new(RecipeTestSupport.CreateRecipeClient(recipeHandler), RecipeTestSupport.CreateIngredientClient(ingredientHandler));

    private const string IngredientListJson = "[{\"id\":1,\"name\":\"Tomato\",\"foodGroup\":\"Vegetable\",\"calories\":61.75,\"createdAt\":\"2026-03-01T00:00:00Z\"},{\"id\":2,\"name\":\"Rice\",\"foodGroup\":\"Grain\",\"calories\":100,\"createdAt\":\"2026-03-01T00:00:00Z\"}]";
    private const string RecipeJson = "{\"id\":11,\"name\":\"Tomato soup\",\"author\":\"A. Cook\",\"totalTimeMinutes\":30,\"cookTimeMinutes\":20,\"description\":\"Simple soup\",\"totalCalories\":123.5,\"ingredients\":[{\"ingredientId\":1,\"ingredientName\":\"Tomato\",\"foodGroup\":\"Vegetable\",\"quantity\":2,\"unit\":\"cups\",\"caloriesPerUnit\":61.75,\"ingredientAvailable\":true}],\"createdAt\":\"2026-03-01T00:00:00Z\"}";
    private const string RecipeWithMissingIngredientJson = "{\"id\":12,\"name\":\"Soup\",\"totalTimeMinutes\":30,\"cookTimeMinutes\":20,\"description\":\"\",\"totalCalories\":100,\"ingredients\":[{\"ingredientId\":9,\"ingredientName\":\"\",\"foodGroup\":\"\",\"quantity\":1,\"unit\":\"cup\",\"caloriesPerUnit\":50,\"ingredientAvailable\":false},{\"ingredientId\":1,\"ingredientName\":\"Tomato\",\"foodGroup\":\"Vegetable\",\"quantity\":1,\"unit\":\"cup\",\"caloriesPerUnit\":50,\"ingredientAvailable\":true}],\"createdAt\":\"2026-03-01T00:00:00Z\"}";
}