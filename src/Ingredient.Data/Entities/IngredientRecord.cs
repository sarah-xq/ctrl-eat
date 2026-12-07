namespace Ingredient.Data.Entities;

public sealed class IngredientRecord
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string FoodGroup { get; set; } = string.Empty;
    public DateTime? ExpiryDate { get; set; }
    public decimal Calories { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
