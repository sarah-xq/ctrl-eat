namespace Recipe.Api.Dependencies;

public interface IIngredientClient
{
    Task<IngredientLookup?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
}
