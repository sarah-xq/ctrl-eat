using CtrlEat.RazorClient.Models;
using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CtrlEat.RazorClient.Pages.Recipes;

public abstract class FormModel(IngredientApiClient ingredientApi) : PageModel
{
    [BindProperty] public RecipeEditorInput Input { get; set; } = new() { Ingredients = [new()] };
    public RecipeRequest? PreparedRequest { get; private set; }
    public IReadOnlyList<IngredientResponse>? AvailableIngredients { get; private set; }
    public HashSet<int> MissingIngredientIds { get; } = [];
    public string? ErrorMessage { get; protected set; }
    public string? IngredientOptionsError { get; private set; }
    public bool Loaded { get; protected set; } = true;
    public string SubmitLabel { get; protected set; } = "Save";

    protected async Task LoadIngredientOptionsAsync(CancellationToken cancellationToken)
    {
        AvailableIngredients = null;
        IngredientOptionsError = null;
        try
        {
            AvailableIngredients = await ingredientApi.SearchAsync(null, null, cancellationToken);
            var availableIds = AvailableIngredients.Select(ingredient => ingredient.Id).ToHashSet();
            foreach (var row in Input.Ingredients.Where(row => row.IngredientId > 0))
                if (!availableIds.Contains(row.IngredientId)) MissingIngredientIds.Add(row.IngredientId);
        }
        catch (IngredientApiException exception)
        {
            IngredientOptionsError = exception.StatusCode is 502 or 503
                ? $"Ingredient availability could not be checked because the Ingredient service is temporarily unavailable. {exception.Message}"
                : exception.Message;
        }
    }

    protected bool PrepareInput()
    {
        Input ??= new RecipeEditorInput();
        Input.Ingredients ??= [];
        Input.Name = (Input.Name ?? string.Empty).Trim();
        Input.Author = string.IsNullOrWhiteSpace(Input.Author) ? null : Input.Author.Trim();
        Input.Description ??= string.Empty;

        if (string.IsNullOrWhiteSpace(Input.Name)) ModelState.AddModelError("Input.Name", "Recipe name is required.");
        if (Input.TotalTimeMinutes <= 0) ModelState.AddModelError("Input.TotalTimeMinutes", "Total time must be greater than zero.");
        if (Input.CookTimeMinutes < 0) ModelState.AddModelError("Input.CookTimeMinutes", "Cook time cannot be negative.");
        if (Input.CookTimeMinutes > Input.TotalTimeMinutes) ModelState.AddModelError("Input.CookTimeMinutes", "Cook time cannot exceed total time.");

        var activeRows = Input.Ingredients
            .Select((row, index) => (row, index))
            .Where(item => !IsEmpty(item.row))
            .ToList();
        if (activeRows.Count == 0)
            ModelState.AddModelError("Input.Ingredients", "Add at least one ingredient to the recipe.");

        var seenIngredientIds = new HashSet<int>();
        var availableIds = AvailableIngredients?.Select(ingredient => ingredient.Id).ToHashSet();
        foreach (var (row, index) in activeRows)
        {
            if (row.IngredientId <= 0)
                ModelState.AddModelError($"Input.Ingredients[{index}].IngredientId", "Select an ingredient.");
            else
            {
                if (!seenIngredientIds.Add(row.IngredientId))
                    ModelState.AddModelError($"Input.Ingredients[{index}].IngredientId", "An ingredient can only be added once.");
                if (availableIds is not null && !availableIds.Contains(row.IngredientId))
                {
                    MissingIngredientIds.Add(row.IngredientId);
                    ModelState.AddModelError($"Input.Ingredients[{index}].IngredientId", $"Ingredient #{row.IngredientId} is missing. Remove or replace it.");
                }
            }
            if (row.Quantity <= 0)
                ModelState.AddModelError($"Input.Ingredients[{index}].Quantity", "Quantity must be greater than zero.");
            row.Unit = (row.Unit ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(row.Unit))
                ModelState.AddModelError($"Input.Ingredients[{index}].Unit", "Unit is required.");
        }

        if (!ModelState.IsValid) return false;
        PreparedRequest = new RecipeRequest
        {
            Name = Input.Name,
            Author = Input.Author,
            TotalTimeMinutes = Input.TotalTimeMinutes,
            CookTimeMinutes = Input.CookTimeMinutes,
            Description = Input.Description,
            Ingredients = activeRows.Select(item => new RecipeIngredientRequest
            {
                IngredientId = item.row.IngredientId,
                Quantity = item.row.Quantity,
                Unit = item.row.Unit
            }).ToList()
        };
        return true;
    }

    protected void SetInput(RecipeResponse recipe)
    {
        Input = new RecipeEditorInput
        {
            Name = recipe.Name,
            Author = recipe.Author,
            TotalTimeMinutes = recipe.TotalTimeMinutes,
            CookTimeMinutes = recipe.CookTimeMinutes,
            Description = recipe.Description,
            Ingredients = recipe.Ingredients.Select(ingredient => new RecipeIngredientEditorInput
            {
                IngredientId = ingredient.IngredientId,
                Quantity = ingredient.Quantity,
                Unit = ingredient.Unit
            }).ToList()
        };
        if (Input.Ingredients.Count == 0) Input.Ingredients.Add(new RecipeIngredientEditorInput());
        foreach (var ingredient in recipe.Ingredients.Where(ingredient => !ingredient.IngredientAvailable))
            MissingIngredientIds.Add(ingredient.IngredientId);
    }

    private static bool IsEmpty(RecipeIngredientEditorInput row) =>
        row.IngredientId <= 0 && row.Quantity == 0 && string.IsNullOrWhiteSpace(row.Unit);
}

public sealed class RecipeEditorInput
{
    public string Name { get; set; } = string.Empty;
    public string? Author { get; set; }
    public int TotalTimeMinutes { get; set; }
    public int CookTimeMinutes { get; set; }
    public string Description { get; set; } = string.Empty;
    public List<RecipeIngredientEditorInput> Ingredients { get; set; } = [];
}

public sealed class RecipeIngredientEditorInput
{
    public int IngredientId { get; set; }
    public decimal Quantity { get; set; }
    public string Unit { get; set; } = string.Empty;
}