using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace GroceryList.Data;

public sealed class DesignTimeGroceryListDbContextFactory : IDesignTimeDbContextFactory<GroceryListDbContext>
{
    public GroceryListDbContext CreateDbContext(string[] args)
    {
        var provider = Environment.GetEnvironmentVariable("Database__Provider") ?? "Sqlite";
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__GroceryList")
            ?? (string.Equals(provider, "PostgreSql", StringComparison.OrdinalIgnoreCase)
                ? "Host=localhost;Database=grocery_lists;Username=postgres"
                : "Data Source=:memory:");
        var options = new DbContextOptionsBuilder<GroceryListDbContext>();
        GroceryListDatabaseOptions.Configure(options, provider, connectionString);
        return new GroceryListDbContext(options.Options);
    }
}