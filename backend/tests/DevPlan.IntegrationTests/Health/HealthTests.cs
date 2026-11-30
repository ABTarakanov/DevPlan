using System.Net;
using DevPlan.IntegrationTests.Infrastructure;
using static DevPlan.IntegrationTests.Infrastructure.AuthTestKit;

namespace DevPlan.IntegrationTests.Health;

public sealed class HealthTests(ApiFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task Health_reports_healthy_database()
    {
        using var client = Factory.CreateBrowser();

        using var response = await client.GetAsync("/health", Ct);

        AssertStatus(HttpStatusCode.OK, response);
        var body = await response.JsonAsync();
        Assert.Equal("Healthy", body.GetProperty("Status").GetString());
        Assert.Equal("Healthy", body.GetProperty("Database").GetString());
    }
}
