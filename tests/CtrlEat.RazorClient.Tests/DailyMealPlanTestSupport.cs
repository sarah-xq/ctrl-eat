using CtrlEat.RazorClient.Services;
using Microsoft.AspNetCore.Http;

namespace CtrlEat.RazorClient.Tests;

internal static class DailyMealPlanTestSupport
{
    public static DailyMealPlanApiClient CreateClient(HttpMessageHandler handler) =>
        new(new NamedClientFactory(new HttpClient(handler) { BaseAddress = new Uri("http://mealplans.test/") }),
            new HttpContextAccessor { HttpContext = RecipeTestSupport.CreateContext() });

    private sealed class NamedClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name)
        {
            Assert.Equal("DailyMealPlanApi", name);
            return client;
        }
    }
}