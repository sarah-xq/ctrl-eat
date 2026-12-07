using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CtrlEat.RazorClient.Models;
using Microsoft.AspNetCore.Authentication;

namespace CtrlEat.RazorClient.Services;

public sealed class IngredientApiClient(
    IHttpClientFactory httpClientFactory,
    IHttpContextAccessor httpContextAccessor)
{
    public Task<IReadOnlyList<IngredientResponse>> SearchAsync(
        string? name,
        string? foodGroup,
        CancellationToken cancellationToken) =>
        SendAsync<IReadOnlyList<IngredientResponse>>(HttpMethod.Get,
            $"api/Ingredients?name={Uri.EscapeDataString(name ?? string.Empty)}&foodGroup={Uri.EscapeDataString(foodGroup ?? string.Empty)}",
            null, cancellationToken);

    public Task<IngredientResponse> GetAsync(int id, CancellationToken cancellationToken) =>
        SendAsync<IngredientResponse>(HttpMethod.Get, $"api/Ingredients/{id}", null, cancellationToken);

    public Task<IngredientResponse> CreateAsync(IngredientRequest request, CancellationToken cancellationToken) =>
        SendAsync<IngredientResponse>(HttpMethod.Post, "api/Ingredients", request, cancellationToken);

    public Task<IngredientResponse> UpdateAsync(int id, IngredientRequest request, CancellationToken cancellationToken) =>
        SendAsync<IngredientResponse>(HttpMethod.Put, $"api/Ingredients/{id}", request, cancellationToken);

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Delete, $"api/Ingredients/{id}", null, cancellationToken);
        if (response.IsSuccessStatusCode) return;
        throw await IngredientApiException.CreateAsync(response);
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string uri, object? body, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(method, uri, body, cancellationToken);
        if (!response.IsSuccessStatusCode) throw await IngredientApiException.CreateAsync(response);
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken)
            ?? throw new IngredientApiException(502, "The Ingredient API returned an empty response.");
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string uri, object? body, CancellationToken cancellationToken)
    {
        var token = httpContextAccessor.HttpContext is { } context ? await context.GetTokenAsync("access_token") : null;
        if (string.IsNullOrWhiteSpace(token))
            throw new IngredientApiException(401, "Your session has expired. Sign in again.");

        using var request = new HttpRequestMessage(method, uri)
        {
            Content = body is null ? null : JsonContent.Create(body)
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        try
        {
            return await httpClientFactory.CreateClient("IngredientApi").SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new IngredientApiException(503, "The Ingredient API is unavailable.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new IngredientApiException(503, "The Ingredient API timed out.", exception);
        }
    }
}

public sealed class IngredientApiException(int statusCode, string message, Exception? inner = null) : Exception(message, inner)
{
    public int StatusCode { get; } = statusCode;

    public static async Task<IngredientApiException> CreateAsync(HttpResponseMessage response)
    {
        var detail = await response.Content.ReadAsStringAsync();
        var message = TryGetErrorMessage(detail);
        return new IngredientApiException((int)response.StatusCode, response.StatusCode switch
        {
            HttpStatusCode.BadRequest => message ?? "The Ingredient request is invalid. Check the highlighted values.",
            HttpStatusCode.Unauthorized => "Your session is no longer authorized. Sign in again.",
            HttpStatusCode.Forbidden => "Your account is not allowed to perform this action. Check that the required Ingredient permission is assigned.",
            HttpStatusCode.NotFound => "The ingredient was not found. It may have already been deleted.",
            HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout =>
                "The Ingredient API is unavailable. Try again later.",
            _ => message ?? $"The API returned HTTP {(int)response.StatusCode}."
        });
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