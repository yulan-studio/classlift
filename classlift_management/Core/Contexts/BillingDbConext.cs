using Core.Models;
using Microsoft.EntityFrameworkCore;

namespace Core.Contexts;

/// <summary>
/// Minimal Platform registry context. Feature entitlement is loaded through
/// the Platform API rather than by reading Billing tables directly.
/// </summary>
public class BillingDbContext : DbContext
{
    public BillingDbContext(DbContextOptions<BillingDbContext> options) : base(options) { }

    public virtual DbSet<TenantRegistry> TenantRegistries { get; set; }
    public virtual DbSet<Organization> Organizations { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TenantRegistry>(entity =>
        {
            entity.ToTable("tenantregistry");
            entity.HasKey(e => e.TenantRegistryId);
            entity.Property(e => e.TenantRegistryId).HasColumnName("TenantRegistryId");
            entity.Property(e => e.OrganizationId).HasColumnName("OrganizationId");
            entity.Property(e => e.DatabaseName).HasColumnName("DatabaseName");
            entity.Property(e => e.Subdomain).HasColumnName("Subdomain");
            entity.Property(e => e.CustomDomain).HasColumnName("CustomDomain");
            entity.Property(e => e.IsActive).HasColumnName("IsActive");
            entity.HasOne(e => e.Organization).WithMany(e => e.TenantRegistries)
                .HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_TenantRegistry_Organizations");
        });

        modelBuilder.Entity<Organization>(entity =>
        {
            entity.ToTable("organizations");
            entity.HasKey(e => e.OrganizationId);
            entity.Property(e => e.OrganizationId).HasColumnName("OrganizationID");
            entity.Property(e => e.OrganizationName).HasColumnName("OrganizationName").HasMaxLength(200);
            entity.Property(e => e.ContactName).HasColumnName("ContactName").HasMaxLength(200);
            entity.Property(e => e.ContactEmail).HasColumnName("ContactEmail").HasMaxLength(200);
            entity.Property(e => e.ContactPhone).HasColumnName("ContactPhone").HasMaxLength(50);
            entity.Property(e => e.CurrentPlanId).HasColumnName("CurrentPlanID");
            entity.Property(e => e.IsActive).HasColumnName("IsActive").HasDefaultValue(true);
            entity.Property(e => e.CreatedAt).HasColumnName("CreatedAt").HasDefaultValueSql("CURRENT_TIMESTAMP");
            entity.Property(e => e.UpdatedAt).HasColumnName("UpdatedAt");
            entity.Property(e => e.CreatedBy).HasColumnName("CreatedBy").HasMaxLength(50);
            entity.HasIndex(e => e.IsActive).HasDatabaseName("IDX_Organizations_IsActive");
        });
    }
}
