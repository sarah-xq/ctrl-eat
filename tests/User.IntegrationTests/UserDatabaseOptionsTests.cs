using Microsoft.EntityFrameworkCore;
using User.Data;

namespace User.IntegrationTests;

public sealed class UserDatabaseOptionsTests
{
    [Fact]
    public void Configure_selectsPostgreSqlAndLoadsItsMigrationAssembly()
    {
        var options = new DbContextOptionsBuilder<UserDbContext>();
        UserDatabaseOptions.Configure(options, "PostgreSql", "Host=localhost;Database=users");
        using var context = new UserDbContext(options.Options);

        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", context.Database.ProviderName);
        Assert.Contains(context.Database.GetMigrations(), migration => migration.EndsWith("_InitialPostgreSql", StringComparison.Ordinal));
    }

    [Fact]
    public void Configure_rejectsMissingPostgreSqlConnectionString()
    {
        var options = new DbContextOptionsBuilder<UserDbContext>();
        Assert.Throws<InvalidOperationException>(() => UserDatabaseOptions.Configure(options, "PostgreSql", null));
    }
}
