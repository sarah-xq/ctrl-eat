using System.Net;
using System.Text.Json;
using CtrlEat.RazorClient.Models;
using CtrlEat.RazorClient.Services;

namespace CtrlEat.RazorClient.Tests;

public sealed class DailyMealPlanApiClientTests
{
    [Fact]
    public async Task ListGetCreateUpdateAndDeleteForwardBearerTokenAndUseExpectedRoutes()
    {
        var handler = new RecordingHandler(
            new RecordedResponse($"[{DailyMealPlanJson}]"),
            new RecordedResponse(DailyMealPlanJson),
            new RecordedResponse(DailyMealPlanJson),
            new RecordedResponse(DailyMealPlanJson),
            new RecordedResponse("{}", HttpStatusCode.NoContent));
        var client = DailyMealPlanTestSupport.CreateClient(handler);
        var request = new DailyMealPlanRequest
        {
            Date = new DateOnly(2026, 3, 5),
            BreakfastRecipeId = 1,
            LunchRecipeId = 2,
            DinnerRecipeId = 3,
            Snacks = [new PlanSnackRequest { IsRecipe = false, ItemId = 4, Quantity = 1.25m, Unit = "cups" }]
        };

        var listed = await client.ListAsync(new DateOnly(2026, 3, 5), CancellationToken.None);
        var fetched = await client.GetAsync(9, CancellationToken.None);
        var created = await client.CreateAsync(request, CancellationToken.None);
        var updated = await client.UpdateAsync(9, request, CancellationToken.None);
        await client.DeleteAsync(9, CancellationToken.None);

        Assert.Equal(9, Assert.Single(listed).Id);
        foreach (var response in new[] { fetched, created, updated })
        {
            Assert.Equal(new DateOnly(2026, 3, 5), response.Date);
            Assert.Equal(1, response.BreakfastRecipeId);
            Assert.Equal(425.5m, response.TotalCalories);
            var snack = Assert.Single(response.Snacks);
            Assert.Equal("Apple", snack.Name);
            Assert.Equal(1.25m, snack.Quantity);
            Assert.Equal("cups", snack.Unit);
        }

        Assert.Collection(handler.Requests,
            list => AssertRequest(list, "GET", "http://mealplans.test/api/daily-meal-plans?date=2026-03-05", null),
            get => AssertRequest(get, "GET", "http://mealplans.test/api/daily-meal-plans/9", null),
            create => AssertRequest(create, "POST", "http://mealplans.test/api/daily-meal-plans", request),
            update => AssertRequest(update, "PUT", "http://mealplans.test/api/daily-meal-plans/9", request),
            delete => AssertRequest(delete, "DELETE", "http://mealplans.test/api/daily-meal-plans/9", null));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, 401, "no longer authorized")]
    [InlineData(HttpStatusCode.Forbidden, 403, "not allowed")]
    public async Task UnauthorizedAndForbiddenResponsesProduceActionableExceptions(
        HttpStatusCode responseStatus,
        int expectedStatus,
        string expectedMessage)
    {
        var client = DailyMealPlanTestSupport.CreateClient(
            new RecordingHandler(new RecordedResponse("{}", responseStatus)));

        var exception = await Assert.ThrowsAsync<DailyMealPlanApiException>(
            () => client.GetAsync(9, CancellationToken.None));

        Assert.Equal(expectedStatus, exception.StatusCode);
        Assert.Contains(expectedMessage, exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ApiValidationFieldIsIncludedInTheErrorMessage()
    {
        var client = DailyMealPlanTestSupport.CreateClient(new RecordingHandler(new RecordedResponse(
            "{\"error\":\"Unit is invalid.\",\"field\":\"Snacks[0].Unit\"}", HttpStatusCode.BadRequest)));

        var exception = await Assert.ThrowsAsync<DailyMealPlanApiException>(
            () => client.CreateAsync(new DailyMealPlanRequest(), CancellationToken.None));

        Assert.Equal(400, exception.StatusCode);
        Assert.Contains("Snacks[0].Unit", exception.Message);
        Assert.Contains("Unit is invalid", exception.Message);
    }

    [Fact]
    public async Task ConnectionFailureBecomesUnavailableApiException()
    {
        var client = DailyMealPlanTestSupport.CreateClient(new ThrowingHandler(new HttpRequestException("connection refused")));

        var exception = await Assert.ThrowsAsync<DailyMealPlanApiException>(
            () => client.ListAsync(null, CancellationToken.None));

        Assert.Equal(503, exception.StatusCode);
        Assert.Contains("unavailable", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    private static void AssertRequest(RecordedRequest request, string method, string uri, DailyMealPlanRequest? body)
    {
        Assert.Equal(method, request.Method);
        Assert.Equal(uri, request.Uri);
        Assert.Equal("Bearer test-token", request.Authorization);
        if (body is null)
        {
            Assert.Null(request.Body);
            return;
        }

        using var json = JsonDocument.Parse(request.Body!);
        var root = json.RootElement;
        Assert.Equal("2026-03-05", root.GetProperty("date").GetString());
        Assert.Equal(1, root.GetProperty("breakfastRecipeId").GetInt32());
        Assert.Equal(2, root.GetProperty("lunchRecipeId").GetInt32());
        Assert.Equal(3, root.GetProperty("dinnerRecipeId").GetInt32());
        var snack = Assert.Single(root.GetProperty("snacks").EnumerateArray());
        Assert.False(snack.GetProperty("isRecipe").GetBoolean());
        Assert.Equal(4, snack.GetProperty("itemId").GetInt32());
        Assert.Equal(1.25m, snack.GetProperty("quantity").GetDecimal());
        Assert.Equal("cups", snack.GetProperty("unit").GetString());
        Assert.False(root.TryGetProperty("totalCalories", out _));
    }

    private sealed class ThrowingHandler(Exception exception) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromException<HttpResponseMessage>(exception);
    }

    private const string DailyMealPlanJson = "{\"id\":9,\"date\":\"2026-03-05\",\"breakfastRecipeId\":1,\"lunchRecipeId\":2,\"dinnerRecipeId\":3,\"snacks\":[{\"id\":7,\"isRecipe\":false,\"itemId\":4,\"name\":\"Apple\",\"quantity\":1.25,\"unit\":\"cups\",\"calories\":78.5}],\"totalCalories\":425.5,\"createdAt\":\"2026-03-05T00:00:00Z\",\"updatedAt\":\"2026-03-05T00:00:00Z\"}";
}