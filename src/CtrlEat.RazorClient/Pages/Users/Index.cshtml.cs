using System.Security.Claims;
using CtrlEat.RazorClient.Models;
using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CtrlEat.RazorClient.Pages.Users;

public sealed class IndexModel(UserApiClient apiClient) : PageModel
{
    private const long MaximumPictureSizeBytes = 5 * 1024 * 1024;

    public UserProfileResponse? Profile { get; private set; }

    public string? Error { get; private set; }

    public bool SignInRequired { get; private set; }

    public string? DisplayName => User.FindFirst("preferred_username")?.Value
        ?? User.FindFirst(ClaimTypes.Name)?.Value
        ?? User.FindFirst("name")?.Value;

    public string? Email => User.FindFirst(ClaimTypes.Email)?.Value
        ?? User.FindFirst("email")?.Value;

    [TempData]
    public string? Success { get; set; }

    [BindProperty]
    public int? CalorieGoal { get; set; }

    [BindProperty]
    public IFormFile? ProfilePictureFile { get; set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        await LoadProfileAsync(cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnGetProfilePictureAsync(CancellationToken cancellationToken)
    {
        SetPrivateImageHeaders();
        try
        {
            var picture = await apiClient.GetProfilePictureAsync(cancellationToken);
            return picture is null
                ? NotFound()
                : File(picture.Content, picture.ContentType);
        }
        catch (UserApiException exception)
        {
            return StatusCode(exception.StatusCode);
        }
    }

    public async Task<IActionResult> OnPostUpdateCalorieGoalAsync(CancellationToken cancellationToken)
    {
        if (CalorieGoal is not > 0)
        {
            ModelState.AddModelError(nameof(CalorieGoal), "Enter a positive whole number of calories.");
            await LoadProfileAsync(cancellationToken);
            return Page();
        }

        try
        {
            var profile = await apiClient.UpdateCalorieGoalAsync(CalorieGoal!.Value, cancellationToken);
            Success = $"Daily calorie goal saved: {profile.CalorieGoal} calories.";
            return RedirectToPage();
        }
        catch (UserApiException exception)
        {
            SetApiError(exception);
            if (!SignInRequired)
            {
                await LoadProfileAsync(cancellationToken);
            }
            return Page();
        }
    }

    public async Task<IActionResult> OnPostUploadProfilePictureAsync(CancellationToken cancellationToken)
    {
        if (!TryValidatePicture(ProfilePictureFile))
        {
            await LoadProfileAsync(cancellationToken);
            return Page();
        }

        try
        {
            await using var content = ProfilePictureFile!.OpenReadStream();
            await apiClient.UploadProfilePictureAsync(
                content,
                ProfilePictureFile.FileName,
                ProfilePictureFile.ContentType,
                cancellationToken);
            Success = "Profile picture updated.";
            return RedirectToPage();
        }
        catch (UserApiException exception)
        {
            SetApiError(exception);
            if (!SignInRequired)
            {
                await LoadProfileAsync(cancellationToken);
            }
            return Page();
        }
    }

    private async Task LoadProfileAsync(CancellationToken cancellationToken)
    {
        try
        {
            Profile = await apiClient.GetProfileAsync(cancellationToken);
            CalorieGoal ??= Profile.CalorieGoal;
        }
        catch (UserApiException exception)
        {
            if (Error is null)
            {
                SetApiError(exception);
            }
        }
    }

    private void SetApiError(UserApiException exception)
    {
        Error = exception.Message;
        SignInRequired = exception.StatusCode == StatusCodes.Status401Unauthorized;
    }

    private bool TryValidatePicture(IFormFile? file)
    {
        if (file is null || file.Length == 0)
        {
            ModelState.AddModelError(nameof(ProfilePictureFile), "Choose a profile picture to upload.");
            return false;
        }

        if (file.Length > MaximumPictureSizeBytes)
        {
            ModelState.AddModelError(nameof(ProfilePictureFile), "Choose an image that is no larger than 5 MiB.");
            return false;
        }

        var contentType = file.ContentType.Split(';', 2)[0].Trim();
        if (!new[] { "image/jpeg", "image/png", "image/webp" }
                .Contains(contentType, StringComparer.OrdinalIgnoreCase))
        {
            ModelState.AddModelError(nameof(ProfilePictureFile), "Choose a JPEG, PNG, or WebP image.");
            return false;
        }

        return ModelState.IsValid;
    }

    private void SetPrivateImageHeaders()
    {
        Response.Headers.CacheControl = "private, no-store, no-cache, max-age=0";
        Response.Headers.Pragma = "no-cache";
        Response.Headers.Expires = "0";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
    }
}
