using Recipe.Data.Repositories;
using Recipe.Domain.Entities;
using RecipeEntity = Recipe.Domain.Entities.Recipe;

namespace Recipe.DataTests;

public sealed class RecipeRepositoryTests
{
    [Fact]
    public async Task PersistsRecipeAndIngredientsAcrossContextsAndDeletesOwnedIngredients()
    {
        await using var database = await TemporaryRecipeDatabase.CreateAsync();
        var recipe = CreateRecipe();
        var createdAt = recipe.CreatedAt;
        await using (var context = database.CreateContext())
        {
            await new RecipeRepository(context).CreateAsync(recipe);
            Assert.True(recipe.Id > 0);
        }

        await using (var context = database.CreateContext())
        {
            var repository = new RecipeRepository(context);
            var persisted = Assert.IsType<RecipeEntity>(await repository.GetByIdAsync(recipe.Id));
            Assert.Equal("Rice bowl", persisted.Name);
            Assert.Equal(220m, persisted.TotalCalories);
            Assert.Equal(createdAt, persisted.CreatedAt);
            Assert.All(persisted.RecipeIngredients, ingredient => Assert.Equal(recipe.Id, ingredient.RecipeId));
            persisted.Update("Updated bowl", "Chef", 40, 15, "Changed", [new RecipeIngredient(8, 3, "g", 40)]);
            Assert.True(await repository.UpdateAsync(persisted));
        }

        await using (var verifyContext = database.CreateContext())
        {
            var repository = new RecipeRepository(verifyContext);
            var updated = Assert.IsType<RecipeEntity>(await repository.GetByIdAsync(recipe.Id));
            Assert.Equal("Updated bowl", updated.Name);
            Assert.Equal(120m, updated.TotalCalories);
            Assert.Equal(8, Assert.Single(updated.RecipeIngredients).IngredientId);
            Assert.True(await repository.DeleteAsync(recipe.Id));
            Assert.Null(await repository.GetByIdAsync(recipe.Id));
            Assert.Empty(verifyContext.RecipeIngredients);
        }
    }

    [Fact]
    public async Task FindByNameAndAuthorSearchesAndReturnsAllInIdOrder()
    {
        await using var database = await TemporaryRecipeDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var repository = new RecipeRepository(context);
        var first = CreateRecipe("Brown rice", "Alex");
        var second = CreateRecipe("Rice flour", "Sam");
        await repository.CreateAsync(first);
        await repository.CreateAsync(second);

        Assert.Equal(new[] { first.Id, second.Id }, (await repository.FindByNameAsync("rIcE")).Select(item => item.Id));
        Assert.Equal(first.Id, Assert.Single(await repository.FindByAuthorAsync("aLeX")).Id);
        Assert.Equal(new[] { first.Id, second.Id }, (await repository.GetAllAsync()).Select(item => item.Id));
        Assert.Empty(await repository.FindByNameAsync("%"));
    }

    private static RecipeEntity CreateRecipe(string name = "Rice bowl", string? author = "Chef") =>
        RecipeEntity.Create(name, author, 30, 10, "Rice", [new RecipeIngredient(1, 2, "g", 50), new RecipeIngredient(2, 1.2m, "ml", 100)]);
}
