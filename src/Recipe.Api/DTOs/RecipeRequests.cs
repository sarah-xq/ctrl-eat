using System.ComponentModel.DataAnnotations;

namespace Recipe.Api.DTOs;

public sealed class RecipeIngredientRequest
{
    public int IngredientId { get; init; }
    public decimal Quantity { get; init; }
    public string Unit { get; init; } = string.Empty;
}

public sealed class CreateRecipeRequest
{
    public string Name { get; init; } = string.Empty;
    public string? Author { get; init; }
    public int TotalTimeMinutes { get; init; }
    public int CookTimeMinutes { get; init; }
    public string Description { get; init; } = string.Empty;
    public List<RecipeIngredientRequest> Ingredients { get; init; } = [];
}
