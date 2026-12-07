using CtrlEat.RazorClient.Models;
using CtrlEat.RazorClient.Services;

namespace CtrlEat.RazorClient.Pages.Ingredients;

public sealed class IndexModel(IngredientApiClient api) : PageModel
{
    public IReadOnlyList<IngredientResponse>? Ingredients { get; private set; }
    public string? ErrorMessage { get; private set; }
    [BindProperty(SupportsGet = true)] public string SearchType { get; set; } = "name";
    [BindProperty(SupportsGet = true)] public string? SearchTerm { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        SearchType = SearchType == "foodGroup" ? "foodGroup" : "name";
        try
        {
            Ingredients = SearchType == "foodGroup"
                ? await api.SearchAsync(null, SearchTerm, cancellationToken)
                : await api.SearchAsync(SearchTerm, null, cancellationToken);
        }
        catch (IngredientApiException exception) { ErrorMessage = exception.Message; }
    }
}