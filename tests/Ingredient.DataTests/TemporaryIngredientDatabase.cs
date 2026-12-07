using Ingredient.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Ingredient.DataTests;

internal sealed class TemporaryIngredientDatabase : IAsyncDisposable
{
    private readonly SqliteConnection connection;

    private TemporaryIngredientDatabase(SqliteConnection connection)
    {
        this.connection = connection;
    }

    public static async Task<TemporaryIngredientDatabase> CreateAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var database = new TemporaryIngredientDatabase(connection);
        await using var context = database.CreateContext();
        await context.Database.MigrateAsync();
        return database;
    }

    public IngredientDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<IngredientDbContext>()
            .UseSqlite(connection)
            .Options;
        return new IngredientDbContext(options);
    }

    public ValueTask DisposeAsync() => connection.DisposeAsync();
}
