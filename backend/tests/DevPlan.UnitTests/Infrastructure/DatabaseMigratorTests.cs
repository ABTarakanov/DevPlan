using DevPlan.Infrastructure.Data;
using Microsoft.Extensions.Logging.Abstractions;

namespace DevPlan.UnitTests.Infrastructure;

public sealed class DatabaseMigratorTests
{
    [Fact]
    public async Task Retries_until_the_database_is_ready()
    {
        var attempts = 0;

        await DatabaseMigrator.MigrateWithRetryAsync(
            _ =>
            {
                attempts++;
                return attempts < 3
                    ? Task.FromException(new InvalidOperationException("database is starting up"))
                    : Task.CompletedTask;
            },
            NullLogger.Instance,
            attempts: 3,
            delay: TimeSpan.FromMilliseconds(1),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(3, attempts);
    }

    [Fact]
    public async Task Gives_up_after_the_configured_number_of_attempts()
    {
        var attempts = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DatabaseMigrator.MigrateWithRetryAsync(
                _ =>
                {
                    attempts++;
                    return Task.FromException(new InvalidOperationException("database is starting up"));
                },
                NullLogger.Instance,
                attempts: 2,
                delay: TimeSpan.FromMilliseconds(1),
                cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(2, attempts);
    }
}
