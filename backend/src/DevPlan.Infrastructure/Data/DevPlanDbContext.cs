using DevPlan.Domain.Organizations;
using DevPlan.Domain.Security;
using DevPlan.Domain.Users;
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

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Organization>(organization =>
        {
            organization.ToTable("organizations");
            organization.HasKey(o => o.Id);
            organization.Property(o => o.Name).HasMaxLength(200).IsRequired();
            organization.Property(o => o.TimeZone).HasMaxLength(AppUser.TimeZoneMaxLength).IsRequired();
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
            setting.Property(s => s.TwoFactorRequired).HasDefaultValue(true);
            // Существующая база после миграции — «включено»: поведение не меняется, пока администратор сам не выключит.
            setting.HasData(new SecuritySetting
            {
                Id = SecuritySetting.SingletonId,
                TwoFactorRequired = true,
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

        builder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");
    }
}
