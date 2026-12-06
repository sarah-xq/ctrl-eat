using Microsoft.EntityFrameworkCore;
using StorageLocation.Data;

namespace StorageLocation.DataTests;

public sealed class StorageLocationDatabaseOptionsTests
{
    [Fact]
    public void Configure_selectsPostgreSqlAndLoadsItsMigrationAssembly()
    {
        var options = new DbContextOptionsBuilder<StorageLocationDbContext>();
        StorageLocationDatabaseOptions.Configure(options, "PostgreSql", "Host=localhost;Database=storage_locations");
        using var context = new StorageLocationDbContext(options.Options);

        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", context.Database.ProviderName);
        Assert.Contains(context.Database.GetMigrations(), migration => migration.EndsWith("_InitialPostgreSql", StringComparison.Ordinal));
    }

    [Fact]
    public void Configure_rejectsMissingPostgreSqlConnectionString()
    {
        var options = new DbContextOptionsBuilder<StorageLocationDbContext>();
        Assert.Throws<InvalidOperationException>(() => StorageLocationDatabaseOptions.Configure(options, "PostgreSql", null));
    }
}
