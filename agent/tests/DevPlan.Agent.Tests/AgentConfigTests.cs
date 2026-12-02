using DevPlan.Agent;

namespace DevPlan.Agent.Tests;

public sealed class AgentConfigTests
{
    [Fact]
    public void Loads_yaml_with_underscore_names_and_defaults()
    {
        var path = Path.Combine(Path.GetTempPath(), "devplan-config-" + Guid.NewGuid() + ".yaml");
        File.WriteAllText(path, """
            service_url: https://devplan.test
            timezone: Europe/Moscow
            claude_projects_dir: C:\logs
            repositories:
              - path: D:\Work\Repo
                project_key: repo
                repository_url: https://git.test/repo.git
            privacy:
              send_commit_subject: false
              send_commit_author: false
              send_tool_names: true
            """);
        try
        {
            var config = ConfigLoader.Load(path);

            Assert.Equal("https://devplan.test", config.ServiceUrl);
            Assert.Equal("Europe/Moscow", config.TimeZone);
            Assert.Equal("repo", config.Repositories.Single().ProjectKey);
            Assert.Equal(@"^stage/(?<key>[0-9]+[a-z]?)-", config.Repositories.Single().StagePattern);
            Assert.False(config.Privacy.SendCommitSubject);
            Assert.True(config.Privacy.SendToolNames);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Loads_opencode_db_key_from_contract()
    {
        var path = Path.Combine(Path.GetTempPath(), "devplan-config-" + Guid.NewGuid() + ".yaml");
        File.WriteAllText(path, """
            service_url: http://localhost:5081
            opencode_db: C:\data\opencode.db
            repositories:
              - path: D:\Work\Repo
                project_key: repo
                repository_url: https://git.test/repo.git
            """);
        try
        {
            var config = ConfigLoader.Load(path);

            Assert.Equal(@"C:\data\opencode.db", config.OpenCodeDb);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Rejects_config_without_repositories()
    {
        var path = Path.Combine(Path.GetTempPath(), "devplan-config-" + Guid.NewGuid() + ".yaml");
        File.WriteAllText(path, "service_url: http://localhost\nrepositories: []\n");
        try
        {
            Assert.Throws<AgentException>(() => ConfigLoader.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
