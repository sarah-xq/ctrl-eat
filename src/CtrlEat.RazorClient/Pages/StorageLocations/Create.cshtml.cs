using CtrlEat.RazorClient.Services;

namespace CtrlEat.RazorClient.Pages.StorageLocations;

public sealed class CreateModel(StorageLocationApiClient api, IngredientApiClient ingredientApi) : FormModel(ingredientApi)
{
    public Task OnGetAsync(CancellationToken cancellationToken) => LoadIngredientOptionsAsync(cancellationToken);

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        SubmitLabel = "Create";
        await LoadIngredientOptionsAsync(cancellationToken);
        if (!PrepareInput()) return Page();
        try { var result = await api.CreateAsync(Input, cancellationToken); return RedirectToPage("Details", new { id = result.Id }); }
        catch (ApiException exception) { ErrorMessage = exception.Message; return Page(); }
    }
}