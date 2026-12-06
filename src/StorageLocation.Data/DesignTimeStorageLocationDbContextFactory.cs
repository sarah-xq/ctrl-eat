using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace StorageLocation.Data;

public sealed class DesignTimeStorageLocationDbContextFactory : IDesignTimeDbContextFactory<StorageLocationDbContext>
{
    public StorageLocationDbContext CreateDbContext(string[] args)
    {
        var provider = Environment.GetEnvironmentVariable("Database__Provider") ?? "Sqlite";
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__StorageLocation")
            ?? (string.Equals(provider, "PostgreSql", StringComparison.OrdinalIgnoreCase)
                ? "Host=localhost;Database=storage_locations;Username=postgres"
                : "Data Source=:memory:");
        var options = new DbContextOptionsBuilder<StorageLocationDbContext>();
        StorageLocationDatabaseOptions.Configure(options, provider, connectionString);
        return new StorageLocationDbContext(options.Options);
    }
}
