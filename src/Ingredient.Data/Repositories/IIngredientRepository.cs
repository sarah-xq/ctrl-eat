using DomainIngredient = Ingredient.Domain.Entities.Ingredient;

namespace Ingredient.Data.Repositories;

public interface IIngredientRepository
{
    Task<IReadOnlyList<DomainIngredient>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DomainIngredient>> FindByNameAsync(string name, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<DomainIngredient>> FindByFoodGroupAsync(string foodGroup, CancellationToken cancellationToken = default);

    Task<DomainIngredient?> GetByIdAsync(int id, CancellationToken cancellationToken = default);

    Task<DomainIngredient> CreateAsync(DomainIngredient ingredient, CancellationToken cancellationToken = default);

    Task<bool> UpdateAsync(DomainIngredient ingredient, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default);
}
