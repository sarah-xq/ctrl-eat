namespace User.Api.Security;

public static class RateLimitPolicies
{
    /// <summary>Per-account budget for state-changing profile writes.</summary>
    public const string Writes = "writes";
}
