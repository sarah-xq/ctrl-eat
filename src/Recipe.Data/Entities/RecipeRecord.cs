namespace Recipe.Data.Entities;

public sealed class RecipeRecord
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Author { get; set; }
    public int TotalTimeMinutes { get; set; }
    public int CookTimeMinutes { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal TotalCalories { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<RecipeIngredientRecord> RecipeIngredients { get; set; } = [];
}
