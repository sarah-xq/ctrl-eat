using CtrlEat.RazorClient.Models;
using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Mvc;

namespace CtrlEat.RazorClient.Pages.Ingredients;

public sealed class DeleteModel(IngredientApiClient api) : PageModel
{
    [BindProperty(SupportsGet = true)] public int Id { get; set; }
    public IngredientResponse? Ingredient { get; private set; }
    public string? ErrorMessage { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken) => await LoadAsync(cancellationToken);

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        try
        {
            await api.DeleteAsync(Id, cancellationToken);
            return RedirectToPage("Index");
        }
        catch (IngredientApiException exception)
        {
            ErrorMessage = exception.Message;
            await LoadAsync(cancellationToken);
            return Page();
        }
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        try { Ingredient = await api.GetAsync(Id, cancellationToken); }
        catch (IngredientApiException exception) { ErrorMessage ??= exception.Message; }
    }
}