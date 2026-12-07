using System.Text.Json.Serialization;

namespace CtrlEat.Contracts;

public sealed class IngredientLookupResponse
{
    [JsonRequired]
    public int Id { get; init; }
    [JsonRequired]
    public string Name { get; init; } = string.Empty;
    [JsonRequired]
    public string FoodGroup { get; init; } = string.Empty;
    [JsonRequired]
    public decimal Calories { get; init; }
}
