namespace StorageLocation.Api.Clients;

public sealed class IngredientApiOptions
{
    public string BaseUrl { get; set; } = "http://localhost:5162/";
    public string IngredientPath { get; set; } = "api/Ingredients/";
    public string TokenEndpoint { get; set; } = "http://localhost:8082/realms/ctrl-eat/protocol/openid-connect/token";
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string Scope { get; set; } = "ingredients.read";
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(5);
}
