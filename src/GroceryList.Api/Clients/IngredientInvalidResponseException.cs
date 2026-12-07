namespace GroceryList.Api.Clients;

public sealed class IngredientInvalidResponseException(string message, Exception? innerException = null)
    : Exception(message, innerException);
