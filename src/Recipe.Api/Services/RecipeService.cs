using Recipe.Api.Dependencies;
using Recipe.Api.DTOs;
using Recipe.Data.Repositories;
using Recipe.Domain.Entities;
using RecipeEntity = Recipe.Domain.Entities.Recipe;

namespace Recipe.Api.Services;

public sealed class RecipeService(IRecipeRepository repository, IIngredientClient ingredientClient)
{
    public async Task<IReadOnlyList<RecipeResponse>> SearchAsync(int? id, string? name, string? author, CancellationToken cancellationToken)
    {
        IReadOnlyList<RecipeEntity> recipes;
        if (id.HasValue)
        {
            var recipe = await repository.GetByIdAsync(id.Value, cancellationToken);
            recipes = recipe is null ? [] : [recipe];
        }
        else if (!string.IsNullOrWhiteSpace(name)) recipes = await repository.FindByNameAsync(name, cancellationToken);
        else if (!string.IsNullOrWhiteSpace(author)) recipes = await repository.FindByAuthorAsync(author, cancellationToken);
        else recipes = await repository.GetAllAsync(cancellationToken);
        return await Task.WhenAll(recipes.Select(recipe => MapAsync(recipe, cancellationToken)));
    }

    public async Task<RecipeResponse?> GetByIdAsync(int id, CancellationToken cancellationToken)
    {
        var recipe = await repository.GetByIdAsync(id, cancellationToken);
        return recipe is null ? null : await MapAsync(recipe, cancellationToken);
    }

    public async Task<RecipeResponse> CreateAsync(CreateRecipeRequest request, CancellationToken cancellationToken)
    {
        var recipe = await BuildRecipeAsync(request, cancellationToken);
        return await MapAsync(await repository.CreateAsync(recipe, cancellationToken), cancellationToken);
    }

    public async Task<RecipeResponse?> UpdateAsync(int id, CreateRecipeRequest request, CancellationToken cancellationToken)
    {
        var replacement = await BuildRecipeAsync(request, cancellationToken);
        var existing = await repository.GetByIdAsync(id, cancellationToken);
        if (existing is null) return null;
        existing.Update(replacement.Name, replacement.Author, replacement.TotalTimeMinutes,
            replacement.CookTimeMinutes, replacement.Description, replacement.RecipeIngredients);
        await repository.UpdateAsync(existing, cancellationToken);
        return await MapAsync(existing, cancellationToken);
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken) =>
        await repository.DeleteAsync(id, cancellationToken);

    public async Task<RecipeResponse?> AddIngredientAsync(int recipeId, RecipeIngredientRequest request, CancellationToken cancellationToken)
    {
        ValidateIngredientRequest(request);
        var recipe = await repository.GetByIdAsync(recipeId, cancellationToken);
        if (recipe is null) return null;
        var ingredient = await RequireIngredientAsync(request.IngredientId, cancellationToken);
        recipe.AddIngredient(ToDomain(request, ingredient.Calories));
        await repository.UpdateAsync(recipe, cancellationToken);
        return await MapAsync(recipe, cancellationToken);
    }

    public async Task<RecipeResponse?> RemoveIngredientAsync(int recipeId, int ingredientId, CancellationToken cancellationToken)
    {
        var recipe = await repository.GetByIdAsync(recipeId, cancellationToken);
        if (recipe is null) return null;
        recipe.RemoveIngredient(ingredientId);
        await repository.UpdateAsync(recipe, cancellationToken);
        return await MapAsync(recipe, cancellationToken);
    }

    private async Task<RecipeEntity> BuildRecipeAsync(CreateRecipeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Ingredients is null || request.Ingredients.Count == 0)
            throw new ArgumentException("Recipe must contain at least one ingredient", nameof(request.Ingredients));
        var ingredients = new List<RecipeIngredient>();
        foreach (var ingredientRequest in request.Ingredients)
        {
            ValidateIngredientRequest(ingredientRequest);
            var lookup = await RequireIngredientAsync(ingredientRequest.IngredientId, cancellationToken);
            ingredients.Add(ToDomain(ingredientRequest, lookup.Calories));
        }
        return RecipeEntity.Create(request.Name, request.Author, request.TotalTimeMinutes,
            request.CookTimeMinutes, request.Description, ingredients);
    }

    private async Task<IngredientLookup> RequireIngredientAsync(int id, CancellationToken cancellationToken)
    {
        var result = await ingredientClient.GetByIdAsync(id, cancellationToken);
        return result ?? throw new KeyNotFoundException($"Ingredient with id {id} was not found.");
    }

    private static void ValidateIngredientRequest(RecipeIngredientRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.IngredientId <= 0) throw new ArgumentException("Invalid ingredient ID", nameof(request.IngredientId));
        if (request.Quantity <= 0) throw new ArgumentException("Ingredient quantity must be greater than 0", nameof(request.Quantity));
        if (string.IsNullOrWhiteSpace(request.Unit)) throw new ArgumentException("Ingredient unit is required", nameof(request.Unit));
    }

    private static RecipeIngredient ToDomain(RecipeIngredientRequest request, decimal calories) =>
        new(request.IngredientId, request.Quantity, request.Unit, calories);

    private async Task<RecipeResponse> MapAsync(RecipeEntity recipe, CancellationToken cancellationToken)
    {
        var ingredients = new List<RecipeIngredientResponse>();
        foreach (var stored in recipe.RecipeIngredients)
        {
            var lookup = await ingredientClient.GetByIdAsync(stored.IngredientId, cancellationToken);
            ingredients.Add(new RecipeIngredientResponse
            {
                IngredientId = stored.IngredientId,
                IngredientName = lookup?.Name ?? string.Empty,
                FoodGroup = lookup?.FoodGroup ?? string.Empty,
                Quantity = stored.Quantity,
                Unit = stored.Unit,
                CaloriesPerUnit = lookup?.Calories ?? stored.CaloriesPerUnitAtSave,
                IngredientAvailable = lookup is not null
            });
        }
        return new RecipeResponse
        {
            Id = recipe.Id,
            Name = recipe.Name,
            Author = recipe.Author,
            TotalTimeMinutes = recipe.TotalTimeMinutes,
            CookTimeMinutes = recipe.CookTimeMinutes,
            Description = recipe.Description,
            TotalCalories = recipe.TotalCalories,
            Ingredients = ingredients,
            CreatedAt = recipe.CreatedAt
        };
    }
}
