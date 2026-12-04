using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Mvc;

namespace CtrlEat.RazorClient.Pages.Recipes;

public sealed class EditModel(RecipeApiClient recipeApi, IngredientApiClient ingredientApi) : FormModel(ingredientApi)
{
    [BindProperty(SupportsGet = true)] public int Id { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        try
        {
            var recipe = await recipeApi.GetAsync(Id, cancellationToken);
            SetInput(recipe);
            await LoadIngredientOptionsAsync(cancellationToken);
        }
        catch (RecipeApiException exception)
        {
            ErrorMessage = exception.Message;
            Loaded = false;
        }
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        SubmitLabel = "Save changes";
        await LoadIngredientOptionsAsync(cancellationToken);
        if (!PrepareInput()) return Page();
        try
        {
            await recipeApi.UpdateAsync(Id, PreparedRequest!, cancellationToken);
            return RedirectToPage("Details", new { id = Id });
        }
        catch (RecipeApiException exception)
        {
            ErrorMessage = exception.Message;
            return Page();
        }
    }
}