namespace DailyMealPlan.Api.Clients;

public interface IDailyMealPlanAccessTokenProvider
{
    Task<string> GetAccessTokenAsync(string scope, CancellationToken cancellationToken = default);
}
