using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DailyMealPlan.Data;

public sealed class DesignTimeDailyMealPlanDbContextFactory : IDesignTimeDbContextFactory<DailyMealPlanDbContext>
{
    public DailyMealPlanDbContext CreateDbContext(string[] args)
    {
        var provider = Environment.GetEnvironmentVariable("Database__Provider") ?? "Sqlite";
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DailyMealPlan")
            ?? (string.Equals(provider, "PostgreSql", StringComparison.OrdinalIgnoreCase)
                ? "Host=localhost;Database=daily_meal_plans;Username=postgres"
                : "Data Source=daily-meal-plans.db");
        var options = new DbContextOptionsBuilder<DailyMealPlanDbContext>();
        DailyMealPlanDatabaseOptions.Configure(options, provider, connectionString);
        return new DailyMealPlanDbContext(options.Options);
    }
}
