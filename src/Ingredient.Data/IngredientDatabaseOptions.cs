using Microsoft.EntityFrameworkCore;

namespace Ingredient.Data;

public static class IngredientDatabaseOptions
{
    public static void Configure(
        DbContextOptionsBuilder options,
        string provider,
        string? connectionString)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("The selected database provider requires ConnectionStrings:Ingredient.");
        }

        if (string.Equals(provider, "Sqlite", StringComparison.OrdinalIgnoreCase))
        {
            options.UseSqlite(connectionString);
            return;
        }

        if (string.Equals(provider, "PostgreSql", StringComparison.OrdinalIgnoreCase))
        {
            options.UseNpgsql(connectionString, postgres =>
                postgres.MigrationsAssembly("Ingredient.PostgreSqlMigrations"));
            return;
        }

        throw new InvalidOperationException($"Unsupported database provider '{provider}'. Use 'Sqlite' or 'PostgreSql'.");
    }
}
