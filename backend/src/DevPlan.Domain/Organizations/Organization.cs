namespace DevPlan.Domain.Organizations;

/// <summary>
/// Организация — tenant DevPlan. В MVP одна организация; поле нужно, чтобы данные и права
/// не пришлось перестраивать при переходе к нескольким компаниям.
/// </summary>
public class Organization
{
    /// <summary>Идентификатор организации по умолчанию (сид первой миграции).</summary>
    public static readonly Guid DefaultId = new("0f1e2d3c-4b5a-6978-8796-a5b4c3d2e1f0");

    public Guid Id { get; set; }

    public string Name { get; set; } = "DevPlan";

    /// <summary>Часовой пояс организации в формате IANA.</summary>
    public string TimeZone { get; set; } = "Europe/Moscow";

    public DateTimeOffset CreatedAt { get; set; } = new(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
}
