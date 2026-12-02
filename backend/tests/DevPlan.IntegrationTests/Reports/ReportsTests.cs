using System.Net;
using System.Net.Http.Json;
using System.Text;
using DevPlan.Domain.Users;
using DevPlan.IntegrationTests.Infrastructure;
using static DevPlan.IntegrationTests.Infrastructure.AuthTestKit;

namespace DevPlan.IntegrationTests.Reports;

/// <summary>Отчёты по проекту и сотруднику, экспорт CSV/XLSX, права и аудит просмотров.</summary>
public sealed class ReportsTests(ApiFactory factory) : IntegrationTest(factory)
{
    [Fact]
    public async Task Project_and_employee_reports_export_and_audit_access()
    {
        var admin = await AdminBrowserAsync();
        var developer = await Factory.CreateUserWithTwoFactorAsync("developer", AccessRoles.Developer);
        var viewer = await Factory.CreateUserWithTwoFactorAsync("viewer", AccessRoles.Viewer);
        using var developerBrowser = Factory.CreateBrowser();
        using var viewerBrowser = Factory.CreateBrowser();
        await developerBrowser.SignInWithTwoFactorAsync(Factory, "developer");
        await viewerBrowser.SignInWithTwoFactorAsync(Factory, "viewer");

        var (projectId, _) = await CreateProjectAndStageAsync(admin);

        using var projectReport = await admin.GetApiAsync($"/api/v1/reports/project/{projectId}");
        AssertStatus(HttpStatusCode.OK, projectReport);
        var projectBody = await projectReport.JsonAsync();
        Assert.Equal("accounting", projectBody.GetProperty("Project").GetProperty("Key").GetString());
        Assert.Equal(1, projectBody.GetProperty("Stages").GetArrayLength());
        Assert.Equal(1, projectBody.GetProperty("Summary").GetProperty("Stages").GetInt32());
        Assert.True(projectBody.GetProperty("RedmineLines").GetArrayLength() >= 1);

        using var employeeReport = await admin.GetApiAsync(
            $"/api/v1/reports/employee/{developer.User.Id}?from=2026-11-01&to=2026-12-02");
        AssertStatus(HttpStatusCode.OK, employeeReport);
        var employeeBody = await employeeReport.JsonAsync();
        Assert.Equal(developer.User.Id,
            employeeBody.GetProperty("User").GetProperty("Id").GetGuid());
        Assert.Equal(0, employeeBody.GetProperty("Totals").GetProperty("TokensTotal").GetInt64());

        using var selfReport = await developerBrowser.GetApiAsync(
            $"/api/v1/reports/employee/{developer.User.Id}?from=2026-11-01&to=2026-12-02");
        AssertStatus(HttpStatusCode.OK, selfReport);

        using var foreignReport = await developerBrowser.GetApiAsync(
            $"/api/v1/reports/employee/{viewer.User.Id}?from=2026-11-01&to=2026-12-02");
        AssertStatus(HttpStatusCode.Forbidden, foreignReport);
        using var viewerProject = await viewerBrowser.GetApiAsync(
            $"/api/v1/reports/project/{projectId}");
        AssertStatus(HttpStatusCode.Forbidden, viewerProject);

        using var csv = await admin.GetApiAsync(
            $"/api/v1/reports/export?kind=Project&format=Csv&projectId={projectId}");
        AssertStatus(HttpStatusCode.OK, csv);
        Assert.Equal("text/csv", csv.Content.Headers.ContentType?.MediaType);
        Assert.Contains("attachment", csv.Content.Headers.ContentDisposition?.ToString());
        var csvBytes = await csv.Content.ReadAsByteArrayAsync(Ct);
        Assert.Equal([0xEF, 0xBB, 0xBF], csvBytes.Take(3).ToArray());
        Assert.Contains("Ключ", Encoding.UTF8.GetString(csvBytes[3..]));

        using var xlsx = await admin.GetApiAsync(
            $"/api/v1/reports/export?kind=Employee&format=Xlsx&userId={developer.User.Id}" +
            "&from=2026-11-01&to=2026-12-02");
        AssertStatus(HttpStatusCode.OK, xlsx);
        var xlsxBytes = await xlsx.Content.ReadAsByteArrayAsync(Ct);
        Assert.Equal([0x50, 0x4B], xlsxBytes.Take(2).ToArray());

        using var viewerExport = await viewerBrowser.GetApiAsync(
            $"/api/v1/reports/export?kind=Project&format=Csv&projectId={projectId}");
        AssertStatus(HttpStatusCode.Forbidden, viewerExport);

        using var audit = await admin.GetApiAsync("/api/v1/audit?pageSize=50");
        AssertStatus(HttpStatusCode.OK, audit);
        var actions = (await audit.JsonAsync()).GetProperty("Items").EnumerateArray()
            .Select(item => item.GetProperty("Action").GetString())
            .ToList();
        Assert.Contains("report.project.view", actions);
        Assert.Contains("report.employee.view", actions);
        Assert.Contains("report.export", actions);

        using var viewerAudit = await viewerBrowser.GetApiAsync("/api/v1/audit");
        AssertStatus(HttpStatusCode.Forbidden, viewerAudit);
    }

    private async Task<HttpClient> AdminBrowserAsync()
    {
        await Factory.CreateUserWithTwoFactorAsync("admin");
        var admin = Factory.CreateBrowser();
        await admin.SignInWithTwoFactorAsync(Factory, "admin");
        return admin;
    }

    private async Task<(Guid ProjectId, Guid StageId)> CreateProjectAndStageAsync(HttpClient admin)
    {
        using var project = await admin.PostApiAsync("/api/v1/projects", new
        {
            Key = "accounting",
            Name = "Бухгалтерия",
        });
        AssertStatus(HttpStatusCode.Created, project);
        var projectId = (await project.JsonAsync()).GetProperty("Id").GetGuid();
        using var stage = await admin.PostApiAsync($"/api/v1/projects/{projectId}/stages", new
        {
            Key = "06",
            Title = "Отчёты",
        });
        AssertStatus(HttpStatusCode.Created, stage);
        return (projectId, (await stage.JsonAsync()).GetProperty("Id").GetGuid());
    }
}
