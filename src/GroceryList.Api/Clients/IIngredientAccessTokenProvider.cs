namespace GroceryList.Api.Clients;

public interface IIngredientAccessTokenProvider
{
    Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default);
}
