using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CtrlEat.RazorClient.Models;
using Microsoft.AspNetCore.Authentication;

namespace CtrlEat.RazorClient.Services;

public sealed class DailyMealPlanApiClient(
    IHttpClientFactory httpClientFactory,
    IHttpContextAccessor httpContextAccessor)
{
    public Task<IReadOnlyList<DailyMealPlanResponse>> ListAsync(
        DateOnly? date,
        CancellationToken cancellationToken) =>
        SendAsync<IReadOnlyList<DailyMealPlanResponse>>(
            HttpMethod.Get,
            date.HasValue
                ? $"api/daily-meal-plans?date={Uri.EscapeDataString(date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))}"
                : "api/daily-meal-plans",
            null,
            cancellationToken);

    public Task<DailyMealPlanResponse> GetAsync(int id, CancellationToken cancellationToken) =>
        SendAsync<DailyMealPlanResponse>(HttpMethod.Get, $"api/daily-meal-plans/{id}", null, cancellationToken);

    public Task<DailyMealPlanResponse> CreateAsync(DailyMealPlanRequest request, CancellationToken cancellationToken) =>
        SendAsync<DailyMealPlanResponse>(HttpMethod.Post, "api/daily-meal-plans", request, cancellationToken);

    public Task<DailyMealPlanResponse> UpdateAsync(int id, DailyMealPlanRequest request, CancellationToken cancellationToken) =>
        SendAsync<DailyMealPlanResponse>(HttpMethod.Put, $"api/daily-meal-plans/{id}", request, cancellationToken);

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Delete, $"api/daily-meal-plans/{id}", null, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw await DailyMealPlanApiException.CreateAsync(response);
        }
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string uri, object? body, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(method, uri, body, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw await DailyMealPlanApiException.CreateAsync(response);
        }

        return await response.Content.ReadFromJsonAsync<T>(cancellationToken)
            ?? throw new DailyMealPlanApiException(502, "The Daily Meal Plan API returned an empty response.");
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string uri,
        object? body,
        CancellationToken cancellationToken)
    {
        var token = httpContextAccessor.HttpContext is { } context
            ? await context.GetTokenAsync("access_token")
            : null;
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new DailyMealPlanApiException(401, "Your session has expired. Sign in again.");
        }

        using var request = new HttpRequestMessage(method, uri)
        {
            Content = body is null ? null : JsonContent.Create(body)
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        try
        {
            return await httpClientFactory.CreateClient("DailyMealPlanApi").SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new DailyMealPlanApiException(503, "The Daily Meal Plan API is unavailable.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new DailyMealPlanApiException(503, "The Daily Meal Plan API timed out.", exception);
        }
    }
}

public sealed class DailyMealPlanApiException(int statusCode, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public int StatusCode { get; } = statusCode;

    public static async Task<DailyMealPlanApiException> CreateAsync(HttpResponseMessage response)
    {
        var detail = await response.Content.ReadAsStringAsync();
        var message = TryGetErrorMessage(detail);
        if (TryGetField(detail) is { Length: > 0 } field && message is not null)
        {
            message = $"{field}: {message}";
        }

        var userMessage = response.StatusCode switch
        {
            HttpStatusCode.BadRequest => message ?? "The meal plan request is invalid.",
            HttpStatusCode.Unauthorized => "Your session is no longer authorized. Sign in again.",
            HttpStatusCode.Forbidden => "Your account is not allowed to perform this action.",
            HttpStatusCode.NotFound => "The meal plan was not found.",
            HttpStatusCode.BadGateway => message ?? "A dependency service returned an invalid response.",
            HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout => message ?? "The Daily Meal Plan API or a lookup service is unavailable.",
            _ => message ?? $"The API returned HTTP {(int)response.StatusCode}."
        };
        return new DailyMealPlanApiException((int)response.StatusCode, userMessage);
    }

    private static string? TryGetErrorMessage(string responseBody) => TryGetProperty(responseBody, "error")
        ?? TryGetProperty(responseBody, "title")
        ?? TryGetProperty(responseBody, "detail");

    private static string? TryGetField(string responseBody) => TryGetProperty(responseBody, "field");

    private static string? TryGetProperty(string responseBody, string propertyName)
    {
        if (string.IsNullOrWhiteSpace(responseBody)) return null;
        try
        {
            using var document = JsonDocument.Parse(responseBody);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(propertyName, out var value)
                && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString();
            }
        }
        catch (JsonException) { }
        return null;
    }
}