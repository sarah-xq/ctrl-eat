using Microsoft.EntityFrameworkCore;
using Recipe.Data;

namespace Recipe.DataTests;

public sealed class RecipeDatabaseOptionsTests
{
    [Fact]
    public void Configure_selectsPostgreSqlAndLoadsItsMigrationAssembly()
    {
        var options = new DbContextOptionsBuilder<RecipeDbContext>();
        RecipeDatabaseOptions.Configure(options, "PostgreSql", "Host=localhost;Database=recipes");
        using var context = new RecipeDbContext(options.Options);

        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", context.Database.ProviderName);
        Assert.Contains(context.Database.GetMigrations(), migration => migration.EndsWith("_InitialPostgreSql", StringComparison.Ordinal));
    }

    [Fact]
    public void Configure_rejectsMissingPostgreSqlConnectionString()
    {
        var options = new DbContextOptionsBuilder<RecipeDbContext>();
        Assert.Throws<InvalidOperationException>(() => RecipeDatabaseOptions.Configure(options, "PostgreSql", null));
    }
}
