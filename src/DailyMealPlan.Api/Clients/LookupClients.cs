using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DailyMealPlan.Api.Clients;

public sealed record RecipeLookup(
    [property: JsonRequired] int Id,
    [property: JsonRequired] string? Name,
    [property: JsonRequired] decimal TotalCalories);

public sealed record IngredientLookup(
    [property: JsonRequired] int Id,
    [property: JsonRequired] string? Name,
    [property: JsonRequired] decimal Calories);

public enum LookupDependencyFailure
{
    AuthenticationRejected,
    AuthorizationRejected,
    InvalidResponse
}

public sealed class LookupDependencyFailureException(
    LookupDependencyFailure failure,
    string message,
    Exception? innerException = null) : Exception(message, innerException)
{
    public LookupDependencyFailure Failure { get; } = failure;
}

public sealed class LookupNotFoundException(string referenceType, int id)
    : Exception($"The {referenceType} with ID {id} was not found.")
{
    public string ReferenceType { get; } = referenceType;
    public int Id { get; } = id;
}

public sealed class LookupUnavailableException(string referenceType, int id, Exception? innerException = null)
    : Exception($"The {referenceType} lookup is unavailable for ID {id}.", innerException)
{
    public string ReferenceType { get; } = referenceType;
    public int Id { get; } = id;
}

internal static class NutritionLookup
{
    public static async Task<T> GetAsync<T>(
        HttpClient client,
        IDailyMealPlanAccessTokenProvider tokenProvider,
        string scope,
        string path,
        string type,
        int id,
        Func<T, bool> isValid,
        CancellationToken token)
    {
        var accessToken = await tokenProvider.GetAccessTokenAsync(scope, token);
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        HttpResponseMessage response;
        try
        {
            response = await client.SendAsync(request, token);
        }
        catch (HttpRequestException exception)
        {
            throw new LookupUnavailableException(type, id, exception);
        }
        catch (IOException exception)
        {
            throw new LookupUnavailableException(type, id, exception);
        }
        catch (TimeoutException exception)
        {
            throw new LookupUnavailableException(type, id, exception);
        }
        catch (OperationCanceledException exception) when (!token.IsCancellationRequested)
        {
            throw new LookupUnavailableException(type, id, exception);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                throw new LookupNotFoundException(type, id);
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new LookupDependencyFailureException(
                    LookupDependencyFailure.AuthenticationRejected,
                    $"The {type} service rejected the service identity.");
            }

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                throw new LookupDependencyFailureException(
                    LookupDependencyFailure.AuthorizationRejected,
                    $"The service identity is not authorized to read from the {type} service.");
            }

            if ((int)response.StatusCode >= 500
                || response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests)
            {
                throw new LookupUnavailableException(type, id,
                    new HttpRequestException($"The {type} service returned HTTP {(int)response.StatusCode}."));
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new LookupDependencyFailureException(
                    LookupDependencyFailure.InvalidResponse,
                    $"The {type} service returned unexpected HTTP {(int)response.StatusCode}.");
            }

            T? result;
            try
            {
                result = await response.Content.ReadFromJsonAsync<T>(cancellationToken: token);
            }
            catch (JsonException exception)
            {
                throw new LookupDependencyFailureException(
                    LookupDependencyFailure.InvalidResponse,
                    $"The {type} service returned malformed JSON.",
                    exception);
            }
            catch (NotSupportedException exception)
            {
                throw new LookupDependencyFailureException(
                    LookupDependencyFailure.InvalidResponse,
                    $"The {type} service returned an unsupported response.",
                    exception);
            }
            catch (IOException exception)
            {
                throw new LookupUnavailableException(type, id, exception);
            }
            catch (OperationCanceledException exception) when (!token.IsCancellationRequested)
            {
                throw new LookupUnavailableException(type, id, exception);
            }

            if (result is null || !isValid(result))
            {
                throw new LookupDependencyFailureException(
                    LookupDependencyFailure.InvalidResponse,
                    $"The {type} service returned incomplete or mismatched data.");
            }

            return result;
        }
    }
}

public sealed class RecipeLookupClient(
    HttpClient client,
    IDailyMealPlanAccessTokenProvider tokenProvider)
{
    public Task<RecipeLookup> GetAsync(int id, CancellationToken token) =>
        NutritionLookup.GetAsync<RecipeLookup>(
            client,
            tokenProvider,
            "recipes.read",
            $"api/Recipes/{id}",
            "recipe",
            id,
            recipe => recipe.Id == id && recipe.Id > 0
                && !string.IsNullOrWhiteSpace(recipe.Name)
                && recipe.TotalCalories >= 0,
            token);
}

public sealed class IngredientLookupClient(
    HttpClient client,
    IDailyMealPlanAccessTokenProvider tokenProvider)
{
    public Task<IngredientLookup> GetAsync(int id, CancellationToken token) =>
        NutritionLookup.GetAsync<IngredientLookup>(
            client,
            tokenProvider,
            "ingredients.read",
            $"api/Ingredients/{id}",
            "ingredient",
            id,
            ingredient => ingredient.Id == id && ingredient.Id > 0
                && !string.IsNullOrWhiteSpace(ingredient.Name)
                && ingredient.Calories >= 0,
            token);
}
