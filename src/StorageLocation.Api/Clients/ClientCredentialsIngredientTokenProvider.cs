using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace StorageLocation.Api.Clients;

public sealed class ClientCredentialsIngredientTokenProvider(
    HttpClient httpClient,
    IOptions<IngredientApiOptions> options,
    TimeProvider timeProvider) : IIngredientAccessTokenProvider
{
    private readonly SemaphoreSlim tokenLock = new(1, 1);
    private string? cachedToken;
    private DateTimeOffset expiresAt;

    public async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        if (cachedToken is not null && expiresAt > timeProvider.GetUtcNow().AddSeconds(30))
        {
            return cachedToken;
        }

        await tokenLock.WaitAsync(cancellationToken);
        try
        {
            if (cachedToken is not null && expiresAt > timeProvider.GetUtcNow().AddSeconds(30))
            {
                return cachedToken;
            }

            var settings = options.Value;
            if (string.IsNullOrWhiteSpace(settings.ClientId) || string.IsNullOrWhiteSpace(settings.ClientSecret))
            {
                throw new IngredientUpstreamAuthorizationException((int)HttpStatusCode.Unauthorized);
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, settings.TokenEndpoint)
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials",
                    ["client_id"] = settings.ClientId,
                    ["client_secret"] = settings.ClientSecret,
                    ["scope"] = settings.Scope
                })
            };

            HttpResponseMessage response;
            try
            {
                response = await httpClient.SendAsync(request, cancellationToken);
            }
            catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                throw new IngredientLookupUnavailableException(exception);
            }
            catch (HttpRequestException exception)
            {
                throw new IngredientLookupUnavailableException(exception);
            }

            using (response)
            {
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    throw new IngredientUpstreamAuthorizationException((int)response.StatusCode);
                }

                if ((int)response.StatusCode >= 500)
                {
                    throw new IngredientLookupUnavailableException(
                        new HttpRequestException($"Ingredient token endpoint returned HTTP {(int)response.StatusCode}."));
                }

                if (!response.IsSuccessStatusCode)
                {
                    throw new IngredientInvalidResponseException(
                        $"Ingredient token endpoint returned unexpected HTTP {(int)response.StatusCode}.");
                }

                TokenResponse? token;
                try
                {
                    token = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken: cancellationToken);
                }
                catch (JsonException exception)
                {
                    throw new IngredientInvalidResponseException("Ingredient token endpoint returned malformed JSON.", exception);
                }
                catch (IOException exception)
                {
                    throw new IngredientLookupUnavailableException(exception);
                }
                catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new IngredientLookupUnavailableException(exception);
                }

                if (token is null || string.IsNullOrWhiteSpace(token.AccessToken) || token.ExpiresIn <= 0)
                {
                    throw new IngredientInvalidResponseException("Ingredient token endpoint returned an incomplete response.");
                }

                cachedToken = token.AccessToken;
                expiresAt = timeProvider.GetUtcNow().AddSeconds(token.ExpiresIn);
                return cachedToken;
            }
        }
        finally
        {
            tokenLock.Release();
        }
    }

    private sealed class TokenResponse
    {
        [JsonPropertyName("access_token")]
        public string AccessToken { get; init; } = string.Empty;

        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; init; }
    }
}
