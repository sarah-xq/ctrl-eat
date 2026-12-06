using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Ingredient.Data;

public sealed class DesignTimeIngredientDbContextFactory : IDesignTimeDbContextFactory<IngredientDbContext>
{
    public IngredientDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<IngredientDbContext>();
        var provider = Environment.GetEnvironmentVariable("Database__Provider") ?? "Sqlite";
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Ingredient")
            ?? (string.Equals(provider, "PostgreSql", StringComparison.OrdinalIgnoreCase)
                ? "Host=localhost;Database=ingredients;Username=postgres"
                : "Data Source=ingredients.db");
        IngredientDatabaseOptions.Configure(builder, provider, connectionString);

        return new IngredientDbContext(builder.Options);
    }
}
