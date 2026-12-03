using IngredientEntity = Ingredient.Domain.Entities.Ingredient;

namespace Ingredient.UnitTests;

public sealed class IngredientTests
{
    [Fact]
    public void ConstructorTrimsNameAndFoodGroupAndPreservesValues()
    {
        var expiryDate = DateTime.UtcNow.AddDays(1);
        var ingredient = new IngredientEntity("  Brown rice  ", "  Grains  ", expiryDate, 123.5m);

        Assert.Equal("Brown rice", ingredient.Name);
        Assert.Equal("Grains", ingredient.FoodGroup);
        Assert.Equal(expiryDate, ingredient.ExpiryDate);
        Assert.Equal(123.5m, ingredient.Calories);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public void ConstructorRejectsMissingName(string? name)
    {
        Assert.Throws<ArgumentException>(() => new IngredientEntity(name, "Grains", null, 10));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public void ConstructorRejectsMissingFoodGroup(string? foodGroup)
    {
        Assert.Throws<ArgumentException>(() => new IngredientEntity("Brown rice", foodGroup, null, 10));
    }

    [Fact]
    public void ConstructorRejectsNegativeCalories()
    {
        Assert.Throws<ArgumentException>(() => new IngredientEntity("Brown rice", "Grains", null, -0.01m));
    }

    [Fact]
    public void ConstructorAcceptsZeroCalories()
    {
        var ingredient = new IngredientEntity("Water", "Beverages", null, 0);

        Assert.Equal(0, ingredient.Calories);
    }

    [Fact]
    public void ConstructorRejectsExpiryDateInThePast()
    {
        Assert.Throws<ArgumentException>(() => new IngredientEntity("Brown rice", "Grains", DateTime.UtcNow.AddDays(-1), 10));
    }

    [Fact]
    public void ConstructorInitializesUtcTimestamps()
    {
        var beforeConstruction = DateTime.UtcNow;
        var ingredient = new IngredientEntity("Brown rice", "Grains", null, 10);
        var afterConstruction = DateTime.UtcNow;

        Assert.InRange(ingredient.CreatedAt, beforeConstruction, afterConstruction);
        Assert.InRange(ingredient.UpdatedAt, beforeConstruction, afterConstruction);
        Assert.Equal(DateTimeKind.Utc, ingredient.CreatedAt.Kind);
        Assert.Equal(DateTimeKind.Utc, ingredient.UpdatedAt.Kind);
        Assert.Equal(ingredient.CreatedAt, ingredient.UpdatedAt);
    }

    [Fact]
    public void UpdateChangesValuesAndPreservesCreatedAt()
    {
        var ingredient = new IngredientEntity("Brown rice", "Grains", null, 10);
        var createdAt = ingredient.CreatedAt;
        var previousUpdatedAt = ingredient.UpdatedAt;
        var beforeUpdate = DateTime.UtcNow;

        ingredient.Update("  White rice  ", "  Grains  ", DateTime.UtcNow.AddDays(2), 20);

        Assert.Equal("White rice", ingredient.Name);
        Assert.Equal("Grains", ingredient.FoodGroup);
        Assert.Equal(20, ingredient.Calories);
        Assert.Equal(createdAt, ingredient.CreatedAt);
        Assert.True(ingredient.UpdatedAt >= previousUpdatedAt);
        Assert.True(ingredient.UpdatedAt >= beforeUpdate);
        Assert.Equal(DateTimeKind.Utc, ingredient.UpdatedAt.Kind);
    }

    [Fact]
    public void InvalidUpdateDoesNotChangeIngredient()
    {
        var ingredient = new IngredientEntity("Brown rice", "Grains", null, 10);
        var createdAt = ingredient.CreatedAt;
        var updatedAt = ingredient.UpdatedAt;

        Assert.Throws<ArgumentException>(() => ingredient.Update("Rice", "Grains", null, -1));

        Assert.Equal("Brown rice", ingredient.Name);
        Assert.Equal("Grains", ingredient.FoodGroup);
        Assert.Equal(10, ingredient.Calories);
        Assert.Equal(createdAt, ingredient.CreatedAt);
        Assert.Equal(updatedAt, ingredient.UpdatedAt);
    }

    [Fact]
    public void RehydratePreservesPersistedValuesAndAllowsIngredientThatHasSinceExpired()
    {
        var createdAt = new DateTime(2025, 1, 2, 3, 4, 5, DateTimeKind.Unspecified);
        var updatedAt = new DateTime(2025, 2, 3, 4, 5, 6, DateTimeKind.Unspecified);
        var expiryDate = DateTime.UtcNow.AddDays(-1);

        var ingredient = IngredientEntity.Rehydrate(42, "Brown rice", "Grains", expiryDate, 10, createdAt, updatedAt);

        Assert.Equal(42, ingredient.Id);
        Assert.Equal("Brown rice", ingredient.Name);
        Assert.Equal("Grains", ingredient.FoodGroup);
        Assert.Equal(expiryDate, ingredient.ExpiryDate);
        Assert.Equal(10, ingredient.Calories);
        Assert.Equal(DateTime.SpecifyKind(createdAt, DateTimeKind.Utc), ingredient.CreatedAt);
        Assert.Equal(DateTime.SpecifyKind(updatedAt, DateTimeKind.Utc), ingredient.UpdatedAt);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void RehydrateRejectsNonPositiveIds(int id)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => IngredientEntity.Rehydrate(
            id, "Brown rice", "Grains", null, 10, DateTime.UtcNow, DateTime.UtcNow));
    }
}
