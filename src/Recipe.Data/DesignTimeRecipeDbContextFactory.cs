using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Recipe.Data;

public sealed class DesignTimeRecipeDbContextFactory : IDesignTimeDbContextFactory<RecipeDbContext>
{
    public RecipeDbContext CreateDbContext(string[] args)
    {
        var provider = Environment.GetEnvironmentVariable("Database__Provider") ?? "Sqlite";
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Recipe")
            ?? (string.Equals(provider, "PostgreSql", StringComparison.OrdinalIgnoreCase)
                ? "Host=localhost;Database=recipes;Username=postgres"
                : "Data Source=recipes.db");
        var options = new DbContextOptionsBuilder<RecipeDbContext>();
        RecipeDatabaseOptions.Configure(options, provider, connectionString);
        return new RecipeDbContext(options.Options);
    }
}
