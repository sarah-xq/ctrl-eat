using Ingredient.Data;
using Microsoft.EntityFrameworkCore;

namespace Ingredient.DataTests;

public sealed class IngredientDatabaseOptionsTests
{
    [Fact]
    public void Configure_selectsSqliteWhenRequested()
    {
        var builder = new DbContextOptionsBuilder<IngredientDbContext>();

        IngredientDatabaseOptions.Configure(builder, "Sqlite", "Data Source=:memory:");
        using var context = new IngredientDbContext(builder.Options);

        Assert.Equal("Microsoft.EntityFrameworkCore.Sqlite", context.Database.ProviderName);
    }

    [Fact]
    public void Configure_selectsPostgreSqlWhenRequested()
    {
        var builder = new DbContextOptionsBuilder<IngredientDbContext>();

        IngredientDatabaseOptions.Configure(builder, "PostgreSql", "Host=localhost;Database=ingredients");
        using var context = new IngredientDbContext(builder.Options);

        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", context.Database.ProviderName);
        Assert.Contains(context.Database.GetMigrations(), migration => migration.EndsWith("_InitialPostgreSql", StringComparison.Ordinal));
    }

    [Fact]
    public void Configure_rejectsMissingPostgreSqlConnectionString()
    {
        var builder = new DbContextOptionsBuilder<IngredientDbContext>();

        var exception = Assert.Throws<InvalidOperationException>(() =>
            IngredientDatabaseOptions.Configure(builder, "PostgreSql", null));

        Assert.Contains("ConnectionStrings:Ingredient", exception.Message);
    }

    [Fact]
    public void Configure_rejectsUnsupportedProvider()
    {
        var builder = new DbContextOptionsBuilder<IngredientDbContext>();

        Assert.Throws<InvalidOperationException>(() =>
            IngredientDatabaseOptions.Configure(builder, "SqlServer", "Server=localhost"));
    }
}
