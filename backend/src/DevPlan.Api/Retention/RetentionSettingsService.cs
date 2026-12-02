using DevPlan.Domain.Organizations;
using DevPlan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Retention;

/// <summary>Сроки хранения в организации: значения по умолчанию — из ТЗ 8.4.</summary>
public sealed class RetentionSettingsService(DevPlanDbContext db)
{
    public async Task<RetentionSettings> GetAsync(CancellationToken cancellationToken)
    {
        var organization = await db.Organizations.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == Organization.DefaultId, cancellationToken);
        return Map(organization);
    }

    public async Task<RetentionSettings> UpdateAsync(
        UpdateRetentionSettingsRequest request, CancellationToken cancellationToken)
    {
        var organization = await db.Organizations
            .SingleOrDefaultAsync(item => item.Id == Organization.DefaultId, cancellationToken)
            ?? throw new RetentionSettingsException("Организация не найдена.");

        organization.RetentionTurnsDays = request.TurnsDays;
        organization.RetentionSessionsMonths = request.SessionsMonths;
        organization.RetentionCommitsMonths = request.CommitsMonths;
        organization.RetentionDailyMetricsMonths = request.DailyMetricsMonths;
        organization.RetentionForecastMonths = request.ForecastMonths;
        organization.RetentionAuditMonths = request.AuditMonths;
        organization.RetentionIngestDays = request.IngestDays;
        organization.RetentionAlertsMonths = request.AlertsMonths;
        await db.SaveChangesAsync(cancellationToken);
        return Map(organization);
    }

    private static RetentionSettings Map(Organization? organization) => new(
        organization?.RetentionTurnsDays ?? Organization.DefaultRetentionTurnsDays,
        organization?.RetentionSessionsMonths ?? Organization.DefaultRetentionSessionsMonths,
        organization?.RetentionCommitsMonths ?? Organization.DefaultRetentionCommitsMonths,
        organization?.RetentionDailyMetricsMonths ?? Organization.DefaultRetentionDailyMetricsMonths,
        organization?.RetentionForecastMonths ?? Organization.DefaultRetentionForecastMonths,
        organization?.RetentionAuditMonths ?? Organization.DefaultRetentionAuditMonths,
        organization?.RetentionIngestDays ?? Organization.DefaultRetentionIngestDays,
        organization?.RetentionAlertsMonths ?? Organization.DefaultRetentionAlertsMonths);
}

public sealed class RetentionSettingsException(string message) : Exception(message);
