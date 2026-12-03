namespace Recipe.Api.DTOs;

public sealed class RecipeIngredientResponse
{
    public int IngredientId { get; init; }
    public string IngredientName { get; init; } = string.Empty;
    public string FoodGroup { get; init; } = string.Empty;
    public decimal Quantity { get; init; }
    public string Unit { get; init; } = string.Empty;
    public decimal CaloriesPerUnit { get; init; }
    public bool IngredientAvailable { get; init; } = true;
}

public sealed class RecipeResponse
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Author { get; init; }
    public int TotalTimeMinutes { get; init; }
    public int CookTimeMinutes { get; init; }
    public string Description { get; init; } = string.Empty;
    public decimal TotalCalories { get; init; }
    public List<RecipeIngredientResponse> Ingredients { get; init; } = [];
    public DateTime CreatedAt { get; init; }
}
