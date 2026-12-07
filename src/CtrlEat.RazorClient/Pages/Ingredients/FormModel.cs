using CtrlEat.RazorClient.Models;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace CtrlEat.RazorClient.Pages.Ingredients;

public abstract class FormModel : PageModel
{
    [BindProperty] public IngredientRequest Input { get; set; } = new();
    public string? ErrorMessage { get; protected set; }
    public bool Loaded { get; protected set; } = true;
    public string SubmitLabel { get; protected set; } = "Save";

    protected bool PrepareInput()
    {
        Input.Name = Input.Name.Trim();
        Input.FoodGroup = Input.FoodGroup.Trim();
        if (string.IsNullOrWhiteSpace(Input.Name)) ModelState.AddModelError("Input.Name", "Ingredient name is required.");
        if (string.IsNullOrWhiteSpace(Input.FoodGroup)) ModelState.AddModelError("Input.FoodGroup", "Food group is required.");
        if (Input.Calories < 0) ModelState.AddModelError("Input.Calories", "Calories cannot be negative.");
        if (Input.ExpiryDate.HasValue && Input.ExpiryDate.Value < DateTime.UtcNow)
            ModelState.AddModelError("Input.ExpiryDate", "Expiry date cannot be in the past.");
        return ModelState.IsValid;
    }

    protected void SetInput(IngredientResponse ingredient)
    {
        Input = new IngredientRequest
        {
            Name = ingredient.Name,
            FoodGroup = ingredient.FoodGroup,
            ExpiryDate = ingredient.ExpiryDate,
            Calories = ingredient.Calories
        };
    }
}