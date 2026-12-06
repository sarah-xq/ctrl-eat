using CtrlEat.RazorClient.Models;
using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CtrlEat.RazorClient.Pages.GroceryLists;

public abstract class FormModel(IngredientApiClient ingredientApi) : PageModel
{
    [BindProperty] public GroceryListRequest Input { get; set; } = new() { Date = DateTime.Today };
    public string? ErrorMessage { get; protected set; }
    public bool Loaded { get; protected set; } = true;
    public string? IngredientOptionsError { get; private set; }
    public IReadOnlyList<IngredientResponse> AvailableIngredients { get; private set; } = [];
    public string SubmitLabel { get; protected set; } = "Save";
    private List<IngredientResponse> retainedIngredients = [];
    private HashSet<int> availableIngredientIds = [];
    private bool ingredientOptionsLoaded;

    protected async Task LoadIngredientOptionsAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<IngredientResponse> ingredients;
        ingredientOptionsLoaded = false;
        IngredientOptionsError = null;
        try
        {
            ingredients = await ingredientApi.SearchAsync(null, null, cancellationToken);
            availableIngredientIds = ingredients.Select(ingredient => ingredient.Id).ToHashSet();
            ingredientOptionsLoaded = true;
        }
        catch (IngredientApiException exception)
        {
            ingredients = [];
            availableIngredientIds = [];
            IngredientOptionsError = exception.Message;
        }

        var selectedIds = Input.IngredientIds ?? [];
        var options = ingredients.ToDictionary(ingredient => ingredient.Id);
        foreach (var ingredient in retainedIngredients)
        {
            if (selectedIds.Contains(ingredient.Id)) options.TryAdd(ingredient.Id, ingredient);
        }
        foreach (var id in selectedIds.Where(id => id > 0))
        {
            options.TryAdd(id, new IngredientResponse { Id = id, Name = $"Unavailable ingredient #{id}" });
        }
        AvailableIngredients = options.Values.OrderBy(ingredient => ingredient.Name).ToList();
    }

    protected bool PrepareInput()
    {
        Input ??= new GroceryListRequest();
        Input.IngredientIds ??= [];
        if (Input.Date == default)
        {
            ModelState.AddModelError("Input.Date", "Date is required.");
        }

        if (Input.IngredientIds.Any(id => id <= 0))
            ModelState.AddModelError("Input.IngredientIds", "Choose valid ingredients.");
        if (ingredientOptionsLoaded && Input.IngredientIds.Any(id => id > 0 && !availableIngredientIds.Contains(id)))
            ModelState.AddModelError("Input.IngredientIds", "Choose ingredients that are still available.");

        Input.Date = Input.Date.Date;
        Input.IngredientIds = Input.IngredientIds.Where(id => id > 0).Distinct().ToList();
        return ModelState.IsValid;
    }

    protected void SetInput(GroceryListResponse groceryList)
    {
        Input = new GroceryListRequest
        {
            Date = groceryList.Date.Date,
            IngredientIds = groceryList.Ingredients.Select(ingredient => ingredient.Id).ToList()
        };
        retainedIngredients = groceryList.Ingredients.Select(ingredient => new IngredientResponse
        {
            Id = ingredient.Id,
            Name = ingredient.Name,
            FoodGroup = ingredient.FoodGroup,
            Calories = ingredient.Calories
        }).ToList();
    }
}
