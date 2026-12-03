using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Options;

namespace Recipe.Api.Dependencies;

public sealed class HttpIngredientClient(
    HttpClient httpClient,
    IIngredientAccessTokenProvider tokenProvider,
    IOptions<RecipeDependencyOptions> options) : IIngredientClient
{
    public async Task<IngredientLookup?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
        var settings = options.Value;
        var token = await tokenProvider.GetAccessTokenAsync(cancellationToken);
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"{settings.IngredientPath.TrimEnd('/')}/{id}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(request, cancellationToken);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IngredientDependencyException(IngredientDependencyFailure.Unavailable, "Ingredient API request timed out.", exception);
        }
        catch (HttpRequestException exception)
        {
            throw new IngredientDependencyException(IngredientDependencyFailure.Unavailable, "Ingredient API is unavailable.", exception);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NotFound) return null;
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                throw new IngredientDependencyException(IngredientDependencyFailure.AuthenticationRejected, "Ingredient API rejected the service identity.");
            if ((int)response.StatusCode >= 500)
                throw new IngredientDependencyException(IngredientDependencyFailure.Unavailable, $"Ingredient API returned {(int)response.StatusCode}.");
            if (!response.IsSuccessStatusCode)
                throw new IngredientDependencyException(IngredientDependencyFailure.InvalidResponse, $"Ingredient API returned unexpected status {(int)response.StatusCode}.");

            IngredientLookup? result;
            try
            {
                result = await response.Content.ReadFromJsonAsync<IngredientLookup>(cancellationToken: cancellationToken);
            }
            catch (System.Text.Json.JsonException exception)
            {
                throw new IngredientDependencyException(IngredientDependencyFailure.InvalidResponse, "Ingredient API returned malformed data.", exception);
            }

            if (result is null || result.Id != id || result.Id <= 0 || string.IsNullOrWhiteSpace(result.Name)
                || string.IsNullOrWhiteSpace(result.FoodGroup) || result.Calories < 0)
                throw new IngredientDependencyException(IngredientDependencyFailure.InvalidResponse, "Ingredient API returned incomplete or mismatched data.");
            return result;
        }
    }
}
