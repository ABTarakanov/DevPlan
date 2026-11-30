using DevPlan.Domain.Organizations;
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

        builder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles");
        builder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
        builder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");
    }
}
