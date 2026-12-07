using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Mvc;

namespace CtrlEat.RazorClient.Pages.Ingredients;

public sealed class CreateModel(IngredientApiClient api) : FormModel
{
    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!PrepareInput()) return Page();
        try
        {
            var ingredient = await api.CreateAsync(Input, cancellationToken);
            return RedirectToPage("Details", new { id = ingredient.Id });
        }
        catch (IngredientApiException exception)
        {
            ErrorMessage = exception.Message;
            return Page();
        }
    }
}