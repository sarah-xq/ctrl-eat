namespace Recipe.Data.Entities;

public sealed class RecipeIngredientRecord
{
    public int Id { get; set; }
    public int RecipeId { get; set; }
    public int IngredientId { get; set; }
    public decimal Quantity { get; set; }
    public string Unit { get; set; } = string.Empty;
    public decimal CaloriesPerUnitAtSave { get; set; }
    public RecipeRecord? Recipe { get; set; }
}
