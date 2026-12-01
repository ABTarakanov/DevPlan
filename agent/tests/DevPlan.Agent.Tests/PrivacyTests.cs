using System.Text.Json;
using DevPlan.Agent;

namespace DevPlan.Agent.Tests;

public sealed class PrivacyTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "devplan-privacy-" + Guid.NewGuid());

    [Fact]
    public void Snapshot_does_not_contain_prompt_text_or_tool_names_when_disabled()
    {
        var scan = new JournalScan();
        scan.Records.Add(TestJournal.Prompt("s1", "2026-12-01T10:00:00Z"));
        scan.Records.Add(TestJournal.Event("s1", "2026-12-01T10:01:00Z", tools: 1));
        var session = Assert.Single(new UsageCalculator(clock: new FixedClock()).Calculate(scan).Sessions);
        using var spool = new SpoolStore(Path.Combine(directory, "spool.db"));
        var config = new AgentConfigResponse(
            "1.0", Guid.NewGuid(), 60, 300, 300, 1800, 500, 1_048_576, "0.1.0",
            new PrivacyResponse(true, true, false), [], DateTimeOffset.UtcNow);

        var built = AgentApplication.BuildSnapshot(session, "Europe/Moscow", config, spool, out var envelope, out _);

        Assert.True(built);
        var json = JsonSerializer.Serialize(envelope!.Payload, IngestJson.Options);
        Assert.DoesNotContain("SECRET_PROMPT", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Read", json, StringComparison.Ordinal);
    }

    public void Dispose()
    {
        try
        {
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

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.Parse("2026-12-01T15:00:00Z");
    }
}
