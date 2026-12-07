namespace Recipe.Api.Dependencies;

public interface IIngredientAccessTokenProvider
{
    Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default);
}
