namespace Ingredient.Api.DTOs;

public sealed class CreateIngredientRequest
{
    public string Name { get; set; } = string.Empty;
    public string FoodGroup { get; set; } = string.Empty;
    public DateTime? ExpiryDate { get; set; }
    public decimal Calories { get; set; }
}
