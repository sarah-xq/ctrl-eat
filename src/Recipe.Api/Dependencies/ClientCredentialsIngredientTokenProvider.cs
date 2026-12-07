using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace Recipe.Api.Dependencies;

public sealed class ClientCredentialsIngredientTokenProvider(
    HttpClient httpClient,
    IOptions<RecipeDependencyOptions> options,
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
                throw new IngredientDependencyException(
                    IngredientDependencyFailure.AuthenticationRejected,
                    "Ingredient service client credentials are not configured.");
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
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new IngredientDependencyException(IngredientDependencyFailure.Unavailable, "Ingredient token request timed out.");
            }
            catch (HttpRequestException exception)
            {
                throw new IngredientDependencyException(IngredientDependencyFailure.Unavailable, "Ingredient token endpoint is unavailable.", exception);
            }

            using (response)
            {
                if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
                {
                    throw new IngredientDependencyException(IngredientDependencyFailure.AuthenticationRejected, "Ingredient token endpoint rejected client authentication.");
                }

                if (!response.IsSuccessStatusCode)
                {
                    throw new IngredientDependencyException(IngredientDependencyFailure.Unavailable, $"Ingredient token endpoint returned {(int)response.StatusCode}.");
                }

                TokenResponse? token;
                try
                {
                    token = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken: cancellationToken);
                }
                catch (System.Text.Json.JsonException exception)
                {
                    throw new IngredientDependencyException(IngredientDependencyFailure.InvalidResponse, "Ingredient token endpoint returned malformed JSON.", exception);
                }

                if (token is null || string.IsNullOrWhiteSpace(token.AccessToken) || token.ExpiresIn <= 0)
                {
                    throw new IngredientDependencyException(IngredientDependencyFailure.InvalidResponse, "Ingredient token endpoint response is incomplete.");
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
