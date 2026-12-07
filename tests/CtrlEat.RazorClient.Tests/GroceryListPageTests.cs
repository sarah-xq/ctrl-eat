using CtrlEat.RazorClient.Models;
using CtrlEat.RazorClient.Pages.GroceryLists;
using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using System.Net;

namespace CtrlEat.RazorClient.Tests;

public sealed class GroceryListPageTests
{
    [Fact]
    public async Task CreateRejectsMissingDateAndNonpositiveIngredientIdsWithoutCallingApi()
    {
        var model = CreateModel(new RecordingHandler(new RecordedResponse("[]")));
        model.Input = new GroceryListRequest { IngredientIds = [0] };

        var result = await model.OnPostAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.False(model.ModelState.IsValid);
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.Date");
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.IngredientIds");
    }

    [Fact]
    public async Task CreateLoadsHumanReadableIngredientChoices()
    {
        var ingredients = new RecordingHandler(new RecordedResponse(IngredientListJson));
        var model = CreateModel(ingredients);

        await model.OnGetAsync(CancellationToken.None);

        Assert.Equal(new[] { "Apple", "Tomato" }, model.AvailableIngredients.Select(ingredient => ingredient.Name));
        Assert.Equal("Bearer test-token", Assert.Single(ingredients.Requests).Authorization);
    }

    [Fact]
    public async Task EditKeepsSavedIngredientNameAndSelectionWhenIngredientLookupFails()
    {
        var list = new RecordingHandler(new RecordedResponse(GroceryListJson));
        var ingredients = new RecordingHandler(new RecordedResponse("{\"title\":\"Unavailable\"}", HttpStatusCode.ServiceUnavailable));
        var model = new EditModel(
            RecipeTestSupport.CreateGroceryListClient(list),
            RecipeTestSupport.CreateIngredientClient(ingredients)) { Id = 4 };

        await model.OnGetAsync(CancellationToken.None);

        Assert.Equal(new[] { 7 }, model.Input.IngredientIds);
        var option = Assert.Single(model.AvailableIngredients);
        Assert.Equal(7, option.Id);
        Assert.Equal("Apple", option.Name);
        Assert.NotNull(model.IngredientOptionsError);
    }

    [Fact]
    public async Task CreateRejectsIngredientIdsOutsideTheLoadedCatalog()
    {
        var model = CreateModel(new RecordingHandler(new RecordedResponse(IngredientListJson)));
        model.Input = new GroceryListRequest
        {
            Date = new DateTime(2026, 3, 5),
            IngredientIds = [99]
        };

        var result = await model.OnPostAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.IngredientIds");
    }

    private static CreateModel CreateModel(HttpMessageHandler ingredientHandler) =>
        new(CreateApiClient(), RecipeTestSupport.CreateIngredientClient(ingredientHandler));

    private static GroceryListApiClient CreateApiClient() =>
        new(new ThrowingFactory(), new HttpContextAccessor { HttpContext = new DefaultHttpContext() });

    private sealed class ThrowingFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => throw new InvalidOperationException("HTTP should not be called for invalid form data.");
    }

    private const string IngredientListJson = "[{\"id\":2,\"name\":\"Tomato\",\"foodGroup\":\"Vegetable\"},{\"id\":7,\"name\":\"Apple\",\"foodGroup\":\"Fruit\"}]";
    private const string GroceryListJson = "{\"id\":4,\"date\":\"2026-03-04T00:00:00\",\"ingredients\":[{\"id\":7,\"name\":\"Apple\",\"foodGroup\":\"Fruit\",\"calories\":95}]}";
}
