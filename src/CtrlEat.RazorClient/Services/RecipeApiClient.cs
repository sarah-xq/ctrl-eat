using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CtrlEat.RazorClient.Models;
using Microsoft.AspNetCore.Authentication;

namespace CtrlEat.RazorClient.Services;

public sealed class RecipeApiClient(
    IHttpClientFactory httpClientFactory,
    IHttpContextAccessor httpContextAccessor)
{
    public Task<IReadOnlyList<RecipeResponse>> SearchAsync(
        string? name,
        string? author,
        CancellationToken cancellationToken) =>
        SendAsync<IReadOnlyList<RecipeResponse>>(HttpMethod.Get,
            $"api/Recipes?name={Uri.EscapeDataString(name ?? string.Empty)}&author={Uri.EscapeDataString(author ?? string.Empty)}",
            null, cancellationToken);

    public Task<RecipeResponse> GetAsync(int id, CancellationToken cancellationToken) =>
        SendAsync<RecipeResponse>(HttpMethod.Get, $"api/Recipes/{id}", null, cancellationToken);

    public Task<RecipeResponse> CreateAsync(RecipeRequest request, CancellationToken cancellationToken) =>
        SendAsync<RecipeResponse>(HttpMethod.Post, "api/Recipes", request, cancellationToken);

    public Task<RecipeResponse> UpdateAsync(int id, RecipeRequest request, CancellationToken cancellationToken) =>
        SendAsync<RecipeResponse>(HttpMethod.Put, $"api/Recipes/{id}", request, cancellationToken);

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Delete, $"api/Recipes/{id}", null, cancellationToken);
        if (response.IsSuccessStatusCode) return;
        throw await RecipeApiException.CreateAsync(response);
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string uri, object? body, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(method, uri, body, cancellationToken);
        if (!response.IsSuccessStatusCode) throw await RecipeApiException.CreateAsync(response);
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken)
            ?? throw new RecipeApiException(502, "The Recipe API returned an empty response.");
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string uri, object? body, CancellationToken cancellationToken)
    {
        var token = httpContextAccessor.HttpContext is { } context ? await context.GetTokenAsync("access_token") : null;
        if (string.IsNullOrWhiteSpace(token))
            throw new RecipeApiException(401, "Your session has expired. Sign in again.");

        using var request = new HttpRequestMessage(method, uri)
        {
            Content = body is null ? null : JsonContent.Create(body)
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        try
        {
            return await httpClientFactory.CreateClient("RecipeApi").SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new RecipeApiException(503, "The Recipe API is unavailable.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new RecipeApiException(503, "The Recipe API timed out.", exception);
        }
    }
}

public sealed class RecipeApiException(int statusCode, string message, Exception? inner = null) : Exception(message, inner)
{
    public int StatusCode { get; } = statusCode;

    public static async Task<RecipeApiException> CreateAsync(HttpResponseMessage response)
    {
        var detail = await response.Content.ReadAsStringAsync();
        var message = TryGetErrorMessage(detail);
        var userMessage = response.StatusCode switch
        {
            HttpStatusCode.BadRequest when message?.Contains("Referenced ingredient was not found", StringComparison.OrdinalIgnoreCase) == true =>
                "A referenced ingredient is missing. Remove or replace it and try again.",
            HttpStatusCode.BadRequest => message ?? "The Recipe request is invalid. Check the recipe fields and ingredients.",
            HttpStatusCode.Unauthorized => "Your session is no longer authorized. Sign in again.",
            HttpStatusCode.Forbidden => "Your account is not allowed to perform this action. Check that the required Recipe permission is assigned.",
            HttpStatusCode.NotFound => "The recipe was not found. It may have already been deleted.",
            HttpStatusCode.BadGateway => message ?? "The Recipe API could not validate its Ingredient service dependency.",
            HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout => message ?? "The Recipe API or its Ingredient service dependency is temporarily unavailable.",
            _ => message ?? $"The API returned HTTP {(int)response.StatusCode}."
        };
        return new RecipeApiException((int)response.StatusCode, userMessage);
    }

    private static string? TryGetErrorMessage(string responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody)) return null;
        try
        {
            using var document = JsonDocument.Parse(responseBody);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return null;
            foreach (var name in new[] { "error", "title", "detail" })
            {
                if (document.RootElement.TryGetProperty(name, out var value)
                    && value.ValueKind == JsonValueKind.String)
                    return value.GetString();
            }
        }
        catch (JsonException) { }
        return null;
    }
}