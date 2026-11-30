using Npgsql;

namespace DevPlan.IntegrationTests.Infrastructure;

/// <summary>
/// Строка подключения к тестовой базе и защита от прогона на любой другой базе: тесты стирают данные.
/// </summary>
public static class TestDatabase
{
    public const string ConnectionStringVariable = "ConnectionStrings__TestDb";

    public const string RequiredSuffix = "_tests";

    public const string DefaultDatabase = "devplan_tests";

    public static string ConnectionString()
    {
        var fromEnvironment = Environment.GetEnvironmentVariable(ConnectionStringVariable);
        var connectionString = string.IsNullOrWhiteSpace(fromEnvironment) ? DefaultConnectionString() : fromEnvironment;
        EnsureTestDatabaseName(new NpgsqlConnectionStringBuilder(connectionString).Database);
        return connectionString;
    }

    public static void EnsureTestDatabaseName(string? database)
    {
        if (database is null || !database.EndsWith(RequiredSuffix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Тесты стирают данные и работают только с базой, имя которой оканчивается на '{RequiredSuffix}'. " +
                $"Сейчас: '{database}'. Строка подключения — переменная {ConnectionStringVariable}.");
        }
    }

    /// <summary>Создать тестовую базу, если её ещё нет (подключение к служебной базе <c>postgres</c>).</summary>
    public static async Task EnsureCreatedAsync(string connectionString, CancellationToken cancellationToken)
    {
        var target = new NpgsqlConnectionStringBuilder(connectionString);
        EnsureTestDatabaseName(target.Database);
        var admin = new NpgsqlConnectionStringBuilder(connectionString) { Database = "postgres", Pooling = false };

        await using var connection = new NpgsqlConnection(admin.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        await using var exists = new NpgsqlCommand("select 1 from pg_database where datname = @name", connection);
        exists.Parameters.AddWithValue("name", target.Database!);
        if (await exists.ExecuteScalarAsync(cancellationToken) is not null)
        {
            return;
        }

        var quoted = "\"" + target.Database!.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
        await using var create = new NpgsqlCommand($"create database {quoted}", connection);
        await create.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string DefaultConnectionString() =>
        "Host=localhost;Port=5435;Database=devplan_tests;Username=devplan;Password=devplan_dev;Gss Encryption Mode=Disable";
}
