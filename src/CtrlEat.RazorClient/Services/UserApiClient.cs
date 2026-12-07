using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CtrlEat.RazorClient.Models;
using Microsoft.AspNetCore.Authentication;

namespace CtrlEat.RazorClient.Services;

public sealed class UserApiClient(
    IHttpClientFactory httpClientFactory,
    IHttpContextAccessor httpContextAccessor)
{
    public Task<UserProfileResponse> GetProfileAsync(CancellationToken cancellationToken) =>
        SendAsync<UserProfileResponse>(HttpMethod.Get, "api/users/me", null, cancellationToken);

    public Task<UserProfileResponse> UpdateCalorieGoalAsync(
        int calorieGoal,
        CancellationToken cancellationToken) =>
        SendAsync<UserProfileResponse>(
            HttpMethod.Put,
            "api/users/me/calorie-goal",
            new UpdateCalorieGoalRequest { CalorieGoal = calorieGoal },
            cancellationToken);

    public async Task<ProfilePictureResponse> UploadProfilePictureAsync(
        Stream content,
        string fileName,
        string contentType,
        CancellationToken cancellationToken)
    {
        using var multipart = new MultipartFormDataContent();
        var fileContent = new StreamContent(content);
        if (!MediaTypeHeaderValue.TryParse(contentType, out var mediaType))
        {
            throw new UserApiException(400, "Choose a valid JPEG, PNG, or WebP profile picture.");
        }
        if (mediaType.MediaType?.ToLowerInvariant() is not ("image/jpeg" or "image/png" or "image/webp"))
        {
            throw new UserApiException(400, "Only JPEG, PNG, and WebP profile pictures are supported.");
        }

        fileContent.Headers.ContentType = mediaType;
        multipart.Add(fileContent, "file", Path.GetFileName(fileName));
        return await SendAsync<ProfilePictureResponse>(
            HttpMethod.Put,
            "api/users/me/profile-picture",
            multipart,
            cancellationToken);
    }

    public async Task<UserProfilePicture?> GetProfilePictureAsync(CancellationToken cancellationToken)
    {
        using var response = await SendAsync(
            HttpMethod.Get,
            "api/users/me/profile-picture",
            null,
            cancellationToken,
            "image/jpeg, image/png, image/webp");
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        if (!response.IsSuccessStatusCode)
        {
            throw await UserApiException.CreateAsync(response);
        }

        var contentType = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant();
        if (contentType is not ("image/jpeg" or "image/png" or "image/webp"))
        {
            throw new UserApiException(502, "The User API returned an unsupported profile picture.");
        }

        return new UserProfilePicture(
            await response.Content.ReadAsByteArrayAsync(cancellationToken),
            contentType);
    }

    private async Task<T> SendAsync<T>(
        HttpMethod method,
        string uri,
        object? body,
        CancellationToken cancellationToken)
    {
        using var response = await SendAsync(method, uri, body, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw await UserApiException.CreateAsync(response);
        }

        try
        {
            return await response.Content.ReadFromJsonAsync<T>(cancellationToken)
                ?? throw new UserApiException(502, "The User API returned an empty response.");
        }
        catch (JsonException exception)
        {
            throw new UserApiException(502, "The User API returned an invalid response.", exception);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method,
        string uri,
        object? body,
        CancellationToken cancellationToken,
        string? accept = null)
    {
        var token = httpContextAccessor.HttpContext is { } context
            ? await context.GetTokenAsync("access_token")
            : null;
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new UserApiException(401, "Your session has expired. Sign in again.");
        }

        using var request = new HttpRequestMessage(method, uri)
        {
            Content = body switch
            {
                HttpContent content => content,
                null => null,
                _ => JsonContent.Create(body)
            }
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd(accept ?? "application/json");

        try
        {
            return await httpClientFactory.CreateClient("UserApi").SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new UserApiException(503, "The User API is unavailable.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new UserApiException(503, "The User API timed out.", exception);
        }
    }
}

public sealed class UserApiException(int statusCode, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public int StatusCode { get; } = statusCode;

    public static async Task<UserApiException> CreateAsync(HttpResponseMessage response)
    {
        var detail = await response.Content.ReadAsStringAsync();
        var message = TryGetErrorMessage(detail);
        var userMessage = response.StatusCode switch
        {
            HttpStatusCode.BadRequest => message ?? "The User request is invalid.",
            HttpStatusCode.Unauthorized => "Your session is no longer authorized. Sign in again.",
            HttpStatusCode.Forbidden => "Your account is not allowed to perform this action.",
            HttpStatusCode.NotFound => message ?? "The requested User profile resource was not found.",
            HttpStatusCode.BadGateway => message ?? "A User API dependency is unavailable.",
            HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout => message ?? "The User API is temporarily unavailable.",
            _ => message ?? $"The API returned HTTP {(int)response.StatusCode}."
        };
        return new UserApiException((int)response.StatusCode, userMessage);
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
                {
                    return value.GetString();
                }
            }
        }
        catch (JsonException) { }
        return null;
    }
}
