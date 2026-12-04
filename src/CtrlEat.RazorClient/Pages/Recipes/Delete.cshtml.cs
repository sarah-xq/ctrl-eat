using CtrlEat.RazorClient.Models;
using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Mvc;

namespace CtrlEat.RazorClient.Pages.Recipes;

public sealed class DeleteModel(RecipeApiClient api) : PageModel
{
    [BindProperty(SupportsGet = true)] public int Id { get; set; }
    public RecipeResponse? Recipe { get; private set; }
    public string? ErrorMessage { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken) => await LoadAsync(cancellationToken);

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        try
        {
            await api.DeleteAsync(Id, cancellationToken);
            return RedirectToPage("Index");
        }
        catch (RecipeApiException exception)
        {
            ErrorMessage = exception.Message;
            await LoadAsync(cancellationToken);
            return Page();
        }
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        try { Recipe = await api.GetAsync(Id, cancellationToken); }
        catch (RecipeApiException exception) { ErrorMessage ??= exception.Message; }
    }
}