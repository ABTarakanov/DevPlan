using DevPlan.Api.Metrics;
using DevPlan.Domain.Metrics;
using DevPlan.Domain.Projects;

namespace DevPlan.UnitTests.Metrics;

public sealed class MetricsMathTests
{
    [Fact]
    public void Percent_and_progress_handle_missing_plan_and_cap_tokens_at_hundred()
    {
        Assert.Equal(50m, MetricsMath.Percent(500, 1000));
        Assert.Equal(33.33m, MetricsMath.Percent(1, 3));
        Assert.Null(MetricsMath.Percent(10, 0));
        Assert.Null(MetricsMath.Percent(null, 100));
        Assert.Null(MetricsMath.Percent(10, null));

        Assert.Equal(50m, MetricsMath.Progress(4, 2, null, null));
        Assert.Equal(40m, MetricsMath.Progress(0, 0, 400, 1000));
        Assert.Equal(100m, MetricsMath.Progress(0, 0, 2000, 1000));
        Assert.Null(MetricsMath.Progress(0, 0, null, 1000));
        Assert.Null(MetricsMath.Progress(0, 0, 100, null));
    }

    [Fact]
    public void Coefficient_of_variation_uses_standard_deviation_over_mean()
    {
        Assert.Equal(0m, MetricsMath.CoefficientOfVariation([100, 100, 100]));
        Assert.Equal(0.3333m, MetricsMath.CoefficientOfVariation([100, 200]));
        Assert.Null(MetricsMath.CoefficientOfVariation([]));
        Assert.Null(MetricsMath.CoefficientOfVariation([0, 0]));
    }

    [Fact]
    public void Confidence_requires_active_days_and_low_variation_for_high()
    {
        Assert.Equal(ForecastConfidence.Low, MetricsMath.Confidence(4, 0.1m));
        Assert.Equal(ForecastConfidence.Medium, MetricsMath.Confidence(5, null));
        Assert.Equal(ForecastConfidence.Medium, MetricsMath.Confidence(10, 0.6m));
        Assert.Equal(ForecastConfidence.High, MetricsMath.Confidence(10, 0.4m));
        Assert.Equal(ForecastConfidence.Low, MetricsMath.Confidence(14, 1.1m));
    }

    [Fact]
    public void Eta_respects_zero_remaining_zero_velocity_and_one_year_horizon()
    {
        var today = new DateOnly(2026, 12, 2);

        Assert.Equal(today, MetricsMath.EtaFromDailyVelocity(2, 0, today, out var noHorizon));
        Assert.False(noHorizon);

        Assert.Null(MetricsMath.EtaFromDailyVelocity(0, 10, today, out var zeroVelocity));
        Assert.False(zeroVelocity);

        Assert.Equal(today.AddDays(5), MetricsMath.EtaFromDailyVelocity(2, 10, today, out _));
        Assert.Null(MetricsMath.EtaFromDailyVelocity(0.1, 100, today, out var beyondHorizon));
        Assert.True(beyondHorizon);

        Assert.Equal(today.AddDays(365), MetricsMath.EtaFromDailyVelocity(10, 3650, today, out var atHorizon));
        Assert.False(atHorizon);
    }

    [Fact]
    public void Health_follows_due_date_risk_window_and_progress()
    {
        var today = new DateOnly(2026, 12, 2);
        var due = today.AddDays(10);

        Assert.Equal(
            StageHealth.Done,
            MetricsMath.Health(StageStatus.Closed, due, null, false, 100m, today, 7));
        Assert.Equal(
            StageHealth.NoDue,
            MetricsMath.Health(StageStatus.InProgress, null, today, false, 50m, today, 7));
        Assert.Equal(
            StageHealth.NoData,
            MetricsMath.Health(StageStatus.InProgress, due, null, false, 50m, today, 7));
        Assert.Equal(
            StageHealth.Overdue,
            MetricsMath.Health(StageStatus.InProgress, today.AddDays(-1), today.AddDays(5), false, 50m, today, 7));
        Assert.Equal(
            StageHealth.Overdue,
            MetricsMath.Health(StageStatus.InProgress, today.AddDays(-1), null, false, 0m, today, 7));
        Assert.Equal(
            StageHealth.Overdue,
            MetricsMath.Health(StageStatus.InProgress, due, null, true, 50m, today, 7));
        Assert.Equal(
            StageHealth.AtRisk,
            MetricsMath.Health(StageStatus.InProgress, due, due.AddDays(3), false, 50m, today, 7));
        Assert.Equal(
            StageHealth.Overdue,
            MetricsMath.Health(StageStatus.InProgress, due, due.AddDays(8), false, 50m, today, 7));
        Assert.Equal(
            StageHealth.OnTrack,
            MetricsMath.Health(StageStatus.InProgress, due, due, false, 50m, today, 7));
    }

    [Fact]
    public void Deviation_uses_warning_and_critical_thresholds()
    {
        Assert.Equal(PlanFactDeviation.NoPlan, MetricsMath.Deviation(null, 110m, 130m));
        Assert.Equal(PlanFactDeviation.OnTrack, MetricsMath.Deviation(109m, 110m, 130m));
        Assert.Equal(PlanFactDeviation.Warning, MetricsMath.Deviation(110m, 110m, 130m));
        Assert.Equal(PlanFactDeviation.Critical, MetricsMath.Deviation(130m, 110m, 130m));
    }
}
