namespace DailyMealPlan.Api.Clients;

public sealed class DailyMealPlanDependencyOptions
{
    public string TokenEndpoint { get; set; } = "http://localhost:8082/realms/ctrl-eat/protocol/openid-connect/token";
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(5);
}
