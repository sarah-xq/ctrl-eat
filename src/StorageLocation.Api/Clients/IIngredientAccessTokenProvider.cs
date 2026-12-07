namespace StorageLocation.Api.Clients;

public interface IIngredientAccessTokenProvider
{
    Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default);
}
