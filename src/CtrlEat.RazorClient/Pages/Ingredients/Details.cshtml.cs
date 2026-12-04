using CtrlEat.RazorClient.Models;
using CtrlEat.RazorClient.Services;

namespace CtrlEat.RazorClient.Pages.Ingredients;

public sealed class DetailsModel(IngredientApiClient api) : PageModel
{
    [BindProperty(SupportsGet = true)] public int Id { get; set; }
    public IngredientResponse? Ingredient { get; private set; }
    public string? ErrorMessage { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        try { Ingredient = await api.GetAsync(Id, cancellationToken); }
        catch (IngredientApiException exception) { ErrorMessage = exception.Message; }
    }
}