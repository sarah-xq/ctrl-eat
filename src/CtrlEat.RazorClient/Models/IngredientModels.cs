using System.ComponentModel.DataAnnotations;

namespace CtrlEat.RazorClient.Models;

public sealed class IngredientRequest
{
    [Required]
    public string Name { get; set; } = string.Empty;

    [Required]
    public string FoodGroup { get; set; } = string.Empty;

    public DateTime? ExpiryDate { get; set; }

    [Range(typeof(decimal), "0", "79228162514264337593543950335")]
    public decimal Calories { get; set; }
}

public sealed class IngredientResponse
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string FoodGroup { get; init; } = string.Empty;
    public DateTime? ExpiryDate { get; init; }
    public decimal Calories { get; init; }
    public DateTime CreatedAt { get; init; }
}