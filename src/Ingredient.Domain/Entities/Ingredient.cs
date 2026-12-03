namespace Ingredient.Domain.Entities;

public sealed class Ingredient
{
    public int Id { get; set; }
    public string Name { get; private set; }
    public string FoodGroup { get; private set; }
    public DateTime? ExpiryDate { get; private set; }
    public decimal Calories { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public Ingredient(string? name, string? foodGroup, DateTime? expiryDate, decimal calories)
        : this(name, foodGroup, expiryDate, calories, validateExpiryDate: true)
    {
    }

    private Ingredient(
        string? name,
        string? foodGroup,
        DateTime? expiryDate,
        decimal calories,
        bool validateExpiryDate)
    {
        var validated = Validate(name, foodGroup, expiryDate, calories, validateExpiryDate);
        Name = validated.Name;
        FoodGroup = validated.FoodGroup;
        ExpiryDate = expiryDate;
        Calories = calories;
        CreatedAt = DateTime.UtcNow;
        UpdatedAt = CreatedAt;
    }

    public void Update(string? name, string? foodGroup, DateTime? expiryDate, decimal calories)
    {
        var validated = Validate(name, foodGroup, expiryDate, calories, validateExpiryDate: true);
        Name = validated.Name;
        FoodGroup = validated.FoodGroup;
        ExpiryDate = expiryDate;
        Calories = calories;
        UpdatedAt = DateTime.UtcNow;
    }

    public static Ingredient Rehydrate(
        int id,
        string? name,
        string? foodGroup,
        DateTime? expiryDate,
        decimal calories,
        DateTime createdAt,
        DateTime updatedAt)
    {
        if (id <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(id), id, "Persisted ingredient IDs must be greater than zero.");
        }

        var validated = Validate(name, foodGroup, expiryDate, calories, validateExpiryDate: false);
        if (!string.Equals(validated.Name, name, StringComparison.Ordinal)
            || !string.Equals(validated.FoodGroup, foodGroup, StringComparison.Ordinal))
        {
            throw new ArgumentException("Persisted ingredient names and food groups must already be trimmed.");
        }

        var ingredient = new Ingredient(validated.Name, validated.FoodGroup, expiryDate, calories, validateExpiryDate: false)
        {
            Id = id,
            CreatedAt = DateTime.SpecifyKind(createdAt, DateTimeKind.Utc),
            UpdatedAt = DateTime.SpecifyKind(updatedAt, DateTimeKind.Utc)
        };
        return ingredient;
    }

    private static (string Name, string FoodGroup) Validate(
        string? name,
        string? foodGroup,
        DateTime? expiryDate,
        decimal calories,
        bool validateExpiryDate)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Ingredient name is required", nameof(name));
        }

        if (string.IsNullOrWhiteSpace(foodGroup))
        {
            throw new ArgumentException("Food group is required", nameof(foodGroup));
        }

        if (calories < 0)
        {
            throw new ArgumentException("Calories cannot be negative", nameof(calories));
        }

        if (validateExpiryDate && expiryDate.HasValue && expiryDate.Value < DateTime.UtcNow)
        {
            throw new ArgumentException("Expiry date cannot be in the past", nameof(expiryDate));
        }

        return (name.Trim(), foodGroup.Trim());
    }
}
