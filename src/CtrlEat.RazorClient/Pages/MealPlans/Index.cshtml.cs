using System.Net;
using CtrlEat.RazorClient.Models;
using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CtrlEat.RazorClient.Pages.MealPlans;

public sealed class IndexModel(DailyMealPlanApiClient apiClient, RecipeApiClient recipeApi) : PageModel
{
    public IReadOnlyList<DailyMealPlanResponse> Plans { get; private set; } = [];
    public IReadOnlyDictionary<int, string> RecipeNames { get; private set; } = new Dictionary<int, string>();

    [BindProperty(SupportsGet = true)]
    public DateOnly? Date { get; set; }

    public string? Error { get; private set; }
    public string? RecipeOptionsError { get; private set; }

    public string GetRecipeName(int? recipeId)
    {
        if (!recipeId.HasValue) return "Not selected";
        return RecipeNames.TryGetValue(recipeId.Value, out var name) ? name : "Unavailable recipe";
    }

    public static string FormatSnackQuantity(decimal quantity) => quantity.ToString("0.##");

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        try
        {
            Plans = await apiClient.ListAsync(Date, cancellationToken);
            await LoadRecipeNamesAsync(cancellationToken);
            return Page();
        }
        catch (DailyMealPlanApiException exception)
        {
            return HandleApiError(exception);
        }
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, CancellationToken cancellationToken)
    {
        try
        {
            await apiClient.DeleteAsync(id, cancellationToken);
            return RedirectToPage(new { date = Date?.ToString("yyyy-MM-dd") });
        }
        catch (DailyMealPlanApiException exception)
        {
            if (exception.StatusCode == (int)HttpStatusCode.Unauthorized)
            {
                Error = exception.Message;
                return Page();
            }

            Error = exception.StatusCode == (int)HttpStatusCode.Forbidden
                ? "You are not allowed to delete this meal plan."
                : exception.Message;
            await LoadPlansAsync(cancellationToken);
            return Page();
        }
    }

    private async Task LoadPlansAsync(CancellationToken cancellationToken)
    {
        try
        {
            Plans = await apiClient.ListAsync(Date, cancellationToken);
            await LoadRecipeNamesAsync(cancellationToken);
        }
        catch (DailyMealPlanApiException exception)
        {
            Error = exception.Message;
        }
    }

    private async Task LoadRecipeNamesAsync(CancellationToken cancellationToken)
    {
        try
        {
            var recipes = await recipeApi.SearchAsync(null, null, cancellationToken);
            RecipeNames = recipes.ToDictionary(recipe => recipe.Id, recipe => recipe.Name);
        }
        catch (RecipeApiException exception)
        {
            RecipeNames = new Dictionary<int, string>();
            RecipeOptionsError = exception.Message;
        }
    }

    private IActionResult HandleApiError(DailyMealPlanApiException exception)
    {
        if (exception.StatusCode == (int)HttpStatusCode.Unauthorized)
        {
            Error = exception.Message;
            return Page();
        }

        Error = exception.StatusCode == (int)HttpStatusCode.Forbidden
            ? "Your account does not have permission to read meal plans."
            : exception.Message;
        return Page();
    }

}