using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace DailyMealPlan.Api.Clients;

public sealed class ClientCredentialsDailyMealPlanTokenProvider(
    HttpClient httpClient,
    IOptions<DailyMealPlanDependencyOptions> options,
    TimeProvider timeProvider) : IDailyMealPlanAccessTokenProvider
{
    private static readonly HashSet<string> AllowedScopes = new(StringComparer.Ordinal)
    {
        "ingredients.read",
        "recipes.read"
    };

    private readonly SemaphoreSlim tokenLock = new(1, 1);
    private readonly ConcurrentDictionary<string, CachedToken> cachedTokens = new(StringComparer.Ordinal);

    public async Task<string> GetAccessTokenAsync(string scope, CancellationToken cancellationToken = default)
    {
        if (!AllowedScopes.Contains(scope))
        {
            throw new ArgumentException("The requested dependency scope is not allowed.", nameof(scope));
        }

        if (TryGetCachedToken(scope, out var cachedToken))
        {
            return cachedToken;
        }

        await tokenLock.WaitAsync(cancellationToken);
        try
        {
            if (TryGetCachedToken(scope, out cachedToken))
            {
                return cachedToken;
            }

            var settings = options.Value;
            if (string.IsNullOrWhiteSpace(settings.ClientId) || string.IsNullOrWhiteSpace(settings.ClientSecret))
            {
                throw new LookupDependencyFailureException(
                    LookupDependencyFailure.AuthenticationRejected,
                    "The DailyMealPlan service identity is not configured.");
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, settings.TokenEndpoint)
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials",
                    ["client_id"] = settings.ClientId,
                    ["client_secret"] = settings.ClientSecret,
                    ["scope"] = scope
                })
            };

            HttpResponseMessage response;
            try
            {
                response = await httpClient.SendAsync(request, cancellationToken);
            }
            catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
            {
                throw new LookupUnavailableException("identity provider", 0, exception);
            }
            catch (HttpRequestException exception)
            {
                throw new LookupUnavailableException("identity provider", 0, exception);
            }

            using (response)
            {
                if (response.StatusCode == HttpStatusCode.Unauthorized)
                {
                    throw new LookupDependencyFailureException(
                        LookupDependencyFailure.AuthenticationRejected,
                        "The identity provider rejected the DailyMealPlan service identity.");
                }

                if (response.StatusCode == HttpStatusCode.Forbidden)
                {
                    throw new LookupDependencyFailureException(
                        LookupDependencyFailure.AuthorizationRejected,
                        "The identity provider denied the requested dependency scope.");
                }

                if ((int)response.StatusCode >= 500
                    || response.StatusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests)
                {
                    throw new LookupUnavailableException(
                        "identity provider",
                        0,
                        new HttpRequestException($"Token endpoint returned HTTP {(int)response.StatusCode}."));
                }

                if (!response.IsSuccessStatusCode)
                {
                    throw new LookupDependencyFailureException(
                        LookupDependencyFailure.InvalidResponse,
                        $"Token endpoint returned unexpected HTTP {(int)response.StatusCode}.");
                }

                TokenResponse? token;
                try
                {
                    token = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken: cancellationToken);
                }
                catch (JsonException exception)
                {
                    throw new LookupDependencyFailureException(
                        LookupDependencyFailure.InvalidResponse,
                        "Token endpoint returned malformed JSON.",
                        exception);
                }
                catch (IOException exception)
                {
                    throw new LookupUnavailableException("identity provider", 0, exception);
                }
                catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new LookupUnavailableException("identity provider", 0, exception);
                }

                if (token is null || string.IsNullOrWhiteSpace(token.AccessToken) || token.ExpiresIn <= 0)
                {
                    throw new LookupDependencyFailureException(
                        LookupDependencyFailure.InvalidResponse,
                        "Token endpoint returned an incomplete response.");
                }

                cachedToken = token.AccessToken;
                cachedTokens[scope] = new CachedToken(cachedToken, timeProvider.GetUtcNow().AddSeconds(token.ExpiresIn));
                return cachedToken;
            }
        }
        finally
        {
            tokenLock.Release();
        }
    }

    private bool TryGetCachedToken(string scope, out string token)
    {
        if (cachedTokens.TryGetValue(scope, out var cached)
            && cached.ExpiresAt > timeProvider.GetUtcNow().AddSeconds(30))
        {
            token = cached.Value;
            return true;
        }

        token = string.Empty;
        return false;
    }

    private sealed record CachedToken(string Value, DateTimeOffset ExpiresAt);

    private sealed class TokenResponse
    {
        [JsonPropertyName("access_token")]
        public string AccessToken { get; init; } = string.Empty;

        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; init; }
    }
}
