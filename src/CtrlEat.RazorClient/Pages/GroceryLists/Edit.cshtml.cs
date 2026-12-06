using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Mvc;

namespace CtrlEat.RazorClient.Pages.GroceryLists;

public sealed class EditModel(GroceryListApiClient api, IngredientApiClient ingredientApi) : FormModel(ingredientApi)
{
    [BindProperty(SupportsGet = true)] public int Id { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        try { SetInput(await api.GetAsync(Id, cancellationToken)); }
        catch (GroceryListApiException exception) { ErrorMessage = exception.Message; Loaded = false; }
        await LoadIngredientOptionsAsync(cancellationToken);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        SubmitLabel = "Save changes";
        await LoadIngredientOptionsAsync(cancellationToken);
        if (!PrepareInput()) return Page();
        try
        {
            await api.UpdateAsync(Id, Input, cancellationToken);
            return RedirectToPage("Details", new { id = Id });
        }
        catch (GroceryListApiException exception)
        {
            ErrorMessage = exception.Message;
            return Page();
        }
    }
}
