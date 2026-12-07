namespace Ingredient.Api.DTOs;

public sealed class IngredientResponse
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string FoodGroup { get; init; } = string.Empty;
    public DateTime? ExpiryDate { get; init; }
    public decimal Calories { get; init; }
    public DateTime CreatedAt { get; init; }
}
