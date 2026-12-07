using System.Net;
using CtrlEat.RazorClient.Models;
using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CtrlEat.RazorClient.Pages.MealPlans;

public sealed class EditModel(
    DailyMealPlanApiClient apiClient,
    IngredientApiClient ingredientApi,
    RecipeApiClient recipeApi) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public int? Id { get; set; }

    [BindProperty]
    public EditorInput Input { get; set; } = new() { Date = DateOnly.FromDateTime(DateTime.Today) };

    public string? Error { get; private set; }
    public string? IngredientOptionsError { get; private set; }
    public string? RecipeOptionsError { get; private set; }
    public bool LoadFailed { get; private set; }
    public bool IsEditing => Id.HasValue;
    public IReadOnlyList<IngredientResponse> AvailableIngredients { get; private set; } = [];
    public IReadOnlyList<RecipeResponse> AvailableRecipes { get; private set; } = [];
    private HashSet<int> availableIngredientIds = [];
    private HashSet<int> availableRecipeIds = [];
    private bool ingredientOptionsLoaded;
    private bool recipeOptionsLoaded;
    private readonly Dictionary<int, string> retainedIngredientNames = [];
    private readonly Dictionary<int, string> retainedRecipeNames = [];

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (Id.HasValue)
        {
            try
            {
                var plan = await apiClient.GetAsync(Id.Value, cancellationToken);
                Input = EditorInput.FromResponse(plan);
                foreach (var snack in plan.Snacks.Where(snack => !string.IsNullOrWhiteSpace(snack.Name)))
                {
                    (snack.IsRecipe ? retainedRecipeNames : retainedIngredientNames)[snack.ItemId] = snack.Name!;
                }
            }
            catch (DailyMealPlanApiException exception)
            {
                LoadFailed = true;
                Error = exception.StatusCode == (int)HttpStatusCode.Forbidden
                    ? "You are not allowed to read this meal plan."
                    : exception.Message;
                return Page();
            }
        }

        await LoadSelectionOptionsAsync(cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        Input ??= new EditorInput();
        Input.Snacks ??= [];
        await LoadSelectionOptionsAsync(cancellationToken);
        ValidateInput();
        if (!ModelState.IsValid)
        {
            return Page();
        }

        var request = Input.ToRequest();
        try
        {
            if (Id.HasValue)
            {
                await apiClient.UpdateAsync(Id.Value, request, cancellationToken);
            }
            else
            {
                await apiClient.CreateAsync(request, cancellationToken);
            }

            return RedirectToPage("/MealPlans/Index");
        }
        catch (DailyMealPlanApiException exception)
        {
            if (exception.StatusCode == (int)HttpStatusCode.Unauthorized)
            {
                Error = exception.Message;
                ModelState.AddModelError(string.Empty, Error);
                return Page();
            }

            Error = exception.StatusCode == (int)HttpStatusCode.Forbidden
                ? "You are not allowed to change this meal plan."
                : exception.Message;
            ModelState.AddModelError(string.Empty, Error);
            return Page();
        }
    }

    private void ValidateInput()
    {
        if (Input.Date == default)
        {
            ModelState.AddModelError("Input.Date", "A date is required.");
        }

        ValidateOptionalRecipe(Input.BreakfastRecipeId, "Input.BreakfastRecipeId");
        ValidateOptionalRecipe(Input.LunchRecipeId, "Input.LunchRecipeId");
        ValidateOptionalRecipe(Input.DinnerRecipeId, "Input.DinnerRecipeId");

        for (var index = 0; index < Input.Snacks.Count; index++)
        {
            var snack = Input.Snacks[index];
            if (snack.ItemId <= 0)
            {
                ModelState.AddModelError($"Input.Snacks[{index}].ItemId", "Select an ingredient or recipe.");
            }
            else if (snack.IsRecipe && recipeOptionsLoaded && !availableRecipeIds.Contains(snack.ItemId))
            {
                ModelState.AddModelError($"Input.Snacks[{index}].ItemId", "Select an available recipe.");
            }
            else if (!snack.IsRecipe && ingredientOptionsLoaded && !availableIngredientIds.Contains(snack.ItemId))
            {
                ModelState.AddModelError($"Input.Snacks[{index}].ItemId", "Select an available ingredient.");
            }

            if (Input.Snacks[index].Quantity <= 0)
            {
                ModelState.AddModelError(
                    $"Input.Snacks[{index}].Quantity",
                    "Quantity must be greater than zero.");
            }
        }
    }

    private void ValidateOptionalRecipe(int? recipeId, string modelStateKey)
    {
        if (recipeId.HasValue && recipeOptionsLoaded && !availableRecipeIds.Contains(recipeId.Value))
        {
            ModelState.AddModelError(modelStateKey, "Select an available recipe or leave the meal unselected.");
        }
    }

    private async Task LoadSelectionOptionsAsync(CancellationToken cancellationToken)
    {
        var recipes = new List<RecipeResponse>();
        var ingredients = new List<IngredientResponse>();
        recipeOptionsLoaded = false;
        ingredientOptionsLoaded = false;
        RecipeOptionsError = null;
        IngredientOptionsError = null;

        try
        {
            recipes = (await recipeApi.SearchAsync(null, null, cancellationToken)).ToList();
            availableRecipeIds = recipes.Select(recipe => recipe.Id).ToHashSet();
            recipeOptionsLoaded = true;
        }
        catch (RecipeApiException exception)
        {
            RecipeOptionsError = exception.Message;
            availableRecipeIds = [];
        }

        try
        {
            ingredients = (await ingredientApi.SearchAsync(null, null, cancellationToken)).ToList();
            availableIngredientIds = ingredients.Select(ingredient => ingredient.Id).ToHashSet();
            ingredientOptionsLoaded = true;
        }
        catch (IngredientApiException exception)
        {
            IngredientOptionsError = exception.Message;
            availableIngredientIds = [];
        }

        var selectedRecipeIds = new[] { Input.BreakfastRecipeId, Input.LunchRecipeId, Input.DinnerRecipeId }
            .Where(id => id.HasValue).Select(id => id!.Value)
            .Concat(Input.Snacks.Where(snack => snack.IsRecipe).Select(snack => snack.ItemId))
            .Where(id => id > 0);
        foreach (var id in selectedRecipeIds.Distinct().Where(id => recipes.All(recipe => recipe.Id != id)))
        {
            var name = retainedRecipeNames.TryGetValue(id, out var retainedName) ? retainedName : $"Unavailable recipe #{id}";
            recipes.Add(new RecipeResponse { Id = id, Name = name });
        }

        var selectedIngredientIds = Input.Snacks.Where(snack => !snack.IsRecipe).Select(snack => snack.ItemId).Where(id => id > 0);
        foreach (var id in selectedIngredientIds.Distinct().Where(id => ingredients.All(ingredient => ingredient.Id != id)))
        {
            var name = retainedIngredientNames.TryGetValue(id, out var retainedName) ? retainedName : $"Unavailable ingredient #{id}";
            ingredients.Add(new IngredientResponse { Id = id, Name = name });
        }

        AvailableRecipes = recipes.OrderBy(recipe => recipe.Name).ToList();
        AvailableIngredients = ingredients.OrderBy(ingredient => ingredient.Name).ToList();
    }

}

public sealed class EditorInput
{
    public DateOnly Date { get; set; }
    public int? BreakfastRecipeId { get; set; }
    public int? LunchRecipeId { get; set; }
    public int? DinnerRecipeId { get; set; }
    public List<EditorSnackInput> Snacks { get; set; } = [];

    public DailyMealPlanRequest ToRequest() => new()
    {
        Date = Date,
        BreakfastRecipeId = BreakfastRecipeId,
        LunchRecipeId = LunchRecipeId,
        DinnerRecipeId = DinnerRecipeId,
        Snacks = Snacks.Select(snack => new PlanSnackRequest
        {
            IsRecipe = snack.IsRecipe,
            ItemId = snack.ItemId,
            Quantity = snack.Quantity,
            Unit = string.IsNullOrWhiteSpace(snack.Unit) ? null : snack.Unit.Trim()
        }).ToList()
    };

    public static EditorInput FromResponse(DailyMealPlanResponse response) => new()
    {
        Date = response.Date,
        BreakfastRecipeId = response.BreakfastRecipeId,
        LunchRecipeId = response.LunchRecipeId,
        DinnerRecipeId = response.DinnerRecipeId,
        Snacks = response.Snacks.Select(snack => new EditorSnackInput
        {
            IsRecipe = snack.IsRecipe,
            ItemId = snack.ItemId,
            Quantity = snack.Quantity,
            Unit = snack.Unit
        }).ToList()
    };
}

public sealed class EditorSnackInput
{
    public bool IsRecipe { get; set; }
    public int ItemId { get; set; }
    public decimal Quantity { get; set; } = 1;
    public string? Unit { get; set; }
}