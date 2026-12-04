using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Mvc;

namespace CtrlEat.RazorClient.Pages.Recipes;

public sealed class CreateModel(RecipeApiClient recipeApi, IngredientApiClient ingredientApi) : FormModel(ingredientApi)
{
    public Task OnGetAsync(CancellationToken cancellationToken) => LoadIngredientOptionsAsync(cancellationToken);

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        await LoadIngredientOptionsAsync(cancellationToken);
        if (!PrepareInput()) return Page();
        try
        {
            var recipe = await recipeApi.CreateAsync(PreparedRequest!, cancellationToken);
            return RedirectToPage("Details", new { id = recipe.Id });
        }
        catch (RecipeApiException exception)
        {
            ErrorMessage = exception.Message;
            return Page();
        }
    }
}