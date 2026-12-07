namespace Recipe.Domain.Entities;

public sealed class Recipe
{
    private Recipe()
    {
        Name = string.Empty;
        Description = string.Empty;
        RecipeIngredients = [];
    }

    private Recipe(
        string? name,
        string? author,
        int totalTimeMinutes,
        int cookTimeMinutes,
        string? description,
        IEnumerable<RecipeIngredient>? ingredients)
    {
        var validated = Validate(name, totalTimeMinutes, cookTimeMinutes, ingredients);
        Name = validated.Name;
        Author = string.IsNullOrWhiteSpace(author) ? null : author.Trim();
        TotalTimeMinutes = totalTimeMinutes;
        CookTimeMinutes = cookTimeMinutes;
        Description = description ?? string.Empty;
        RecipeIngredients = validated.Ingredients.ToList();
        TotalCalories = CalculateTotalCalories(RecipeIngredients);
        CreatedAt = DateTime.UtcNow;
        UpdatedAt = CreatedAt;
    }

    public int Id { get; set; }
    public string Name { get; private set; }
    public string? Author { get; private set; }
    public int TotalTimeMinutes { get; private set; }
    public int CookTimeMinutes { get; private set; }
    public string Description { get; private set; }
    public decimal TotalCalories { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime UpdatedAt { get; private set; }
    public List<RecipeIngredient> RecipeIngredients { get; private set; }

    public static Recipe Create(
        string? name,
        string? author,
        int totalTimeMinutes,
        int cookTimeMinutes,
        string? description,
        IEnumerable<RecipeIngredient>? ingredients) =>
        new(name, author, totalTimeMinutes, cookTimeMinutes, description, ingredients);

    public void Update(
        string? name,
        string? author,
        int totalTimeMinutes,
        int cookTimeMinutes,
        string? description,
        IEnumerable<RecipeIngredient>? ingredients)
    {
        var validated = Validate(name, totalTimeMinutes, cookTimeMinutes, ingredients);
        Name = validated.Name;
        Author = string.IsNullOrWhiteSpace(author) ? null : author.Trim();
        TotalTimeMinutes = totalTimeMinutes;
        CookTimeMinutes = cookTimeMinutes;
        Description = description ?? string.Empty;
        RecipeIngredients = validated.Ingredients.ToList();
        TotalCalories = CalculateTotalCalories(RecipeIngredients);
        UpdatedAt = DateTime.UtcNow;
    }

    public static Recipe Rehydrate(
        int id,
        string? name,
        string? author,
        int totalTimeMinutes,
        int cookTimeMinutes,
        string? description,
        decimal totalCalories,
        DateTime createdAt,
        DateTime updatedAt,
        IEnumerable<RecipeIngredient>? ingredients)
    {
        if (id <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(id), id, "Persisted recipe IDs must be greater than zero.");
        }

        var recipe = new Recipe(name, author, totalTimeMinutes, cookTimeMinutes, description, ingredients)
        {
            Id = id,
            TotalCalories = totalCalories,
            CreatedAt = DateTime.SpecifyKind(createdAt, DateTimeKind.Utc),
            UpdatedAt = DateTime.SpecifyKind(updatedAt, DateTimeKind.Utc)
        };
        return recipe;
    }

    public void AddIngredient(RecipeIngredient ingredient)
    {
        ArgumentNullException.ThrowIfNull(ingredient);
        if (RecipeIngredients.Any(existing => existing.IngredientId == ingredient.IngredientId))
        {
            throw new ArgumentException("Ingredient is already in the recipe", nameof(ingredient));
        }

        RecipeIngredients.Add(ingredient);
        TotalCalories = CalculateTotalCalories(RecipeIngredients);
        UpdatedAt = DateTime.UtcNow;
    }

    public void RemoveIngredient(int ingredientId)
    {
        if (ingredientId <= 0)
        {
            throw new ArgumentException("Invalid ingredient ID", nameof(ingredientId));
        }

        var ingredient = RecipeIngredients.SingleOrDefault(item => item.IngredientId == ingredientId);
        if (ingredient is null)
        {
            throw new InvalidOperationException($"Ingredient {ingredientId} is not in the recipe");
        }

        if (RecipeIngredients.Count == 1)
        {
            throw new ArgumentException("Recipe must contain at least one ingredient", nameof(ingredientId));
        }

        RecipeIngredients.Remove(ingredient);
        TotalCalories = CalculateTotalCalories(RecipeIngredients);
        UpdatedAt = DateTime.UtcNow;
    }

    private static (string Name, IReadOnlyList<RecipeIngredient> Ingredients) Validate(
        string? name,
        int totalTimeMinutes,
        int cookTimeMinutes,
        IEnumerable<RecipeIngredient>? ingredients)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Recipe name is required", nameof(name));
        }

        if (totalTimeMinutes <= 0)
        {
            throw new ArgumentException("Total time must be greater than 0", nameof(totalTimeMinutes));
        }

        if (cookTimeMinutes < 0)
        {
            throw new ArgumentException("Cook time cannot be negative", nameof(cookTimeMinutes));
        }

        if (cookTimeMinutes > totalTimeMinutes)
        {
            throw new ArgumentException("Cook time cannot exceed total time", nameof(cookTimeMinutes));
        }

        var ingredientList = ingredients?.ToList();
        if (ingredientList is null || ingredientList.Count == 0)
        {
            throw new ArgumentException("Recipe must contain at least one ingredient", nameof(ingredients));
        }

        if (ingredientList.Select(item => item.IngredientId).Distinct().Count() != ingredientList.Count)
        {
            throw new ArgumentException("A recipe cannot contain duplicate ingredient IDs", nameof(ingredients));
        }

        return (name.Trim(), ingredientList);
    }

    private static decimal CalculateTotalCalories(IEnumerable<RecipeIngredient> ingredients) =>
        ingredients.Sum(ingredient => ingredient.CaloriesPerUnitAtSave * ingredient.Quantity);
}
