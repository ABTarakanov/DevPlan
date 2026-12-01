using DevPlan.Agent;

namespace DevPlan.Agent.Tests;

public sealed class GitScannerTests
{
    [Fact]
    public void Parses_commits_and_numstat()
    {
        var unit = "\u001f";
        const string sha = "56df80e9a1b2c3d4e5f6a7b8c9d0e1f2a3b4c5d6";
        var output = string.Join('\n',
            $"{sha}{unit}56df80e{unit}2026-11-30T21:40:00+03:00{unit}dev@example.com{unit}Стадия 02c{unit}HEAD -> stage/02c, origin/stage/02c",
            "12\t3\tsrc/a.cs",
            "4\t0\tsrc/b.cs",
            "-\t-\timage.png",
            $"{sha}{unit}56df80e{unit}2026-11-30T22:00:00+03:00{unit}dev@example.com{unit}Second{unit}");

        var commits = GitScanner.Parse(output);

        Assert.Equal(2, commits.Count);
        Assert.Equal(sha, commits[0].Sha);
        Assert.Equal("stage/02c", commits[0].Branch);
        Assert.Equal(3, commits[0].FilesChanged);
        Assert.Equal(16, commits[0].Insertions);
        Assert.Equal(3, commits[0].Deletions);
        Assert.Null(commits[1].Branch);
    }
}
