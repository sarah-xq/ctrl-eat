using RecipeEntity = Recipe.Domain.Entities.Recipe;
using RecipeIngredient = Recipe.Domain.Entities.RecipeIngredient;

namespace Recipe.UnitTests;

public sealed class RecipeTests
{
    [Fact]
    public void CreateTrimsNameAndAuthorAndCalculatesCaloriesFromQuantity()
    {
        var recipe = CreateRecipe();

        Assert.Equal("Rice bowl", recipe.Name);
        Assert.Equal("Chef", recipe.Author);
        Assert.Equal(250m, recipe.TotalCalories);
        Assert.Equal(2, recipe.RecipeIngredients.Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void CreateRejectsMissingName(string? name) =>
        Assert.Throws<ArgumentException>(() => RecipeEntity.Create(name, null, 20, 10, null, Ingredients()));

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1, 0)]
    [InlineData(20, -1)]
    [InlineData(10, 11)]
    public void CreateRejectsInvalidCookingTimes(int totalTime, int cookTime) =>
        Assert.Throws<ArgumentException>(() => RecipeEntity.Create("Rice bowl", null, totalTime, cookTime, null, Ingredients()));

    [Fact]
    public void CreateRejectsEmptyIngredients() =>
        Assert.Throws<ArgumentException>(() => RecipeEntity.Create("Rice bowl", null, 20, 10, null, []));

    [Theory]
    [InlineData(0, 1, "cup")]
    [InlineData(1, 0, "cup")]
    [InlineData(1, 1, " ")]
    public void IngredientRejectsInvalidIdQuantityOrUnit(int id, decimal quantity, string unit) =>
        Assert.Throws<ArgumentException>(() => new RecipeIngredient(id, quantity, unit, 10));

    [Fact]
    public void AddAndRemoveIngredientRecalculateStoredTotal()
    {
        var recipe = RecipeEntity.Create("Rice bowl", null, 20, 10, "", [new RecipeIngredient(1, 2, " cup ", 40)]);
        var beforeUpdate = recipe.UpdatedAt;

        recipe.AddIngredient(new RecipeIngredient(2, 1.5m, "g", 20));
        Assert.Equal(110m, recipe.TotalCalories);
        Assert.Equal("cup", recipe.RecipeIngredients[0].Unit);
        Assert.True(recipe.UpdatedAt >= beforeUpdate);

        recipe.RemoveIngredient(2);
        Assert.Equal(80m, recipe.TotalCalories);
        Assert.Single(recipe.RecipeIngredients);
    }

    [Fact]
    public void RemoveLastIngredientIsRejectedWithoutChangingStoredTotal()
    {
        var recipe = RecipeEntity.Create("Rice bowl", null, 20, 10, null, [new RecipeIngredient(1, 2, "g", 30)]);

        Assert.Throws<ArgumentException>(() => recipe.RemoveIngredient(1));
        Assert.Equal(60m, recipe.TotalCalories);
        Assert.Single(recipe.RecipeIngredients);
    }

    [Fact]
    public void UpdateReplacesIngredientsAndPreservesCreatedAt()
    {
        var recipe = CreateRecipe();
        var createdAt = recipe.CreatedAt;
        var oldUpdatedAt = recipe.UpdatedAt;

        recipe.Update("  New name ", " ", 30, 12, "updated", [new RecipeIngredient(3, 3, "ml", 10)]);

        Assert.Equal("New name", recipe.Name);
        Assert.Null(recipe.Author);
        Assert.Equal(30m, recipe.TotalCalories);
        Assert.Equal(createdAt, recipe.CreatedAt);
        Assert.True(recipe.UpdatedAt >= oldUpdatedAt);
    }

    [Fact]
    public void InvalidUpdateDoesNotMutateRecipe()
    {
        var recipe = CreateRecipe();
        var createdAt = recipe.CreatedAt;
        var updatedAt = recipe.UpdatedAt;

        Assert.Throws<ArgumentException>(() => recipe.Update("", null, 30, 10, null, Ingredients()));

        Assert.Equal("Rice bowl", recipe.Name);
        Assert.Equal(250m, recipe.TotalCalories);
        Assert.Equal(createdAt, recipe.CreatedAt);
        Assert.Equal(updatedAt, recipe.UpdatedAt);
    }

    private static RecipeEntity CreateRecipe() => RecipeEntity.Create(" Rice bowl ", " Chef ", 30, 10, "Rice", Ingredients());

    private static IReadOnlyList<RecipeIngredient> Ingredients() =>
    [
        new RecipeIngredient(1, 2, "g", 50),
        new RecipeIngredient(2, 3, "ml", 50)
    ];
}
