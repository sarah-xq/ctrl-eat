namespace StorageLocation.Api.Clients;

public sealed class IngredientInvalidResponseException(string message, Exception? innerException = null)
    : Exception(message, innerException);
