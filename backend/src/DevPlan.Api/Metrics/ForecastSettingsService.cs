using DevPlan.Domain.Organizations;
using DevPlan.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Api.Metrics;

/// <summary>
/// Пороги прогноза и алертов хранятся в организации. Значения по умолчанию совпадают с ТЗ,
/// чтобы свежая база работала без отдельной настройки.
/// </summary>
public sealed class ForecastSettingsService(DevPlanDbContext db)
{
    public async Task<ForecastThresholds> GetAsync(CancellationToken cancellationToken)
    {
        var organization = await db.Organizations.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == Organization.DefaultId, cancellationToken);
        return Map(organization);
    }

    public async Task<ForecastThresholds> UpdateAsync(
        UpdateForecastSettingsRequest request, CancellationToken cancellationToken)
    {
        if (request.PlanFactWarningPercent >= request.PlanFactCriticalPercent)
        {
            throw new ForecastSettingsException(
                "Порог критичного отклонения должен быть больше порога предупреждения.");
        }

        var organization = await db.Organizations
            .SingleOrDefaultAsync(item => item.Id == Organization.DefaultId, cancellationToken)
            ?? throw new ForecastSettingsException("Организация не найдена.");

        organization.PlanFactWarningPercent = request.PlanFactWarningPercent;
        organization.PlanFactCriticalPercent = request.PlanFactCriticalPercent;
        organization.AtRiskDays = request.AtRiskDays;
        organization.IdleStageDays = request.IdleStageDays;
        organization.AgentOfflineHours = request.AgentOfflineHours;
        organization.TokenSpikeMultiplier = request.TokenSpikeMultiplier;
        organization.TokenSpikeMinTokens = request.TokenSpikeMinTokens;
        await db.SaveChangesAsync(cancellationToken);
        return Map(organization);
    }

    private static ForecastThresholds Map(Organization? organization) => new(
        organization?.PlanFactWarningPercent ?? Organization.DefaultPlanFactWarningPercent,
        organization?.PlanFactCriticalPercent ?? Organization.DefaultPlanFactCriticalPercent,
        organization?.AtRiskDays ?? Organization.DefaultAtRiskDays,
        organization?.IdleStageDays ?? Organization.DefaultIdleStageDays,
        organization?.AgentOfflineHours ?? Organization.DefaultAgentOfflineHours,
        organization?.TokenSpikeMultiplier ?? Organization.DefaultTokenSpikeMultiplier,
        organization?.TokenSpikeMinTokens ?? Organization.DefaultTokenSpikeMinTokens);
}

public sealed class ForecastSettingsException(string message) : Exception(message);
