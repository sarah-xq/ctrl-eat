using Recipe.Api.Dependencies;
using Microsoft.AspNetCore.Diagnostics;

namespace Recipe.Api;

public sealed class DependencyExceptionHandler(ILogger<DependencyExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (statusCode, error) = exception switch
        {
            ArgumentException => (StatusCodes.Status400BadRequest, "Invalid recipe request"),
            KeyNotFoundException => (StatusCodes.Status400BadRequest, "Referenced ingredient was not found"),
            IngredientDependencyException { Failure: IngredientDependencyFailure.AuthenticationRejected } =>
                (StatusCodes.Status502BadGateway, "Ingredient service authentication failed"),
            IngredientDependencyException { Failure: IngredientDependencyFailure.Unavailable } =>
                (StatusCodes.Status503ServiceUnavailable, "Ingredient service is unavailable"),
            IngredientDependencyException { Failure: IngredientDependencyFailure.InvalidResponse } =>
                (StatusCodes.Status502BadGateway, "Ingredient service returned an invalid response"),
            _ => (StatusCodes.Status500InternalServerError, "Internal server error")
        };

        if (statusCode >= 500) logger.LogError(exception, "Recipe API request failed");
        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(new { error }, cancellationToken);
        return true;
    }
}
