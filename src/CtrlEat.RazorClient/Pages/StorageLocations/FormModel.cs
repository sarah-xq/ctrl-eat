using System.ComponentModel.DataAnnotations;
using CtrlEat.RazorClient.Models;
using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CtrlEat.RazorClient.Pages.StorageLocations;

public abstract class FormModel(IngredientApiClient ingredientApi) : PageModel
{
    [BindProperty] public StorageLocationRequest Input { get; set; } = new();
    public string? ErrorMessage { get; protected set; }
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
        Input ??= new StorageLocationRequest();
        Input.IngredientIds ??= [];
        Input.Name = (Input.Name ?? string.Empty).Trim();
        Input.Type = (Input.Type ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(Input.Name)) ModelState.AddModelError("Input.Name", "Name is required.");
        if (string.IsNullOrWhiteSpace(Input.Type)) ModelState.AddModelError("Input.Type", "Type is required.");
        if (Input.MinimumTemperature > Input.MaximumTemperature) ModelState.AddModelError("Input.MinimumTemperature", "Minimum temperature cannot exceed maximum temperature.");
        if (Input.IngredientIds.Any(id => id <= 0))
            ModelState.AddModelError("Input.IngredientIds", "Choose valid ingredients.");
        if (ingredientOptionsLoaded && Input.IngredientIds.Any(id => id > 0 && !availableIngredientIds.Contains(id)))
            ModelState.AddModelError("Input.IngredientIds", "Choose ingredients that are still available.");
        Input.IngredientIds = Input.IngredientIds.Where(id => id > 0).Distinct().ToList();
        return ModelState.IsValid;
    }

    protected void SetInput(StorageLocationResponse location)
    {
        Input = new StorageLocationRequest
        {
            Name = location.Name,
            Type = location.Type,
            MinimumTemperature = location.MinimumTemperature,
            MaximumTemperature = location.MaximumTemperature,
            IngredientIds = location.Ingredients.Select(ingredient => ingredient.Id).ToList()
        };
        retainedIngredients = location.Ingredients.Select(ingredient => new IngredientResponse
        {
            Id = ingredient.Id,
            Name = ingredient.Name,
            FoodGroup = ingredient.FoodGroup,
            Calories = ingredient.Calories
        }).ToList();
    }
}