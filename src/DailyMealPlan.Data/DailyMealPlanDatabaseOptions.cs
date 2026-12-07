using Microsoft.EntityFrameworkCore;

namespace DailyMealPlan.Data;

public static class DailyMealPlanDatabaseOptions
{
    public static void Configure(DbContextOptionsBuilder options, string provider, string? connectionString)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("The selected database provider requires ConnectionStrings:DailyMealPlan.");
        if (string.Equals(provider, "Sqlite", StringComparison.OrdinalIgnoreCase))
        {
            options.UseSqlite(connectionString);
            return;
        }
        if (string.Equals(provider, "PostgreSql", StringComparison.OrdinalIgnoreCase))
        {
            options.UseNpgsql(connectionString, postgres => postgres.MigrationsAssembly("DailyMealPlan.PostgreSqlMigrations"));
            return;
        }
        throw new InvalidOperationException($"Unsupported database provider '{provider}'. Use 'Sqlite' or 'PostgreSql'.");
    }
}
