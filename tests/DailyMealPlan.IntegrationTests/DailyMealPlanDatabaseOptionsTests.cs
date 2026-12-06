using DailyMealPlan.Data;
using Microsoft.EntityFrameworkCore;

namespace DailyMealPlan.IntegrationTests;

public sealed class DailyMealPlanDatabaseOptionsTests
{
    [Fact]
    public void Configure_selectsPostgreSqlAndLoadsItsMigrationAssembly()
    {
        var options = new DbContextOptionsBuilder<DailyMealPlanDbContext>();
        DailyMealPlanDatabaseOptions.Configure(options, "PostgreSql", "Host=localhost;Database=daily_meal_plans");
        using var context = new DailyMealPlanDbContext(options.Options);

        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", context.Database.ProviderName);
        Assert.Contains(context.Database.GetMigrations(), migration => migration.EndsWith("_InitialPostgreSql", StringComparison.Ordinal));
    }

    [Fact]
    public void Configure_rejectsMissingPostgreSqlConnectionString()
    {
        var options = new DbContextOptionsBuilder<DailyMealPlanDbContext>();
        Assert.Throws<InvalidOperationException>(() => DailyMealPlanDatabaseOptions.Configure(options, "PostgreSql", null));
    }
}
