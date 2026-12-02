using DevPlan.Domain.Audit;
using DevPlan.Domain.Harness;
using DevPlan.Domain.Metrics;
using DevPlan.Domain.Organizations;
using DevPlan.Domain.Projects;
using DevPlan.Domain.Security;
using DevPlan.Domain.Users;
using DevPlan.Domain.Workload;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace DevPlan.Infrastructure.Data;

/// <summary>
/// База DevPlan. Таблицы Identity названы без префикса <c>AspNet</c>; <c>snake_case</c> включает
/// <see cref="DatabaseSetup"/>. Роли и организация по умолчанию заданы сидом миграции.
/// </summary>
public class DevPlanDbContext : IdentityDbContext<AppUser, AppRole, Guid>
{
    public DevPlanDbContext(DbContextOptions<DevPlanDbContext> options)
        : base(options)
    {
    }

    protected DevPlanDbContext(DbContextOptions options)
        : base(options)
    {
    }

    public DbSet<Organization> Organizations => Set<Organization>();

    public DbSet<SecuritySetting> SecuritySettings => Set<SecuritySetting>();

    public DbSet<SecuritySettingChange> SecuritySettingChanges => Set<SecuritySettingChange>();

    public DbSet<Agent> Agents => Set<Agent>();

    public DbSet<AgentToken> AgentTokens => Set<AgentToken>();

    public DbSet<EnrollmentToken> EnrollmentTokens => Set<EnrollmentToken>();

    public DbSet<IngestBatch> IngestBatches => Set<IngestBatch>();

    public DbSet<IngestEvent> IngestEvents => Set<IngestEvent>();

    public DbSet<WorkSession> WorkSessions => Set<WorkSession>();

    public DbSet<WorkTurn> WorkTurns => Set<WorkTurn>();

    public DbSet<WorkSessionBranchToken> WorkSessionBranchTokens => Set<WorkSessionBranchToken>();

    public DbSet<Commit> Commits => Set<Commit>();

    public DbSet<AgentError> AgentErrors => Set<AgentError>();

    public DbSet<UsageReconciliation> UsageReconciliations => Set<UsageReconciliation>();

    public DbSet<Project> Projects => Set<Project>();

    public DbSet<ProjectRepository> ProjectRepositories => Set<ProjectRepository>();

    public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();

    public DbSet<Stage> Stages => Set<Stage>();

    public DbSet<StageStatusHistory> StageStatusHistory => Set<StageStatusHistory>();

    public DbSet<StageBranchMapping> StageBranchMappings => Set<StageBranchMapping>();

    public DbSet<StagePlan> StagePlans => Set<StagePlan>();

    public DbSet<StageStep> StageSteps => Set<StageStep>();

    public DbSet<ManualTimeEntry> ManualTimeEntries => Set<ManualTimeEntry>();

    public DbSet<Absence> Absences => Set<Absence>();

    public DbSet<ForecastSnapshot> ForecastSnapshots => Set<ForecastSnapshot>();

    public DbSet<Alert> Alerts => Set<Alert>();

    public DbSet<DailyMetric> DailyMetrics => Set<DailyMetric>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Organization>(organization =>
        {
            organization.ToTable("organizations");
            organization.HasKey(o => o.Id);
            organization.Property(o => o.Name).HasMaxLength(200).IsRequired();
            organization.Property(o => o.TimeZone).HasMaxLength(AppUser.TimeZoneMaxLength).IsRequired();
            organization.Property(o => o.PlanFactWarningPercent).HasPrecision(9, 2);
            organization.Property(o => o.PlanFactCriticalPercent).HasPrecision(9, 2);
            organization.Property(o => o.TokenSpikeMultiplier).HasPrecision(9, 2);
            organization.Property(o => o.RetentionTurnsDays)
                .HasDefaultValue(Organization.DefaultRetentionTurnsDays);
            organization.Property(o => o.RetentionSessionsMonths)
                .HasDefaultValue(Organization.DefaultRetentionSessionsMonths);
            organization.Property(o => o.RetentionCommitsMonths)
                .HasDefaultValue(Organization.DefaultRetentionCommitsMonths);
            organization.Property(o => o.RetentionDailyMetricsMonths)
                .HasDefaultValue(Organization.DefaultRetentionDailyMetricsMonths);
            organization.Property(o => o.RetentionForecastMonths)
                .HasDefaultValue(Organization.DefaultRetentionForecastMonths);
            organization.Property(o => o.RetentionAuditMonths)
                .HasDefaultValue(Organization.DefaultRetentionAuditMonths);
            organization.Property(o => o.RetentionIngestDays)
                .HasDefaultValue(Organization.DefaultRetentionIngestDays);
            organization.Property(o => o.RetentionAlertsMonths)
                .HasDefaultValue(Organization.DefaultRetentionAlertsMonths);
            organization.HasData(new Organization
            {
                Id = Organization.DefaultId,
                Name = "DevPlan",
                TimeZone = "Europe/Moscow",
                CreatedAt = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero),
            });
        });

        builder.Entity<AppUser>(user =>
        {
            user.ToTable("users");
            user.Property(u => u.DisplayName).HasMaxLength(AppUser.DisplayNameMaxLength).IsRequired();
            user.Property(u => u.TimeZone).HasMaxLength(AppUser.TimeZoneMaxLength).IsRequired();
            user.Property(u => u.CapacityMinutesPerDay).HasDefaultValue(AppUser.DefaultCapacityMinutesPerDay);
            user.Property(u => u.OrganizationId).HasDefaultValue(Organization.DefaultId);
            user.HasOne<Organization>()
                .WithMany()
                .HasForeignKey(u => u.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            user.HasIndex(u => u.OrganizationId);
        });

        builder.Entity<AppRole>(role =>
        {
            role.ToTable("roles");
            role.HasData(AccessRoles.All.Select(item => new AppRole
            {
                Id = item.Id,
                Name = item.Name,
                NormalizedName = item.Name.ToUpperInvariant(),
                ConcurrencyStamp = item.Id.ToString(),
            }));
        });

        builder.Entity<SecuritySetting>(setting =>
        {
            setting.ToTable("security_settings");
            setting.HasKey(s => s.Id);
            setting.Property(s => s.TwoFactorRequired).HasDefaultValue(false);
            // Новая база — «выключено»: вход по логину и паролю; второй фактор администратор включает осознанно.
            setting.HasData(new SecuritySetting
            {
                Id = SecuritySetting.SingletonId,
                TwoFactorRequired = false,
                UpdatedAt = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
            });
        });

        builder.Entity<SecuritySettingChange>(change =>
        {
            change.ToTable("security_setting_changes");
            change.HasKey(c => c.Id);
            change.Property(c => c.Source).HasConversion<string>().HasMaxLength(32);
            change.Property(c => c.Setting).HasMaxLength(SecuritySettingChange.SettingMaxLength).IsRequired();
            change.HasIndex(c => c.ChangedAt);
            change.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(c => c.ChangedBy)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("fk_security_setting_changes_users_changed_by");
        });

        builder.Entity<Agent>(agent =>
        {
            agent.ToTable("agents");
            agent.HasKey(a => a.Id);
            agent.Property(a => a.MachineId).HasMaxLength(Agent.MachineIdMaxLength).IsRequired();
            agent.Property(a => a.Name).HasMaxLength(Agent.NameMaxLength).IsRequired();
            agent.Property(a => a.Os).HasMaxLength(Agent.OsMaxLength).IsRequired();
            agent.Property(a => a.Version).HasMaxLength(Agent.VersionMaxLength).IsRequired();
            agent.Property(a => a.TimeZone).HasMaxLength(Agent.TimeZoneMaxLength).IsRequired();
            agent.Property(a => a.LastStatus).HasMaxLength(Agent.StatusMaxLength).IsRequired();
            agent.Property(a => a.Status).HasConversion<string>().HasMaxLength(Agent.StatusMaxLength);
            agent.HasIndex(a => a.UserId);
            agent.HasIndex(a => a.LastSeenAt);
            agent.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AgentToken>(token =>
        {
            token.ToTable("agent_tokens");
            token.HasKey(t => t.Id);
            token.Property(t => t.TokenPrefix).HasMaxLength(AgentToken.PrefixMaxLength).IsRequired();
            token.Property(t => t.TokenHash).HasMaxLength(AgentToken.HashMaxLength).IsRequired();
            token.Property(t => t.Scopes).HasMaxLength(AgentToken.ScopesMaxLength).IsRequired();
            token.HasIndex(t => t.TokenHash).IsUnique();
            token.HasOne(t => t.Agent)
                .WithMany()
                .HasForeignKey(t => t.AgentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<EnrollmentToken>(token =>
        {
            token.ToTable("enrollment_tokens");
            token.HasKey(t => t.Id);
            token.Property(t => t.TokenHash).HasMaxLength(EnrollmentToken.HashMaxLength).IsRequired();
            token.HasIndex(t => t.TokenHash).IsUnique();
            token.HasIndex(t => t.ExpiresAt);
            token.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<IngestBatch>(batch =>
        {
            batch.ToTable("ingest_batches");
            batch.HasKey(b => b.Id);
            batch.Property(b => b.BatchId).HasMaxLength(IngestBatch.BatchIdMaxLength).IsRequired();
            batch.Property(b => b.Status).HasMaxLength(IngestBatch.StatusMaxLength).IsRequired();
            batch.Property(b => b.ResponseJson).IsRequired();
            batch.HasIndex(b => new { b.AgentId, b.BatchId }).IsUnique();
            batch.HasIndex(b => b.ReceivedAt);
        });

        builder.Entity<IngestEvent>(item =>
        {
            item.ToTable("ingest_events");
            item.HasKey(e => e.Id);
            item.Property(e => e.EventId).HasMaxLength(IngestEvent.EventIdMaxLength).IsRequired();
            item.Property(e => e.Type).HasMaxLength(IngestEvent.TypeMaxLength).IsRequired();
            item.Property(e => e.BatchId).HasMaxLength(IngestBatch.BatchIdMaxLength).IsRequired();
            item.Property(e => e.Status).HasMaxLength(IngestBatch.StatusMaxLength).IsRequired();
            item.Property(e => e.ErrorCode).HasMaxLength(IngestEvent.ErrorCodeMaxLength);
            item.Property(e => e.ErrorMessage).HasMaxLength(IngestEvent.ErrorMessageMaxLength);
            item.HasIndex(e => new { e.AgentId, e.EventId }).IsUnique();
            item.HasIndex(e => e.OccurredAt);
        });

        builder.Entity<WorkSession>(session =>
        {
            session.ToTable("work_sessions");
            session.HasKey(s => s.Id);
            session.Property(s => s.ExternalSessionId).HasMaxLength(WorkSession.ExternalIdMaxLength).IsRequired();
            session.Property(s => s.ProjectKey).HasMaxLength(WorkSession.ProjectKeyMaxLength).IsRequired();
            session.Property(s => s.RepositoryUrl).HasMaxLength(WorkSession.RepositoryUrlMaxLength).IsRequired();
            session.Property(s => s.RepositoryKey).HasMaxLength(WorkSession.RepositoryUrlMaxLength).IsRequired();
            session.Property(s => s.TimeZone).HasMaxLength(WorkSession.TimeZoneMaxLength).IsRequired();
            session.Property(s => s.AgentVersion).HasMaxLength(Agent.VersionMaxLength).IsRequired();
            session.Property(s => s.PayloadHash).HasMaxLength(WorkSession.HashMaxLength).IsRequired();
            session.HasIndex(s => new { s.AgentId, s.ExternalSessionId }).IsUnique();
            session.HasIndex(s => s.StartedAt);
            session.HasIndex(s => new { s.ProjectKey, s.StartedAt });
            session.HasIndex(s => new { s.RepositoryKey, s.StartedAt });
            session.HasIndex(s => new { s.ProjectId, s.StartedAt });
            session.HasOne<Agent>()
                .WithMany()
                .HasForeignKey(s => s.AgentId)
                .OnDelete(DeleteBehavior.Cascade);
            session.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(s => s.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            session.HasOne<Project>()
                .WithMany()
                .HasForeignKey(s => s.ProjectId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<WorkTurn>(turn =>
        {
            turn.ToTable("work_turns");
            turn.HasKey(t => t.Id);
            turn.Property(t => t.TurnId).HasMaxLength(WorkTurn.TurnIdMaxLength).IsRequired();
            turn.Property(t => t.Branch).HasMaxLength(WorkTurn.BranchMaxLength);
            turn.Property(t => t.StageKey).HasMaxLength(WorkTurn.StageKeyMaxLength);
            turn.Property(t => t.Model).HasMaxLength(WorkTurn.ModelMaxLength).IsRequired();
            turn.Property(t => t.ToolNamesJson).HasMaxLength(WorkTurn.ToolNamesMaxLength);
            turn.HasIndex(t => new { t.SessionId, t.TurnId }).IsUnique();
            turn.HasIndex(t => new { t.StageKey, t.StartedAt });
            turn.HasIndex(t => new { t.ProjectId, t.StartedAt });
            turn.HasIndex(t => new { t.StageId, t.StartedAt });
            turn.HasIndex(t => new { t.ProjectId, t.Branch });
            turn.HasOne<WorkSession>()
                .WithMany(s => s.Turns)
                .HasForeignKey(t => t.SessionId)
                .OnDelete(DeleteBehavior.Cascade);
            turn.HasOne<Project>()
                .WithMany()
                .HasForeignKey(t => t.ProjectId)
                .OnDelete(DeleteBehavior.SetNull);
            turn.HasOne<Stage>()
                .WithMany()
                .HasForeignKey(t => t.StageId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<WorkSessionBranchToken>(token =>
        {
            token.ToTable("work_session_branch_tokens");
            token.HasKey(t => t.Id);
            token.Property(t => t.Branch).HasMaxLength(WorkSessionBranchToken.BranchMaxLength).IsRequired();
            token.HasIndex(t => new { t.SessionId, t.Branch }).IsUnique();
            token.HasIndex(t => t.Branch);
            token.HasOne<WorkSession>()
                .WithMany(s => s.BranchTokens)
                .HasForeignKey(t => t.SessionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Commit>(commit =>
        {
            commit.ToTable("commits");
            commit.HasKey(c => c.Id);
            commit.Property(c => c.ProjectKey).HasMaxLength(Commit.ProjectKeyMaxLength).IsRequired();
            commit.Property(c => c.RepositoryUrl).HasMaxLength(Commit.RepositoryUrlMaxLength).IsRequired();
            commit.Property(c => c.RepositoryKey).HasMaxLength(Commit.RepositoryUrlMaxLength).IsRequired();
            commit.Property(c => c.Sha).HasMaxLength(Commit.ShaMaxLength).IsRequired();
            commit.Property(c => c.Branch).HasMaxLength(Commit.BranchMaxLength);
            commit.Property(c => c.AuthorEmail).HasMaxLength(Commit.AuthorMaxLength);
            commit.Property(c => c.Subject).HasMaxLength(Commit.SubjectMaxLength);
            commit.HasIndex(c => new { c.ProjectKey, c.Sha }).IsUnique();
            commit.HasIndex(c => c.CommittedAt);
            commit.HasIndex(c => new { c.RepositoryKey, c.CommittedAt });
            commit.HasIndex(c => new { c.ProjectId, c.CommittedAt });
            commit.HasIndex(c => new { c.StageId, c.CommittedAt });
            commit.HasOne<Agent>()
                .WithMany()
                .HasForeignKey(c => c.AgentId)
                .OnDelete(DeleteBehavior.Cascade);
            commit.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(c => c.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            commit.HasOne<Project>()
                .WithMany()
                .HasForeignKey(c => c.ProjectId)
                .OnDelete(DeleteBehavior.SetNull);
            commit.HasOne<Stage>()
                .WithMany()
                .HasForeignKey(c => c.StageId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<AgentError>(error =>
        {
            error.ToTable("agent_errors");
            error.HasKey(e => e.Id);
            error.Property(e => e.EventId).HasMaxLength(AgentError.EventIdMaxLength).IsRequired();
            error.Property(e => e.Code).HasMaxLength(AgentError.CodeMaxLength).IsRequired();
            error.Property(e => e.Message).HasMaxLength(AgentError.MessageMaxLength).IsRequired();
            error.HasIndex(e => new { e.AgentId, e.OccurredAt });
            error.HasOne<Agent>()
                .WithMany()
                .HasForeignKey(e => e.AgentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<UsageReconciliation>(usage =>
        {
            usage.ToTable("usage_reconciliations");
            usage.HasKey(u => u.Id);
            usage.Property(u => u.ProjectKey).HasMaxLength(UsageReconciliation.ProjectKeyMaxLength).IsRequired();
            usage.Property(u => u.Branch).HasMaxLength(UsageReconciliation.BranchMaxLength);
            usage.Property(u => u.Source).HasMaxLength(UsageReconciliation.SourceMaxLength).IsRequired();
            usage.HasIndex(u => new { u.AgentId, u.Date });
            usage.HasOne<Agent>()
                .WithMany()
                .HasForeignKey(u => u.AgentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Project>(project =>
        {
            project.ToTable("projects");
            project.HasKey(p => p.Id);
            project.Property(p => p.Key).HasMaxLength(Project.KeyMaxLength).IsRequired();
            project.Property(p => p.Name).HasMaxLength(Project.NameMaxLength).IsRequired();
            project.Property(p => p.Description).HasMaxLength(Project.DescriptionMaxLength).IsRequired();
            project.Property(p => p.Status).HasConversion<string>().HasMaxLength(32);
            project.Property(p => p.ArchiveReason).HasMaxLength(Project.ArchiveReasonMaxLength);
            project.HasIndex(p => new { p.OrganizationId, p.Key }).IsUnique();
            project.HasIndex(p => new { p.Status, p.OwnerId });
            project.HasOne<Organization>()
                .WithMany()
                .HasForeignKey(p => p.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            project.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(p => p.OwnerId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<ProjectRepository>(repository =>
        {
            repository.ToTable("project_repositories");
            repository.HasKey(r => r.Id);
            repository.Property(r => r.Provider).HasMaxLength(ProjectRepository.ProviderMaxLength).IsRequired();
            repository.Property(r => r.Url).HasMaxLength(ProjectRepository.UrlMaxLength).IsRequired();
            repository.Property(r => r.RepositoryKey).HasMaxLength(ProjectRepository.RepositoryKeyMaxLength).IsRequired();
            repository.Property(r => r.DefaultBranch).HasMaxLength(ProjectRepository.DefaultBranchMaxLength);
            repository.Property(r => r.StagePattern).HasMaxLength(ProjectRepository.PatternMaxLength).IsRequired();
            repository.Property(r => r.FixPattern).HasMaxLength(ProjectRepository.PatternMaxLength).IsRequired();
            repository.HasIndex(r => new { r.ProjectId, r.RepositoryKey }).IsUnique();
            repository.HasIndex(r => r.RepositoryKey);
            repository.HasOne(r => r.Project)
                .WithMany(p => p.Repositories)
                .HasForeignKey(r => r.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ProjectMember>(member =>
        {
            member.ToTable("project_members");
            member.HasKey(m => m.Id);
            member.Property(m => m.Role).HasMaxLength(ProjectMember.RoleMaxLength).IsRequired();
            member.HasIndex(m => new { m.ProjectId, m.UserId }).IsUnique();
            member.HasIndex(m => m.UserId);
            member.HasOne(m => m.Project)
                .WithMany(p => p.Members)
                .HasForeignKey(m => m.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);
            member.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(m => m.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Stage>(stage =>
        {
            stage.ToTable("stages");
            stage.HasKey(s => s.Id);
            stage.Property(s => s.Key).HasMaxLength(Stage.KeyMaxLength).IsRequired();
            stage.Property(s => s.Title).HasMaxLength(Stage.TitleMaxLength).IsRequired();
            stage.Property(s => s.Status).HasConversion<string>().HasMaxLength(32);
            stage.Property(s => s.Branch).HasMaxLength(Stage.BranchMaxLength);
            stage.Property(s => s.ArchiveReason).HasMaxLength(Stage.ArchiveReasonMaxLength);
            stage.HasIndex(s => new { s.ProjectId, s.Key }).IsUnique();
            stage.HasIndex(s => new { s.ProjectId, s.Status });
            stage.HasIndex(s => s.Branch);
            stage.HasOne(s => s.Project)
                .WithMany(p => p.Stages)
                .HasForeignKey(s => s.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);
            stage.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(s => s.OwnerId)
                .OnDelete(DeleteBehavior.SetNull);
            stage.HasOne<StagePlan>()
                .WithMany()
                .HasForeignKey(s => s.CurrentPlanId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<StagePlan>(plan =>
        {
            plan.ToTable("stage_plans");
            plan.HasKey(p => p.Id);
            plan.Property(p => p.Status).HasConversion<string>().HasMaxLength(32);
            plan.Property(p => p.PlannedTokensBasis).HasConversion<string>().HasMaxLength(16);
            plan.Property(p => p.PlannedActiveHours).HasPrecision(9, 2);
            plan.Property(p => p.PlannedPeopleHours).HasPrecision(9, 2);
            plan.Property(p => p.Note).HasMaxLength(StagePlan.NoteMaxLength);
            plan.Property(p => p.ChangeReason).HasMaxLength(StagePlan.ChangeReasonMaxLength);
            plan.Property(p => p.ArchiveReason).HasMaxLength(StagePlan.ArchiveReasonMaxLength);
            plan.Property(p => p.IdempotencyKey).HasMaxLength(StagePlan.IdempotencyKeyMaxLength);
            plan.HasIndex(p => new { p.StageId, p.Version }).IsUnique();
            plan.HasIndex(p => p.StageId)
                .IsUnique()
                .HasFilter("\"status\" = 'Active'");
            plan.HasIndex(p => new { p.StageId, p.CreatedBy, p.IdempotencyKey })
                .IsUnique()
                .HasFilter("\"idempotency_key\" IS NOT NULL");
            plan.HasIndex(p => p.SourcePlanId);
            plan.HasOne<Stage>()
                .WithMany(s => s.Plans)
                .HasForeignKey(p => p.StageId)
                .OnDelete(DeleteBehavior.Cascade);
            plan.HasOne<StagePlan>()
                .WithMany()
                .HasForeignKey(p => p.SourcePlanId)
                .OnDelete(DeleteBehavior.SetNull);
            plan.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(p => p.CreatedBy)
                .OnDelete(DeleteBehavior.SetNull);
            plan.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(p => p.ApprovedBy)
                .OnDelete(DeleteBehavior.SetNull);
            plan.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(p => p.ArchivedBy)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<StageStep>(step =>
        {
            step.ToTable("stage_steps");
            step.HasKey(s => s.Id);
            step.Property(s => s.Title).HasMaxLength(StageStep.TitleMaxLength).IsRequired();
            step.Property(s => s.EstimateHours).HasPrecision(9, 2);
            step.Property(s => s.Status).HasConversion<string>().HasMaxLength(32);
            step.HasIndex(s => new { s.PlanId, s.Seq }).IsUnique();
            step.HasIndex(s => s.AssigneeId);
            step.HasOne<StagePlan>()
                .WithMany(p => p.Steps)
                .HasForeignKey(s => s.PlanId)
                .OnDelete(DeleteBehavior.Cascade);
            step.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(s => s.AssigneeId)
                .OnDelete(DeleteBehavior.SetNull);
            step.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(s => s.CompletedBy)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<ManualTimeEntry>(entry =>
        {
            entry.ToTable("manual_time_entries");
            entry.HasKey(e => e.Id);
            entry.Property(e => e.Category).HasConversion<string>().HasMaxLength(32);
            entry.Property(e => e.Note).HasMaxLength(ManualTimeEntry.NoteMaxLength);
            entry.Property(e => e.IdempotencyKey).HasMaxLength(ManualTimeEntry.IdempotencyKeyMaxLength);
            entry.HasIndex(e => new { e.UserId, e.WorkDate });
            entry.HasIndex(e => new { e.ProjectId, e.WorkDate });
            entry.HasIndex(e => new { e.StageId, e.WorkDate });
            entry.HasIndex(e => new { e.UserId, e.IdempotencyKey })
                .IsUnique()
                .HasFilter("\"idempotency_key\" IS NOT NULL");
            entry.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entry.HasOne<Project>()
                .WithMany()
                .HasForeignKey(e => e.ProjectId)
                .OnDelete(DeleteBehavior.Restrict);
            entry.HasOne<Stage>()
                .WithMany()
                .HasForeignKey(e => e.StageId)
                .OnDelete(DeleteBehavior.SetNull);
            entry.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(e => e.CreatedBy)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<Absence>(absence =>
        {
            absence.ToTable("absences");
            absence.HasKey(a => a.Id);
            absence.Property(a => a.Type).HasConversion<string>().HasMaxLength(32);
            absence.Property(a => a.Note).HasMaxLength(Absence.NoteMaxLength);
            absence.HasIndex(a => new { a.UserId, a.FromDate });
            absence.HasIndex(a => a.ToDate);
            absence.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            absence.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(a => a.CreatedBy)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<ForecastSnapshot>(snapshot =>
        {
            snapshot.ToTable("forecast_snapshots");
            snapshot.HasKey(item => item.Id);
            snapshot.Property(item => item.Method).HasConversion<string>().HasMaxLength(32);
            snapshot.Property(item => item.Confidence).HasConversion<string>().HasMaxLength(32);
            snapshot.Property(item => item.Health).HasConversion<string>().HasMaxLength(32);
            snapshot.Property(item => item.Velocity).HasPrecision(18, 4);
            snapshot.Property(item => item.Explanation)
                .HasMaxLength(ForecastSnapshot.ExplanationMaxLength)
                .IsRequired();
            snapshot.HasIndex(item => new { item.StageId, item.SnapshotDate }).IsUnique();
            snapshot.HasIndex(item => item.SnapshotDate);
            snapshot.HasOne<Stage>()
                .WithMany()
                .HasForeignKey(item => item.StageId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<Alert>(alert =>
        {
            alert.ToTable("alerts");
            alert.HasKey(item => item.Id);
            alert.Property(item => item.Type).HasConversion<string>().HasMaxLength(32);
            alert.Property(item => item.Severity).HasConversion<string>().HasMaxLength(32);
            alert.Property(item => item.Status).HasConversion<string>().HasMaxLength(32);
            alert.Property(item => item.EntityType)
                .HasMaxLength(Alert.EntityTypeMaxLength)
                .IsRequired();
            alert.Property(item => item.Message)
                .HasMaxLength(Alert.MessageMaxLength)
                .IsRequired();
            alert.HasIndex(item => new { item.Status, item.Severity });
            alert.HasIndex(item => new { item.EntityType, item.EntityId });
            alert.HasIndex(item => new { item.OrganizationId, item.Type, item.EntityId })
                .IsUnique()
                .HasFilter("\"status\" <> 'Resolved'");
            alert.HasOne<Organization>()
                .WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            alert.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(item => item.AcknowledgedBy)
                .OnDelete(DeleteBehavior.SetNull);
            alert.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(item => item.ResolvedBy)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<DailyMetric>(metric =>
        {
            metric.ToTable("daily_metrics");
            metric.HasKey(item => item.Id);
            metric.HasIndex(item => new { item.UserId, item.WorkDate });
            metric.HasIndex(item => new { item.StageId, item.WorkDate });
            metric.HasIndex(item => new { item.ProjectId, item.WorkDate });
            metric.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(item => item.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            metric.HasOne<Project>()
                .WithMany()
                .HasForeignKey(item => item.ProjectId)
                .OnDelete(DeleteBehavior.SetNull);
            metric.HasOne<Stage>()
                .WithMany()
                .HasForeignKey(item => item.StageId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<AuditEntry>(audit =>
        {
            audit.ToTable("audit_log");
            audit.HasKey(item => item.Id);
            audit.Property(item => item.Action).HasMaxLength(AuditEntry.ActionMaxLength).IsRequired();
            audit.Property(item => item.EntityType).HasMaxLength(AuditEntry.EntityTypeMaxLength).IsRequired();
            audit.Property(item => item.EntityId).HasMaxLength(AuditEntry.EntityIdMaxLength);
            audit.Property(item => item.ActorName).HasMaxLength(AuditEntry.ActorNameMaxLength);
            audit.Property(item => item.Ip).HasMaxLength(AuditEntry.IpMaxLength);
            audit.HasIndex(item => item.CreatedAt);
            audit.HasIndex(item => new { item.Action, item.CreatedAt });
            audit.HasIndex(item => new { item.EntityType, item.EntityId });
            audit.HasIndex(item => new { item.ActorId, item.CreatedAt });
            audit.HasOne<Organization>()
                .WithMany()
                .HasForeignKey(item => item.OrganizationId)
                .OnDelete(DeleteBehavior.Restrict);
            audit.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(item => item.ActorId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<StageStatusHistory>(history =>
        {            history.ToTable("stage_status_history");
            history.HasKey(h => h.Id);
            history.Property(h => h.FromStatus).HasConversion<string>().HasMaxLength(32);
            history.Property(h => h.ToStatus).HasConversion<string>().HasMaxLength(32);
            history.Property(h => h.Reason)
                .HasMaxLength(DevPlan.Domain.Projects.StageStatusHistory.ReasonMaxLength)
                .IsRequired();
            history.HasIndex(h => new { h.StageId, h.ChangedAt });
            history.HasOne<Stage>()
                .WithMany(s => s.History)
                .HasForeignKey(h => h.StageId)
                .OnDelete(DeleteBehavior.Cascade);
            history.HasOne<AppUser>()
                .WithMany()
                .HasForeignKey(h => h.ChangedBy)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<StageBranchMapping>(mapping =>
        {
            mapping.ToTable("stage_branch_mappings");
            mapping.HasKey(m => m.Id);
            mapping.Property(m => m.RepositoryKey).HasMaxLength(ProjectRepository.RepositoryKeyMaxLength).IsRequired();
            mapping.Property(m => m.Branch).HasMaxLength(StageBranchMapping.BranchMaxLength).IsRequired();
            mapping.HasIndex(m => new { m.RepositoryKey, m.Branch }).IsUnique();
            mapping.HasIndex(m => m.StageId);
            mapping.HasOne<Project>()
                .WithMany()
                .HasForeignKey(m => m.ProjectId)
                .OnDelete(DeleteBehavior.SetNull);
            mapping.HasOne<Stage>()
                .WithMany()
                .HasForeignKey(m => m.StageId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");
    }
}
