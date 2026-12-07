using CtrlEat.RazorClient.Models;
using CtrlEat.RazorClient.Services;

namespace CtrlEat.RazorClient.Pages.Recipes;

public sealed class IndexModel(RecipeApiClient api) : PageModel
{
    public IReadOnlyList<RecipeResponse>? Recipes { get; private set; }
    public string? ErrorMessage { get; private set; }
    [BindProperty(SupportsGet = true)] public string SearchBy { get; set; } = "name";
    [BindProperty(SupportsGet = true)] public string? SearchTerm { get; set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        SearchBy = SearchBy == "author" ? "author" : "name";
        try
        {
            Recipes = SearchBy == "author"
                ? await api.SearchAsync(null, SearchTerm, cancellationToken)
                : await api.SearchAsync(SearchTerm, null, cancellationToken);
        }
        catch (RecipeApiException exception) { ErrorMessage = exception.Message; }
    }
}