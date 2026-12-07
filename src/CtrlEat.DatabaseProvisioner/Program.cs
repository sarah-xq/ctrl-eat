using Npgsql;

var services = new[]
{
    new DatabaseService("ingredients", "ingredients_app", "DatabaseProvisioning__IngredientsPassword"),
    new DatabaseService("recipes", "recipes_app", "DatabaseProvisioning__RecipesPassword"),
    new DatabaseService("storage_locations", "storage_locations_app", "DatabaseProvisioning__StorageLocationsPassword"),
    new DatabaseService("grocery_lists", "grocery_lists_app", "DatabaseProvisioning__GroceryListsPassword"),
    new DatabaseService("daily_meal_plans", "daily_meal_plans_app", "DatabaseProvisioning__DailyMealPlansPassword"),
    new DatabaseService("users", "users_app", "DatabaseProvisioning__UsersPassword"),
    new DatabaseService("keycloak", "keycloak_app", "DatabaseProvisioning__KeycloakPassword")
};

try
{
    var administratorConnectionString = Required("ConnectionStrings__postgres");
    var administratorBuilder = new NpgsqlConnectionStringBuilder(administratorConnectionString)
    {
        Database = "postgres",
        IncludeErrorDetail = false
    };

    await using var administrator = new NpgsqlConnection(administratorBuilder.ConnectionString);
    await administrator.OpenAsync();

    foreach (var service in services)
    {
        await EnsureDatabaseAsync(administrator, service.Database);
        var password = Required(service.PasswordParameter);
        await EnsureRoleAsync(administrator, service.Role, password);
    }

    foreach (var database in services)
    {
        foreach (var service in services)
        {
            await SetDatabasePermissionsAsync(administrator, database, service);
        }
    }

    foreach (var service in services)
    {
        await SetSchemaPermissionsAsync(administratorBuilder, service);
    }

    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"PostgreSQL provisioning failed ({exception.GetType().Name}); sensitive values were not logged.");
    return 1;
}

static string Required(string name) =>
    Environment.GetEnvironmentVariable(name)
    ?? throw new InvalidOperationException($"Required provisioning configuration '{name}' is missing.");

static async Task EnsureDatabaseAsync(NpgsqlConnection administrator, string database)
{
    await using var check = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_database WHERE datname = @name)", administrator);
    check.Parameters.AddWithValue("name", database);
    if (await check.ExecuteScalarAsync() is true)
    {
        return;
    }

    var createStatement = await FormatStatementAsync(administrator, "CREATE DATABASE %I", database);
    await using var create = new NpgsqlCommand(createStatement, administrator);
    await create.ExecuteNonQueryAsync();
}

static async Task EnsureRoleAsync(NpgsqlConnection administrator, string role, string password)
{
    await using var check = new NpgsqlCommand("SELECT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = @name)", administrator);
    check.Parameters.AddWithValue("name", role);
    var exists = await check.ExecuteScalarAsync() is true;
    var action = exists
        ? "ALTER ROLE %I WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD %L"
        : "CREATE ROLE %I WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD %L";
    var statement = await FormatStatementAsync(administrator, action, role, password);
    await using var command = new NpgsqlCommand(statement, administrator);
    await command.ExecuteNonQueryAsync();
}

static async Task SetDatabasePermissionsAsync(
    NpgsqlConnection administrator,
    DatabaseService database,
    DatabaseService service)
{
    var revokeStatement = await FormatStatementAsync(administrator,
        "REVOKE ALL PRIVILEGES ON DATABASE %I FROM PUBLIC", database.Database);
    await using (var revoke = new NpgsqlCommand(revokeStatement, administrator))
    {
        await revoke.ExecuteNonQueryAsync();
    }

    if (!string.Equals(database.Role, service.Role, StringComparison.Ordinal))
    {
        var revokeRoleStatement = await FormatStatementAsync(
            administrator,
            "REVOKE ALL PRIVILEGES ON DATABASE %I FROM %I",
            database.Database,
            service.Role);
        await using var revokeRole = new NpgsqlCommand(revokeRoleStatement, administrator);
        await revokeRole.ExecuteNonQueryAsync();
        return;
    }

    var grantStatement = await FormatStatementAsync(
        administrator,
        "GRANT CONNECT ON DATABASE %I TO %I",
        database.Database,
        service.Role);
    await using var grant = new NpgsqlCommand(grantStatement, administrator);
    await grant.ExecuteNonQueryAsync();
}

static async Task SetSchemaPermissionsAsync(NpgsqlConnectionStringBuilder administratorBuilder, DatabaseService service)
{
    administratorBuilder.Database = service.Database;
    await using var connection = new NpgsqlConnection(administratorBuilder.ConnectionString);
    await connection.OpenAsync();

    var revokeStatement = await FormatStatementAsync(connection, "REVOKE ALL PRIVILEGES ON SCHEMA public FROM PUBLIC");
    await using (var revoke = new NpgsqlCommand(revokeStatement, connection))
    {
        await revoke.ExecuteNonQueryAsync();
    }

    var grantStatement = await FormatStatementAsync(connection, "GRANT USAGE, CREATE ON SCHEMA public TO %I", service.Role);
    await using var grant = new NpgsqlCommand(grantStatement, connection);
    await grant.ExecuteNonQueryAsync();
}

static async Task<string> FormatStatementAsync(NpgsqlConnection connection, string format, params string[] values)
{
    var arguments = values.Length == 0
        ? string.Empty
        : ", " + string.Join(", ", Enumerable.Range(0, values.Length).Select(i => $"@value{i}"));
    await using var command = new NpgsqlCommand($"SELECT format(@format{arguments})", connection);
    command.Parameters.AddWithValue("format", format);
    for (var index = 0; index < values.Length; index++)
    {
        command.Parameters.AddWithValue($"value{index}", values[index]);
    }

    return (string)(await command.ExecuteScalarAsync()
        ?? throw new InvalidOperationException("PostgreSQL did not return a formatted provisioning statement."));
}

sealed record DatabaseService(string Database, string Role, string PasswordParameter);
