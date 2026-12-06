using GroceryList.Data;
using Microsoft.EntityFrameworkCore;

namespace GroceryList.DataTests;

public sealed class GroceryListDatabaseOptionsTests
{
    [Fact]
    public void Configure_selectsPostgreSqlAndLoadsItsMigrationAssembly()
    {
        var options = new DbContextOptionsBuilder<GroceryListDbContext>();
        GroceryListDatabaseOptions.Configure(options, "PostgreSql", "Host=localhost;Database=grocery_lists");
        using var context = new GroceryListDbContext(options.Options);

        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", context.Database.ProviderName);
        Assert.Contains(context.Database.GetMigrations(), migration => migration.EndsWith("_InitialPostgreSql", StringComparison.Ordinal));
    }

    [Fact]
    public void Configure_rejectsMissingPostgreSqlConnectionString()
    {
        var options = new DbContextOptionsBuilder<GroceryListDbContext>();
        Assert.Throws<InvalidOperationException>(() => GroceryListDatabaseOptions.Configure(options, "PostgreSql", null));
    }
}
