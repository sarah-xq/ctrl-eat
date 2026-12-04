using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace StorageLocation.Api.Clients;

public sealed class HttpIngredientClient(
    HttpClient httpClient,
    IIngredientAccessTokenProvider tokenProvider,
    IOptions<IngredientApiOptions> options) : IIngredientClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<IngredientLookupResult?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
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
        catch (HttpRequestException exception)
        {
            throw new IngredientLookupUnavailableException(exception);
        }
        catch (IOException exception)
        {
            throw new IngredientLookupUnavailableException(exception);
        }
        catch (System.Net.Sockets.SocketException exception)
        {
            throw new IngredientLookupUnavailableException(exception);
        }
        catch (TimeoutException exception)
        {
            throw new IngredientLookupUnavailableException(exception);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IngredientLookupUnavailableException(exception);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                throw new IngredientNotFoundException(id);
            }

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                throw new IngredientUpstreamAuthorizationException((int)response.StatusCode);
            }

            if ((int)response.StatusCode >= 500)
            {
                throw new IngredientLookupUnavailableException(
                    new HttpRequestException($"Ingredient service returned HTTP {(int)response.StatusCode}."));
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new IngredientInvalidResponseException(
                    $"Ingredient service returned unexpected HTTP {(int)response.StatusCode}.");
            }

            IngredientResponse? ingredient;
            try
            {
                ingredient = await response.Content.ReadFromJsonAsync<IngredientResponse>(JsonOptions, cancellationToken);
            }
            catch (IOException exception)
            {
                throw new IngredientLookupUnavailableException(exception);
            }
            catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                throw new IngredientLookupUnavailableException(exception);
            }
            catch (JsonException exception)
            {
                throw new IngredientInvalidResponseException("Ingredient service returned malformed JSON.", exception);
            }

            if (ingredient is null
                || ingredient.Id != id
                || ingredient.Id <= 0
                || string.IsNullOrWhiteSpace(ingredient.Name)
                || string.IsNullOrWhiteSpace(ingredient.FoodGroup)
                || ingredient.Calories < 0)
            {
                throw new IngredientInvalidResponseException("Ingredient service returned incomplete or mismatched data.");
            }

            return new IngredientLookupResult(ingredient.Id, ingredient.Name, ingredient.FoodGroup, ingredient.Calories);
        }
    }

    private sealed class IngredientResponse
    {
        [JsonRequired]
        public int Id { get; init; }
        [JsonRequired]
        public string Name { get; init; } = string.Empty;
        [JsonRequired]
        public string FoodGroup { get; init; } = string.Empty;
        [JsonRequired]
        public decimal Calories { get; init; }
    }
}