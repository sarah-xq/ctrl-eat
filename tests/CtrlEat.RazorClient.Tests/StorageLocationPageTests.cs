using CtrlEat.RazorClient.Models;
using CtrlEat.RazorClient.Pages.StorageLocations;
using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CtrlEat.RazorClient.Tests;

public sealed class StorageLocationPageTests
{
    [Fact]
    public void SearchPropertiesAcceptGetQueryValues()
    {
        var name = typeof(IndexModel).GetProperty(nameof(IndexModel.Name))!;
        var type = typeof(IndexModel).GetProperty(nameof(IndexModel.Type))!;

        Assert.True(name.GetCustomAttributes(typeof(BindPropertyAttribute), true).Cast<BindPropertyAttribute>().Single().SupportsGet);
        Assert.True(type.GetCustomAttributes(typeof(BindPropertyAttribute), true).Cast<BindPropertyAttribute>().Single().SupportsGet);
    }

    [Fact]
    public async Task CreateValidationRejectsMissingNamesAndReversedTemperatures()
    {
        var model = CreateModel(new RecordingHandler(new RecordedResponse("[]")));
        model.Input = new StorageLocationRequest { MinimumTemperature = 10, MaximumTemperature = 1 };

        var result = await model.OnPostAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.False(model.ModelState.IsValid);
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.Name");
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.Type");
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.MinimumTemperature");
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
        var location = new RecordingHandler(new RecordedResponse(StorageLocationJson));
        var ingredients = new RecordingHandler(new RecordedResponse("{\"title\":\"Unavailable\"}", System.Net.HttpStatusCode.ServiceUnavailable));
        var model = new EditModel(
            RecipeTestSupport.CreateStorageLocationClient(location),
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
        model.Input = new StorageLocationRequest
        {
            Name = "Pantry",
            Type = "Room",
            IngredientIds = [99]
        };

        var result = await model.OnPostAsync(CancellationToken.None);

        Assert.IsType<PageResult>(result);
        Assert.Contains(model.ModelState, entry => entry.Key == "Input.IngredientIds");
    }

    private static CreateModel CreateModel(HttpMessageHandler ingredientHandler) =>
        new(CreateApiClient(), RecipeTestSupport.CreateIngredientClient(ingredientHandler));

    private static StorageLocationApiClient CreateApiClient() =>
        new(new ThrowingFactory(), new HttpContextAccessor { HttpContext = new DefaultHttpContext() });

    private sealed class ThrowingFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => throw new InvalidOperationException("HTTP should not be called for invalid form data.");
    }

    private const string IngredientListJson = "[{\"id\":2,\"name\":\"Tomato\",\"foodGroup\":\"Vegetable\"},{\"id\":7,\"name\":\"Apple\",\"foodGroup\":\"Fruit\"}]";
    private const string StorageLocationJson = "{\"id\":4,\"name\":\"Pantry\",\"type\":\"Room\",\"minimumTemperature\":1,\"maximumTemperature\":20,\"ingredients\":[{\"id\":7,\"name\":\"Apple\",\"foodGroup\":\"Fruit\",\"calories\":95}]}";
}