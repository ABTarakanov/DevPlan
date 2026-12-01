using DevPlan.Agent;

namespace DevPlan.Agent.Tests;

public sealed class SpoolStoreTests : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), "devplan-spool-" + Guid.NewGuid(), "spool.db");

    [Fact]
    public void Queues_sends_and_tracks_state()
    {
        using var spool = new SpoolStore(path);
        var now = DateTimeOffset.Parse("2026-12-01T10:00:00Z");
        spool.Enqueue("batch-1", "{\"events\":[]}", now);
        spool.Enqueue("batch-1", "{\"events\":[]}", now);

        var item = Assert.Single(spool.Pending(now));
        Assert.Equal("batch-1", item.BatchId);
        Assert.Equal(1, spool.CountPending());

        spool.Fail(item.Id, "temporary", now.AddMinutes(1));
        Assert.Empty(spool.Pending(now));
        Assert.Single(spool.Pending(now.AddMinutes(1)));

        spool.Complete(item.Id);
        Assert.Equal(0, spool.CountPending());

        spool.SetSessionState("session", new SessionState(2, "hash", true), now);
        Assert.Equal(new SessionState(2, "hash", true), spool.GetSessionState("session"));
        spool.MarkCommit("repo", "sha");
        Assert.True(spool.HasCommit("repo", "sha"));
        Assert.False(spool.HasCommit("repo", "other"));
        spool.SetState("key", "value");
        Assert.Equal("value", spool.GetState("key"));
    }

    public void Dispose()
    {
        try
        {
            var directory = Path.GetDirectoryName(path)!;
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (IOException)
        {
            // Временная папка.
        }
    }
}
