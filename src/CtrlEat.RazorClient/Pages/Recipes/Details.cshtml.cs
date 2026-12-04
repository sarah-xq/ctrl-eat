using CtrlEat.RazorClient.Models;
using CtrlEat.RazorClient.Services;

namespace CtrlEat.RazorClient.Pages.Recipes;

public sealed class DetailsModel(RecipeApiClient api) : PageModel
{
    [BindProperty(SupportsGet = true)] public int Id { get; set; }
    public RecipeResponse? Recipe { get; private set; }
    public string? ErrorMessage { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        try { Recipe = await api.GetAsync(Id, cancellationToken); }
        catch (RecipeApiException exception) { ErrorMessage = exception.Message; }
    }
}