using CtrlEat.RazorClient.Services;
using CtrlEat.RazorClient.Pages.MealPlans;
using Microsoft.AspNetCore.Http;

namespace CtrlEat.RazorClient.Tests;

internal static class DailyMealPlanTestSupport
{
    public static DailyMealPlanApiClient CreateClient(HttpMessageHandler handler) =>
        new(new NamedClientFactory(new HttpClient(handler) { BaseAddress = new Uri("http://mealplans.test/") }),
            new HttpContextAccessor { HttpContext = RecipeTestSupport.CreateContext() });

    public static EditModel CreateEditModel(DailyMealPlanApiClient apiClient) =>
        new(apiClient,
            RecipeTestSupport.CreateIngredientClient(new RecordingHandler(new RecordedResponse(IngredientListJson))),
            RecipeTestSupport.CreateRecipeClient(new RecordingHandler(new RecordedResponse(RecipeListJson))));

    public const string IngredientListJson = "[{\"id\":4,\"name\":\"Apple\",\"foodGroup\":\"Fruit\",\"calories\":95}]";
    public const string RecipeListJson = "[{\"id\":1,\"name\":\"Breakfast recipe\"},{\"id\":2,\"name\":\"Lunch recipe\"},{\"id\":3,\"name\":\"Dinner recipe\"}]";

    private sealed class NamedClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            Assert.Equal("DailyMealPlanApi", name);
            return client;
        }
    }
}