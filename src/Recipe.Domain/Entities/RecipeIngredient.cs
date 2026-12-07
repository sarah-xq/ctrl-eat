namespace Recipe.Domain.Entities;

public sealed class RecipeIngredient
{
    private RecipeIngredient()
    {
        Unit = string.Empty;
    }

    public RecipeIngredient(int ingredientId, decimal quantity, string? unit, decimal caloriesPerUnitAtSave)
    {
        if (ingredientId <= 0)
        {
            throw new ArgumentException("Invalid ingredient ID", nameof(ingredientId));
        }

        if (quantity <= 0)
        {
            throw new ArgumentException("Ingredient quantity must be greater than 0", nameof(quantity));
        }

        if (string.IsNullOrWhiteSpace(unit))
        {
            throw new ArgumentException("Ingredient unit is required", nameof(unit));
        }

        if (caloriesPerUnitAtSave < 0)
        {
            throw new ArgumentException("Calories cannot be negative", nameof(caloriesPerUnitAtSave));
        }

        IngredientId = ingredientId;
        Quantity = quantity;
        Unit = unit.Trim();
        CaloriesPerUnitAtSave = caloriesPerUnitAtSave;
    }

    public int Id { get; set; }
    public int RecipeId { get; set; }
    public int IngredientId { get; private set; }
    public decimal Quantity { get; private set; }
    public string Unit { get; private set; }
    public decimal CaloriesPerUnitAtSave { get; private set; }

    public static RecipeIngredient Rehydrate(
        int id,
        int recipeId,
        int ingredientId,
        decimal quantity,
        string? unit,
        decimal caloriesPerUnitAtSave)
    {
        if (id <= 0 || recipeId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(id), "Persisted recipe and recipe ingredient IDs must be greater than zero.");
        }

        return new RecipeIngredient(ingredientId, quantity, unit, caloriesPerUnitAtSave)
        {
            Id = id,
            RecipeId = recipeId
        };
    }
}
