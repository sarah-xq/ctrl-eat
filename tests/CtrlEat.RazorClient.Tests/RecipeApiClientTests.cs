using System.Net;
using CtrlEat.RazorClient.Models;
using CtrlEat.RazorClient.Services;
using Xunit;

namespace CtrlEat.RazorClient.Tests;

public sealed class RecipeApiClientTests
{
    [Fact]
    public async Task SearchEncodesQueryAndDeserializesRecipeResponse()
    {
        var handler = new RecordingHandler(new RecordedResponse($"[{RecipeJson}]"));
        var client = RecipeTestSupport.CreateRecipeClient(handler);

        var recipes = await client.SearchAsync("Tomato & rice", null, CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("GET", request.Method);
        Assert.Equal("http://recipes.test/api/Recipes?name=Tomato%20%26%20rice&author=", request.Uri);
        Assert.Equal("Bearer test-token", request.Authorization);
        var recipe = Assert.Single(recipes);
        Assert.Equal(11, recipe.Id);
        Assert.Equal("Tomato soup", recipe.Name);
        Assert.Equal("A. Cook", recipe.Author);
        Assert.Equal(123.5m, recipe.TotalCalories);
        var ingredient = Assert.Single(recipe.Ingredients);
        Assert.Equal(1, ingredient.IngredientId);
        Assert.Equal("Tomato", ingredient.IngredientName);
        Assert.Equal(2m, ingredient.Quantity);
        Assert.Equal("cups", ingredient.Unit);
        Assert.True(ingredient.IngredientAvailable);
    }

    [Fact]
    public async Task AuthorSearchUsesExpectedQueryParameter()
    {
        var handler = new RecordingHandler(new RecordedResponse("[]"));
        var client = RecipeTestSupport.CreateRecipeClient(handler);

        await client.SearchAsync(null, "A. Cook & Co", CancellationToken.None);

        Assert.Equal("http://recipes.test/api/Recipes?name=&author=A.%20Cook%20%26%20Co", Assert.Single(handler.Requests).Uri);
    }

    [Fact]
    public async Task CreateUpdateAndDeleteUseExpectedRoutesAndSerializeWholeIngredientCollection()
    {
        var handler = new RecordingHandler(new RecordedResponse(RecipeJson));
        var client = RecipeTestSupport.CreateRecipeClient(handler);
        var request = new RecipeRequest
        {
            Name = "Tomato soup",
            Author = "A. Cook",
            TotalTimeMinutes = 30,
            CookTimeMinutes = 20,
            Description = "Simple soup",
            Ingredients =
            [
                new RecipeIngredientRequest { IngredientId = 1, Quantity = 2m, Unit = "cups" },
                new RecipeIngredientRequest { IngredientId = 2, Quantity = 0.5m, Unit = "teaspoon" }
            ]
        };

        await client.CreateAsync(request, CancellationToken.None);
        await client.UpdateAsync(11, request, CancellationToken.None);
        await client.DeleteAsync(11, CancellationToken.None);

        Assert.Collection(handler.Requests,
            create =>
            {
                Assert.Equal("POST", create.Method);
                Assert.Equal("http://recipes.test/api/Recipes", create.Uri);
                Assert.Contains("\"totalTimeMinutes\":30", create.Body);
                Assert.Contains("\"cookTimeMinutes\":20", create.Body);
                Assert.Contains("\"ingredients\":[{\"ingredientId\":1,\"quantity\":2,\"unit\":\"cups\"},{\"ingredientId\":2,\"quantity\":0.5,\"unit\":\"teaspoon\"}]", create.Body);
            },
            update =>
            {
                Assert.Equal("PUT", update.Method);
                Assert.Equal("http://recipes.test/api/Recipes/11", update.Uri);
                Assert.Contains("\"ingredientId\":2", update.Body);
            },
            delete =>
            {
                Assert.Equal("DELETE", delete.Method);
                Assert.Equal("http://recipes.test/api/Recipes/11", delete.Uri);
                Assert.Null(delete.Body);
            });
        Assert.All(handler.Requests, sent => Assert.Equal("Bearer test-token", sent.Authorization));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "no longer authorized")]
    [InlineData(HttpStatusCode.Forbidden, "not allowed")]
    [InlineData(HttpStatusCode.NotFound, "not found")]
    public async Task AuthenticationAndNotFoundFailuresAreReadable(HttpStatusCode status, string message)
    {
        var client = RecipeTestSupport.CreateRecipeClient(new RecordingHandler(new RecordedResponse("{}", status)));

        var exception = await Assert.ThrowsAsync<RecipeApiException>(() => client.GetAsync(11, CancellationToken.None));

        Assert.Equal((int)status, exception.StatusCode);
        Assert.Contains(message, exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MissingIngredientValidationIsDistinctFromOtherValidation()
    {
        var client = RecipeTestSupport.CreateRecipeClient(new RecordingHandler(new RecordedResponse(
            "{\"error\":\"Referenced ingredient was not found\"}", HttpStatusCode.BadRequest)));

        var exception = await Assert.ThrowsAsync<RecipeApiException>(() => client.CreateAsync(new RecipeRequest(), CancellationToken.None));

        Assert.Equal(400, exception.StatusCode);
        Assert.Contains("missing", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("replace", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway, "Ingredient service authentication failed", "authentication failed")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "Ingredient service is unavailable", "Ingredient service is unavailable")]
    public async Task IngredientDependencyFailuresAreShownClearly(HttpStatusCode status, string error, string expected)
    {
        var client = RecipeTestSupport.CreateRecipeClient(new RecordingHandler(new RecordedResponse(
            System.Text.Json.JsonSerializer.Serialize(new { error }), status)));

        var exception = await Assert.ThrowsAsync<RecipeApiException>(() => client.GetAsync(11, CancellationToken.None));

        Assert.Equal((int)status, exception.StatusCode);
        Assert.Contains(expected, exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    private const string RecipeJson = "{\"id\":11,\"name\":\"Tomato soup\",\"author\":\"A. Cook\",\"totalTimeMinutes\":30,\"cookTimeMinutes\":20,\"description\":\"Simple soup\",\"totalCalories\":123.5,\"ingredients\":[{\"ingredientId\":1,\"ingredientName\":\"Tomato\",\"foodGroup\":\"Vegetable\",\"quantity\":2,\"unit\":\"cups\",\"caloriesPerUnit\":61.75,\"ingredientAvailable\":true}],\"createdAt\":\"2026-03-01T00:00:00Z\"}";
}