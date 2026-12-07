using Ingredient.Data.Repositories;
using DomainIngredient = Ingredient.Domain.Entities.Ingredient;

namespace Ingredient.DataTests;

public sealed class IngredientRepositoryTests
{
    [Fact]
    public async Task RepositoryPersistsCrudValuesAndUtcTimestampsAcrossContexts()
    {
        await using var database = await TemporaryIngredientDatabase.CreateAsync();
        var ingredient = new DomainIngredient("Brown rice", "Grains", DateTime.UtcNow.AddDays(1), 123.5m);
        var createdAt = ingredient.CreatedAt;
        var updatedAt = ingredient.UpdatedAt;

        await using (var createContext = database.CreateContext())
        {
            var repository = new IngredientRepository(createContext);
            var created = await repository.CreateAsync(ingredient);
            Assert.True(created.Id > 0);
        }

        await using (var readContext = database.CreateContext())
        {
            var repository = new IngredientRepository(readContext);
            var persisted = Assert.IsType<DomainIngredient>(await repository.GetByIdAsync(ingredient.Id));
            Assert.Equal("Brown rice", persisted.Name);
            Assert.Equal("Grains", persisted.FoodGroup);
            Assert.Equal(ingredient.ExpiryDate, persisted.ExpiryDate);
            Assert.Equal(123.5m, persisted.Calories);
            Assert.Equal(createdAt, persisted.CreatedAt);
            Assert.Equal(updatedAt, persisted.UpdatedAt);
            Assert.Equal(DateTimeKind.Utc, persisted.CreatedAt.Kind);
            Assert.Equal(DateTimeKind.Utc, persisted.UpdatedAt.Kind);

            persisted.Update("White rice", "Grains", null, 130);
            Assert.True(await repository.UpdateAsync(persisted));
        }

        await using (var verifyContext = database.CreateContext())
        {
            var repository = new IngredientRepository(verifyContext);
            var updated = Assert.IsType<DomainIngredient>(await repository.GetByIdAsync(ingredient.Id));
            Assert.Equal("White rice", updated.Name);
            Assert.Null(updated.ExpiryDate);
            Assert.Equal(130, updated.Calories);
            Assert.Equal(createdAt, updated.CreatedAt);
            Assert.True(updated.UpdatedAt >= updatedAt);

            Assert.True(await repository.DeleteAsync(ingredient.Id));
            Assert.Null(await repository.GetByIdAsync(ingredient.Id));
            Assert.False(await repository.DeleteAsync(ingredient.Id));
        }
    }

    [Fact]
    public async Task RepositoryFiltersNamesAndFoodGroupsCaseInsensitively()
    {
        await using var database = await TemporaryIngredientDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var repository = new IngredientRepository(context);

        await repository.CreateAsync(new DomainIngredient("Brown rice", "Grains", null, 100));
        await repository.CreateAsync(new DomainIngredient("Rice flour", "Grains", null, 110));
        await repository.CreateAsync(new DomainIngredient("Whole milk", "Dairy", null, 60));

        var byName = await repository.FindByNameAsync("rIcE");
        var byFoodGroup = await repository.FindByFoodGroupAsync("gRaInS");
        var all = await repository.GetAllAsync();

        Assert.Equal(new[] { "Brown rice", "Rice flour" }, byName.Select(ingredient => ingredient.Name));
        Assert.Equal(new[] { "Brown rice", "Rice flour" }, byFoodGroup.Select(ingredient => ingredient.Name));
        Assert.Equal(3, all.Count);
    }

    [Fact]
    public async Task NameAndFoodGroupSearchTreatWildcardsAsLiteralText()
    {
        await using var database = await TemporaryIngredientDatabase.CreateAsync();
        await using var context = database.CreateContext();
        var repository = new IngredientRepository(context);

        await repository.CreateAsync(new DomainIngredient("100% bran", "Cereal_Grain", null, 100));
        await repository.CreateAsync(new DomainIngredient("1000 bran", "Cereal Grain", null, 100));

        Assert.Equal("100% bran", Assert.Single(await repository.FindByNameAsync("100%")).Name);
        Assert.Equal("100% bran", Assert.Single(await repository.FindByFoodGroupAsync("Cereal_Grain")).Name);
    }
}
