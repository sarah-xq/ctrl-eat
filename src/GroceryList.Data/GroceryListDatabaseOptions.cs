using Microsoft.EntityFrameworkCore;

namespace GroceryList.Data;

public static class GroceryListDatabaseOptions
{
    public static void Configure(DbContextOptionsBuilder options, string provider, string? connectionString)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("The selected database provider requires ConnectionStrings:GroceryList.");
        if (string.Equals(provider, "Sqlite", StringComparison.OrdinalIgnoreCase))
        {
            options.UseSqlite(connectionString);
            return;
        }
        if (string.Equals(provider, "PostgreSql", StringComparison.OrdinalIgnoreCase))
        {
            options.UseNpgsql(connectionString, postgres => postgres.MigrationsAssembly("GroceryList.PostgreSqlMigrations"));
            return;
        }
        throw new InvalidOperationException($"Unsupported database provider '{provider}'. Use 'Sqlite' or 'PostgreSql'.");
    }
}
