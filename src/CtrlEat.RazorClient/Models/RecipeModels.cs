using System.ComponentModel.DataAnnotations;

namespace CtrlEat.RazorClient.Models;

public sealed class RecipeIngredientRequest
{
    public int IngredientId { get; set; }
    public decimal Quantity { get; set; }
    public string Unit { get; set; } = string.Empty;
}

public sealed class RecipeRequest
{
    [Required]
    public string Name { get; set; } = string.Empty;

    public string? Author { get; set; }

    [Range(1, int.MaxValue)]
    public int TotalTimeMinutes { get; set; }

    [Range(0, int.MaxValue)]
    public int CookTimeMinutes { get; set; }

    public string Description { get; set; } = string.Empty;
    public List<RecipeIngredientRequest> Ingredients { get; set; } = [];
}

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