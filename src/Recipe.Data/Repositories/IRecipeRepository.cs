using DomainRecipe = Recipe.Domain.Entities.Recipe;

namespace Recipe.Data.Repositories;

public interface IRecipeRepository
{
    Task<IReadOnlyList<DomainRecipe>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DomainRecipe>> FindByNameAsync(string name, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DomainRecipe>> FindByAuthorAsync(string author, CancellationToken cancellationToken = default);
    Task<DomainRecipe?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<DomainRecipe> CreateAsync(DomainRecipe recipe, CancellationToken cancellationToken = default);
    Task<bool> UpdateAsync(DomainRecipe recipe, CancellationToken cancellationToken = default);
    Task<bool> DeleteAsync(int id, CancellationToken cancellationToken = default);
}
