using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Recipe.Data;

namespace Recipe.DataTests;

internal sealed class TemporaryRecipeDatabase : IAsyncDisposable
{
    private readonly SqliteConnection connection;

    private TemporaryRecipeDatabase(SqliteConnection connection) => this.connection = connection;

    public static async Task<TemporaryRecipeDatabase> CreateAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var database = new TemporaryRecipeDatabase(connection);
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();
        return database;
    }

    public RecipeDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<RecipeDbContext>().UseSqlite(connection).Options;
        return new RecipeDbContext(options);
    }

    public ValueTask DisposeAsync() => connection.DisposeAsync();
}
