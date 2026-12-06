using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace User.Data;

public sealed class DesignTimeUserDbContextFactory : IDesignTimeDbContextFactory<UserDbContext>
{
    public UserDbContext CreateDbContext(string[] args)
    {
        var provider = Environment.GetEnvironmentVariable("Database__Provider") ?? "Sqlite";
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__User")
            ?? (string.Equals(provider, "PostgreSql", StringComparison.OrdinalIgnoreCase)
                ? "Host=localhost;Database=users;Username=postgres"
                : "Data Source=user.db");
        var options = new DbContextOptionsBuilder<UserDbContext>();
        UserDatabaseOptions.Configure(options, provider, connectionString);
        return new UserDbContext(options.Options);
    }
}
