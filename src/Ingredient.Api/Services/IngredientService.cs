using Ingredient.Api.DTOs;
using Ingredient.Data.Repositories;
using DomainIngredient = Ingredient.Domain.Entities.Ingredient;

namespace Ingredient.Api.Services;

public sealed class IngredientService(IIngredientRepository repository)
{
    public async Task<IReadOnlyList<IngredientResponse>> SearchAsync(
        string? name,
        string? foodGroup,
        CancellationToken cancellationToken = default)
    {
        IReadOnlyList<DomainIngredient> ingredients;
        if (!string.IsNullOrWhiteSpace(name))
        {
            ingredients = await repository.FindByNameAsync(name, cancellationToken);
        }
        else if (!string.IsNullOrWhiteSpace(foodGroup))
        {
            ingredients = await repository.FindByFoodGroupAsync(foodGroup, cancellationToken);
        }
        else
        {
            ingredients = await repository.GetAllAsync(cancellationToken);
        }

        return ingredients.Select(Map).ToList();
    }

    public async Task<IngredientResponse?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var ingredient = await repository.GetByIdAsync(id, cancellationToken);
        return ingredient is null ? null : Map(ingredient);
    }

    public async Task<IngredientResponse> CreateAsync(
        CreateIngredientRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ingredient = new DomainIngredient(request.Name, request.FoodGroup, request.ExpiryDate, request.Calories);
        return Map(await repository.CreateAsync(ingredient, cancellationToken));
    }

    public async Task<IngredientResponse?> UpdateAsync(
        int id,
        CreateIngredientRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var validatedRequest = new DomainIngredient(request.Name, request.FoodGroup, request.ExpiryDate, request.Calories);
        var ingredient = await repository.GetByIdAsync(id, cancellationToken);
        if (ingredient is null)
        {
            return null;
        }

        ingredient.Update(
            validatedRequest.Name,
            validatedRequest.FoodGroup,
            validatedRequest.ExpiryDate,
            validatedRequest.Calories);
        return await repository.UpdateAsync(ingredient, cancellationToken) ? Map(ingredient) : null;
    }

    public Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default) =>
        repository.DeleteAsync(id, cancellationToken);

    private static IngredientResponse Map(DomainIngredient ingredient) => new()
    {
        Id = ingredient.Id,
        Name = ingredient.Name,
        FoodGroup = ingredient.FoodGroup,
        ExpiryDate = ingredient.ExpiryDate,
        Calories = ingredient.Calories,
        CreatedAt = ingredient.CreatedAt
    };
}
