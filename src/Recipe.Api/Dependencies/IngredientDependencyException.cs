namespace Recipe.Api.Dependencies;

public enum IngredientDependencyFailure
{
    AuthenticationRejected,
    Unavailable,
    InvalidResponse
}

public sealed class IngredientDependencyException(
    IngredientDependencyFailure failure,
    string message,
    Exception? innerException = null) : Exception(message, innerException)
{
    public IngredientDependencyFailure Failure { get; } = failure;
}
