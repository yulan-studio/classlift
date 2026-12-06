using System;
using System.Collections.Generic;
using Billing.Models;
using Microsoft.EntityFrameworkCore;
using Pomelo.EntityFrameworkCore.MySql.Scaffolding.Internal;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;

namespace Billing.Data;

//public partial class BillingDbContext : DbContext
public partial class BillingDbContext : IdentityDbContext
{
    public BillingDbContext()
    {
    }

    public BillingDbContext(DbContextOptions<BillingDbContext> options)
        : base(options)
    {
    }


    public virtual DbSet<BillingRun> BillingRuns { get; set; }
    public virtual DbSet<Feature> Features { get; set; }
    public virtual DbSet<AddOn> AddOns { get; set; }
    public virtual DbSet<PlanAddOnEligibility> PlanAddOnEligibilities { get; set; }
    public virtual DbSet<OrganizationAddOnSubscription> OrganizationAddOnSubscriptions { get; set; }
    public virtual DbSet<AddOnInvoice> AddOnInvoices { get; set; }
    public virtual DbSet<AddOnPayment> AddOnPayments { get; set; }
    public virtual DbSet<OrganizationFeatureSetting> OrganizationFeatureSettings { get; set; }
    public virtual DbSet<OrganizationAddOnFeatureSetting> OrganizationAddOnFeatureSettings { get; set; }

    public virtual DbSet<Invoice> Invoices { get; set; }

    public virtual DbSet<Organization> Organizations { get; set; }

    public virtual DbSet<OrganizationAdmin> OrganizationAdmins { get; set; }

    public virtual DbSet<OrganizationSubscription> OrganizationSubscriptions { get; set; }
    public virtual DbSet<PendingPlanChange> PendingPlanChanges { get; set; }
    public virtual DbSet<SubscriptionCancellationRequest> SubscriptionCancellationRequests { get; set; }
    public virtual DbSet<SubscriptionCancellationRequestItem> SubscriptionCancellationRequestItems { get; set; }

    public virtual DbSet<Payment> Payments { get; set; }

    public virtual DbSet<Planfeature> Planfeatures { get; set; }

    public virtual DbSet<Promotion> Promotions { get; set; }

    public virtual DbSet<SubscriptionEvent> SubscriptionEvents { get; set; }

    public virtual DbSet<Subscriptionplan> Subscriptionplans { get; set; }

    public virtual DbSet<Tenantregistry> Tenantregistries { get; set; }
    public virtual DbSet<StripeWebhookEvent> StripeWebhookEvents { get; set; }

    //    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    //#warning To protect potentially sensitive information in your connection string, you should move it out of source code. You can avoid scaffolding the connection string by using the Name= syntax to read it from configuration - see https://go.microsoft.com/fwlink/?linkid=2131148. For more guidance on storing connection strings, see https://go.microsoft.com/fwlink/?LinkId=723263.
    //        => optionsBuilder.UseMySql("server=localhost;port=3306;database=classlift_platform;user=root;password=Mlanlan78123!", Microsoft.EntityFrameworkCore.ServerVersion.Parse("8.4.8-mysql"));

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder
            .UseCollation("utf8mb4_0900_ai_ci")
            .HasCharSet("utf8mb4");

        // One row per successfully processed Stripe event. EventId is the
        // primary key so the same webhook cannot be recorded twice.
        modelBuilder.Entity<StripeWebhookEvent>(entity =>
        {
            entity.HasKey(e => e.EventId).HasName("PRIMARY");
            entity.ToTable("stripe_webhook_events");
            entity.Property(e => e.EventId).HasMaxLength(255);
            entity.Property(e => e.EventType).HasMaxLength(100).IsRequired();
            entity.Property(e => e.ReceivedAt).HasColumnType("datetime");
            entity.Property(e => e.ProcessedAt).HasColumnType("datetime");
        });


        modelBuilder.Entity<BillingRun>(entity =>
        {
            entity.HasKey(e => e.BillingRunId)
                .HasName("PRIMARY");

            entity.ToTable("billing_runs");

            entity.Property(e => e.BillingRunId)
                .HasColumnName("BillingRunID");

            entity.Property(e => e.RunType)
                .HasMaxLength(50);

            entity.Property(e => e.StartedAt)
                .HasColumnType("datetime");

            entity.Property(e => e.FinishedAt)
                .HasColumnType("datetime");

            entity.Property(e => e.Status)
                .HasMaxLength(20);

            entity.Property(e => e.DurationMilliseconds);

            entity.Property(e => e.ErrorMessage)
                .HasColumnType("text");

            entity.Property(e => e.TrialActivated)
                .HasDefaultValue(0);

            entity.Property(e => e.InvoicesGenerated)
                .HasDefaultValue(0);

            entity.Property(e => e.InvoicesMarkedOverdue)
                .HasDefaultValue(0);
        });


        modelBuilder.Entity<Feature>(entity =>
        {
            entity.HasKey(e => e.FeatureId).HasName("PRIMARY");

            entity.ToTable("features");

            entity.HasIndex(e => e.FeatureKey, "FeatureKey").IsUnique();

            entity.Property(e => e.FeatureId).HasColumnName("FeatureID");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP")
                .HasColumnType("datetime");
            entity.Property(e => e.Description).HasColumnType("text");
            entity.Property(e => e.FeatureKey).HasMaxLength(100);
            entity.Property(e => e.FeatureName).HasMaxLength(200);
            entity.Property(e => e.IsOrganizationConfigurable).HasDefaultValue(false);
        });

        modelBuilder.Entity<AddOn>(entity =>
        {
            entity.HasKey(e => e.AddOnId).HasName("PRIMARY");
            entity.ToTable("addons");
            entity.HasIndex(e => e.AddOnKey, "UX_AddOns_AddOnKey").IsUnique();
            entity.HasIndex(e => e.FeatureId, "IDX_AddOns_FeatureID");
            entity.Property(e => e.AddOnId).HasColumnName("AddOnID");
            entity.Property(e => e.AddOnKey).HasMaxLength(100).IsRequired();
            entity.Property(e => e.FeatureId).HasColumnName("FeatureID");
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Description).HasColumnType("text");
            entity.Property(e => e.MonthlyPrice).HasPrecision(10, 2);
            entity.Property(e => e.Currency).HasMaxLength(10).HasDefaultValue("CAD");
            entity.Property(e => e.BillingCycle).HasMaxLength(20).HasDefaultValue("Monthly");
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnType("datetime");
            entity.HasOne(e => e.Feature).WithMany()
                .HasForeignKey(e => e.FeatureId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_AddOns_Features");
        });

        modelBuilder.Entity<PlanAddOnEligibility>(entity =>
        {
            entity.HasKey(e => e.PlanAddOnEligibilityId).HasName("PRIMARY");
            entity.ToTable("plan_addon_eligibilities");
            entity.HasIndex(e => new { e.PlanId, e.AddOnId }, "UX_PlanAddOnEligibility").IsUnique();
            entity.HasIndex(e => e.AddOnId, "IDX_PlanAddOnEligibility_AddOnID");
            entity.Property(e => e.PlanAddOnEligibilityId).HasColumnName("PlanAddOnEligibilityID");
            entity.Property(e => e.PlanId).HasColumnName("PlanID");
            entity.Property(e => e.AddOnId).HasColumnName("AddOnID");
            entity.Property(e => e.IsEligible).HasDefaultValue(true);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnType("datetime");
            entity.HasOne(e => e.Plan).WithMany()
                .HasForeignKey(e => e.PlanId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_PlanAddOnEligibility_Plans");
            entity.HasOne(e => e.AddOn).WithMany(e => e.PlanEligibilities)
                .HasForeignKey(e => e.AddOnId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_PlanAddOnEligibility_AddOns");
        });

        modelBuilder.Entity<OrganizationAddOnSubscription>(entity =>
        {
            entity.HasKey(e => e.OrganizationAddOnSubscriptionId).HasName("PRIMARY");
            entity.ToTable("organization_addon_subscriptions");
            entity.HasIndex(e => e.OrganizationId, "IDX_OrgAddOnSub_OrganizationID");
            entity.HasIndex(e => e.AddOnId, "IDX_OrgAddOnSub_AddOnID");
            entity.HasIndex(e => e.Status, "IDX_OrgAddOnSub_Status");
            entity.Property(e => e.OrganizationAddOnSubscriptionId).HasColumnName("OrganizationAddOnSubscriptionID");
            entity.Property(e => e.OrganizationId).HasColumnName("OrganizationID");
            entity.Property(e => e.AddOnId).HasColumnName("AddOnID");
            entity.Property(e => e.Status).HasMaxLength(20).IsRequired();
            entity.Property(e => e.StartDate).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnType("datetime");
            entity.Property(e => e.EndDate).HasColumnType("datetime");
            entity.Property(e => e.CurrentPeriodEnd).HasColumnType("datetime");
            entity.Property(e => e.CancelledAt).HasColumnType("datetime");
            entity.Property(e => e.StripeSubscriptionId).HasMaxLength(255);
            entity.HasIndex(e => e.StripeSubscriptionId, "UX_OrgAddOnSub_StripeSubscriptionId")
                .IsUnique();
            entity.Property(e => e.MonthlyPrice).HasPrecision(10, 2);
            entity.Property(e => e.Currency).HasMaxLength(10).HasDefaultValue("CAD");
            entity.Property(e => e.BillingCycle).HasMaxLength(20).HasDefaultValue("Monthly");
            entity.Property(e => e.AutoRenew).HasDefaultValue(true);
            entity.Property(e => e.CancelAtPeriodEnd).HasDefaultValue(false);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnType("datetime");
            entity.Property(e => e.UpdatedAt).ValueGeneratedOnAddOrUpdate().HasColumnType("datetime");
            entity.HasOne(e => e.Organization).WithMany()
                .HasForeignKey(e => e.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_OrgAddOnSub_Organizations");
            entity.HasOne(e => e.AddOn).WithMany(e => e.OrganizationSubscriptions)
                .HasForeignKey(e => e.AddOnId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("FK_OrgAddOnSub_AddOns");
        });

        modelBuilder.Entity<AddOnInvoice>(entity =>
        {
            entity.HasKey(e => e.AddOnInvoiceId).HasName("PRIMARY");
            entity.ToTable("addon_invoices");
            entity.Property(e => e.AddOnInvoiceId).HasColumnName("AddOnInvoiceID");
            entity.Property(e => e.OrganizationId).HasColumnName("OrganizationID");
            entity.Property(e => e.OrganizationAddOnSubscriptionId).HasColumnName("OrganizationAddOnSubscriptionID");
            entity.Property(e => e.AddOnId).HasColumnName("AddOnID");
            entity.Property(e => e.StripeInvoiceId).HasMaxLength(255).IsRequired();
            entity.Property(e => e.StripeSubscriptionId).HasMaxLength(255);
            entity.Property(e => e.Amount).HasPrecision(10, 2);
            entity.Property(e => e.Currency).HasMaxLength(10).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(30).IsRequired();
            entity.Property(e => e.BillingPeriodStart).HasColumnType("datetime");
            entity.Property(e => e.BillingPeriodEnd).HasColumnType("datetime");
            entity.Property(e => e.PaidAt).HasColumnType("datetime");
            entity.Property(e => e.PaymentFailedAt).HasColumnType("datetime");
            entity.Property(e => e.PastDueSince).HasColumnType("datetime");
            entity.Property(e => e.GracePeriodEndDate).HasColumnType("datetime");
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnType("datetime");
            entity.Property(e => e.UpdatedAt).HasColumnType("datetime");
            entity.HasIndex(e => e.StripeInvoiceId).IsUnique();
            entity.HasIndex(e => e.OrganizationId);
            entity.HasOne(e => e.Organization).WithMany()
                .HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.OrganizationAddOnSubscription).WithMany()
                .HasForeignKey(e => e.OrganizationAddOnSubscriptionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.AddOn).WithMany()
                .HasForeignKey(e => e.AddOnId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AddOnPayment>(entity =>
        {
            entity.HasKey(e => e.AddOnPaymentId).HasName("PRIMARY");
            entity.ToTable("addon_payments");
            entity.Property(e => e.AddOnPaymentId).HasColumnName("AddOnPaymentID");
            entity.Property(e => e.AddOnInvoiceId).HasColumnName("AddOnInvoiceID");
            entity.Property(e => e.PaymentProvider).HasMaxLength(50).IsRequired();
            entity.Property(e => e.ProviderTransactionId).HasMaxLength(255).IsRequired();
            entity.Property(e => e.Amount).HasPrecision(10, 2);
            entity.Property(e => e.Currency).HasMaxLength(10).IsRequired();
            entity.Property(e => e.PaymentStatus).HasMaxLength(30).IsRequired();
            entity.Property(e => e.PaymentDate).HasColumnType("datetime");
            entity.Property(e => e.Notes).HasMaxLength(1000);
            entity.HasIndex(e => e.AddOnInvoiceId);
            entity.HasIndex(e => e.ProviderTransactionId).IsUnique();
            entity.HasOne(e => e.AddOnInvoice).WithMany()
                .HasForeignKey(e => e.AddOnInvoiceId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrganizationFeatureSetting>(entity =>
        {
            entity.HasKey(e => e.OrganizationFeatureSettingId).HasName("PRIMARY");
            entity.ToTable("organization_feature_settings");
            entity.HasIndex(e => new { e.OrganizationId, e.FeatureId }).IsUnique();
            entity.Property(e => e.OrganizationFeatureSettingId).HasColumnName("OrganizationFeatureSettingID");
            entity.Property(e => e.OrganizationId).HasColumnName("OrganizationID");
            entity.Property(e => e.FeatureId).HasColumnName("FeatureID");
            entity.Property(e => e.IsEnabled).HasDefaultValue(false);
            entity.HasOne(e => e.Organization).WithMany(o => o.OrganizationFeatureSettings)
                .HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Feature).WithMany(f => f.OrganizationFeatureSettings)
                .HasForeignKey(e => e.FeatureId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrganizationAddOnFeatureSetting>(entity =>
        {
            entity.HasKey(e => e.OrganizationAddOnFeatureSettingId).HasName("PRIMARY");
            entity.ToTable("organization_addon_feature_settings");
            entity.HasIndex(e => new { e.OrganizationId, e.FeatureId })
                .HasDatabaseName("UX_OrganizationAddOnFeatureSettings_OrganizationID_FeatureID")
                .IsUnique();
            entity.HasIndex(e => e.FeatureId)
                .HasDatabaseName("IX_OrganizationAddOnFeatureSettings_FeatureID");
            entity.Property(e => e.OrganizationAddOnFeatureSettingId)
                .HasColumnName("OrganizationAddOnFeatureSettingID");
            entity.Property(e => e.OrganizationId).HasColumnName("OrganizationID");
            entity.Property(e => e.FeatureId).HasColumnName("FeatureID");
            entity.Property(e => e.IsEnabled).HasDefaultValue(false);
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("datetime")
                .HasDefaultValueSql("CURRENT_TIMESTAMP")
                .ValueGeneratedOnAddOrUpdate();
            entity.HasOne(e => e.Organization).WithMany()
                .HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_OrganizationAddOnFeatureSettings_Organizations_OrganizationID");
            entity.HasOne(e => e.Feature).WithMany()
                .HasForeignKey(e => e.FeatureId).OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK_OrganizationAddOnFeatureSettings_Features_FeatureID");
        });

        modelBuilder.Entity<Invoice>(entity =>
        {
            entity.HasKey(e => e.InvoiceId).HasName("PRIMARY");

            entity.ToTable("invoices");

            entity.HasIndex(e => e.PlanId, "FK_Invoices_Plans");

            entity.HasIndex(e => e.PromotionId, "FK_Invoices_Promotions");

            entity.HasIndex(e => e.OrganizationId, "IDX_Invoices_OrganizationID");

            entity.HasIndex(e => e.OrganizationSubscriptionId, "IDX_Invoices_OrganizationSubscriptionID");

            entity.HasIndex(e => new { e.OrganizationSubscriptionId, e.BillingPeriodStart, e.BillingPeriodEnd }, "IDX_Invoice_Subscription_BillingPeriod");

            entity.Property(e => e.InvoiceId).HasColumnName("InvoiceID");
            entity.Property(e => e.DiscountAmount).HasPrecision(10, 2);
            entity.Property(e => e.GeneratedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP")
                .HasColumnType("datetime");
            entity.Property(e => e.InvoiceStatus)
                .HasDefaultValueSql("'Pending'")
                .HasColumnType("enum('Pending','Paid','Cancelled','Overdue')");
            entity.Property(e => e.OrganizationId).HasColumnName("OrganizationID");
            entity.Property(e => e.OrganizationSubscriptionId).HasColumnName("OrganizationSubscriptionID");
            entity.Property(e => e.PaidAt).HasColumnType("datetime");
            entity.Property(e => e.PaymentFailedAt).HasColumnType("datetime");
            entity.Property(e => e.PlanId).HasColumnName("PlanID");
            entity.Property(e => e.PricePerCoach).HasPrecision(10, 2);
            entity.Property(e => e.PromotionId).HasColumnName("PromotionID");
            entity.Property(e => e.Subtotal).HasPrecision(10, 2);
            entity.Property(e => e.TotalAmount).HasPrecision(10, 2);
            entity.Property(e => e.StripeInvoiceId).HasMaxLength(255);
            entity.Property(e => e.StripeSubscriptionId).HasMaxLength(255);
            entity.HasIndex(e => e.StripeInvoiceId).IsUnique();

            entity.HasOne(d => d.Organization).WithMany(p => p.Invoices)
                .HasForeignKey(d => d.OrganizationId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Invoices_Organizations");

            entity.HasOne(d => d.OrganizationSubscription).WithMany(p => p.Invoices)
                .HasForeignKey(d => d.OrganizationSubscriptionId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Invoices_OrganizationSubscriptions");

            entity.HasOne(d => d.Plan).WithMany(p => p.Invoices)
                .HasForeignKey(d => d.PlanId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Invoices_Plans");

            entity.HasOne(d => d.Promotion).WithMany(p => p.Invoices)
                .HasForeignKey(d => d.PromotionId)
                .HasConstraintName("FK_Invoices_Promotions");
        });

        modelBuilder.Entity<Organization>(entity =>
        {
            entity.HasKey(e => e.OrganizationId).HasName("PRIMARY");

            entity.ToTable("organizations");

            entity.HasIndex(e => e.CurrentPlanId, "FK_Organizations_Plans");

            entity.HasIndex(e => e.IsActive, "IDX_Organizations_IsActive");

            entity.Property(e => e.OrganizationId).HasColumnName("OrganizationID");
            entity.Property(e => e.ContactEmail).HasMaxLength(200);
            entity.Property(e => e.ContactName).HasMaxLength(200);
            entity.Property(e => e.ContactPhone).HasMaxLength(50);
            entity.Property(e => e.CreatedBy).HasMaxLength(50);
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP")
                .HasColumnType("datetime");
            entity.Property(e => e.CurrentPlanId).HasColumnName("CurrentPlanID");
            entity.Property(e => e.IsActive)
                .IsRequired()
                .HasDefaultValueSql("'1'");
            entity.Property(e => e.OrganizationName).HasMaxLength(200);
            entity.Property(e => e.UpdatedAt)
                .ValueGeneratedOnAddOrUpdate()
                .HasColumnType("datetime");
            entity.HasOne(d => d.CurrentPlan).WithMany(p => p.Organizations)
                .HasForeignKey(d => d.CurrentPlanId)
                .HasConstraintName("FK_Organizations_Plans");
        });

        modelBuilder.Entity<OrganizationAdmin>(entity =>
        {
            entity.HasKey(e => e.OrganizationAdminId);
            entity.ToTable("organization_admins");
            entity.HasIndex(e => new { e.UserId, e.OrganizationId }).IsUnique();
            entity.HasIndex(e => e.UserId);
            entity.Property(e => e.UserId).HasMaxLength(255).IsRequired();
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP")
                .HasColumnType("datetime");
            entity.HasOne(e => e.Organization)
                .WithMany(o => o.OrganizationAdmins)
                .HasForeignKey(e => e.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrganizationSubscription>(entity =>
        {
            entity.HasKey(e => e.OrganizationSubscriptionId).HasName("PRIMARY");

            entity.ToTable("organization_subscriptions");

            entity.HasIndex(e => e.OrganizationId, "IDX_OrgSub_OrganizationID");

            entity.HasIndex(e => e.PlanId, "IDX_OrgSub_PlanID");

            entity.HasIndex(e => e.Status, "IDX_OrgSub_Status");


            entity.Property(e => e.OrganizationSubscriptionId).HasColumnName("OrganizationSubscriptionID");
            entity.Property(e => e.StripeSubscriptionId).HasMaxLength(255);
            entity.HasIndex(e => e.StripeSubscriptionId).IsUnique();
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP")
                .HasColumnType("datetime");
            entity.Property(e => e.EndDate).HasColumnType("datetime");
            entity.Property(e => e.CurrentPeriodEnd).HasColumnType("datetime");
            entity.Property(e => e.MonthlyPricePerCoach).HasPrecision(10, 2);
            entity.Property(e => e.OrganizationId).HasColumnName("OrganizationID");
            entity.Property(e => e.OrganizationSubscriptionscol)
                .HasMaxLength(45)
                .HasColumnName("organization_subscriptionscol");
            entity.Property(e => e.PlanId).HasColumnName("PlanID");
            entity.Property(e => e.StartDate)
                .HasDefaultValueSql("CURRENT_TIMESTAMP")
                .HasColumnType("datetime");
            entity.Property(e => e.Status)
                .HasDefaultValueSql("'Active'")
                .HasColumnType("enum('Active','Trial','Cancelled','Expired')");
            entity.Property(e => e.UpdatedAt)
                .ValueGeneratedOnAddOrUpdate()
                .HasColumnType("datetime");

            entity.HasOne(d => d.Organization).WithMany(p => p.OrganizationSubscriptions)
                .HasForeignKey(d => d.OrganizationId)
                .HasConstraintName("FK_OrgSub_Organizations");

            entity.HasOne(d => d.Plan).WithMany(p => p.OrganizationSubscriptions)
                .HasForeignKey(d => d.PlanId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_OrgSub_Plans");
        });

        modelBuilder.Entity<PendingPlanChange>(entity =>
        {
            entity.HasKey(e => e.PendingPlanChangeId).HasName("PRIMARY");
            entity.ToTable("pending_plan_changes");
            entity.Property(e => e.PendingPlanChangeId).HasColumnName("PendingPlanChangeID");
            entity.Property(e => e.OrganizationId).HasColumnName("OrganizationID");
            entity.Property(e => e.CurrentPlanId).HasColumnName("CurrentPlanID");
            entity.Property(e => e.RequestedPlanId).HasColumnName("RequestedPlanID");
            entity.Property(e => e.MonthlyAmount).HasPrecision(10, 2);
            entity.Property(e => e.Status).HasMaxLength(30).IsRequired();
            entity.Property(e => e.StripeCheckoutSessionId).HasMaxLength(255);
            entity.Property(e => e.StripeSubscriptionId).HasMaxLength(255);
            entity.Property(e => e.CreatedByUserId).HasMaxLength(255);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnType("datetime");
            entity.Property(e => e.ExpiresAt).HasColumnType("datetime");
            entity.Property(e => e.CompletedAt).HasColumnType("datetime");
            entity.HasIndex(e => e.OrganizationId);
            entity.HasIndex(e => e.StripeCheckoutSessionId).IsUnique();
            entity.HasIndex(e => e.StripeSubscriptionId).IsUnique();
            entity.HasOne(e => e.Organization).WithMany()
                .HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.RequestedPlan).WithMany()
                .HasForeignKey(e => e.RequestedPlanId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SubscriptionCancellationRequest>(entity =>
        {
            entity.HasKey(e => e.SubscriptionCancellationRequestId);
            entity.ToTable("subscription_cancellation_requests");
            entity.Property(e => e.SubscriptionCancellationRequestId).HasColumnName("SubscriptionCancellationRequestID");
            entity.Property(e => e.OrganizationId).HasColumnName("OrganizationID");
            entity.Property(e => e.CancellationType).HasMaxLength(50).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(50).IsRequired();
            entity.Property(e => e.RequestedByUserId).HasMaxLength(255);
            entity.Property(e => e.Reason).HasMaxLength(1000);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP").HasColumnType("datetime");
            entity.Property(e => e.AddOnsCompletedAt).HasColumnType("datetime");
            entity.Property(e => e.PlanCancellationRequestedAt).HasColumnType("datetime");
            entity.Property(e => e.CompletedAt).HasColumnType("datetime");
            entity.Property(e => e.LastError).HasMaxLength(2000);
            entity.HasIndex(e => new { e.OrganizationId, e.Status });
            entity.HasOne(e => e.Organization).WithMany()
                .HasForeignKey(e => e.OrganizationId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SubscriptionCancellationRequestItem>(entity =>
        {
            entity.HasKey(e => e.SubscriptionCancellationRequestItemId);
            entity.ToTable("subscription_cancellation_request_items");
            entity.Property(e => e.SubscriptionCancellationRequestItemId).HasColumnName("SubscriptionCancellationRequestItemID");
            entity.Property(e => e.SubscriptionCancellationRequestId).HasColumnName("SubscriptionCancellationRequestID");
            entity.Property(e => e.Scope).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Status).HasMaxLength(50).IsRequired();
            entity.Property(e => e.StripeSubscriptionId).HasMaxLength(255);
            entity.Property(e => e.CancellationRequestedAt).HasColumnType("datetime");
            entity.Property(e => e.CancelledAt).HasColumnType("datetime");
            entity.Property(e => e.LastError).HasMaxLength(2000);
            entity.HasIndex(e => e.StripeSubscriptionId);
            entity.HasOne(e => e.Request).WithMany(e => e.Items)
                .HasForeignKey(e => e.SubscriptionCancellationRequestId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.OrganizationSubscription).WithMany()
                .HasForeignKey(e => e.OrganizationSubscriptionId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(e => e.OrganizationAddOnSubscription).WithMany()
                .HasForeignKey(e => e.OrganizationAddOnSubscriptionId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<Payment>(entity =>
        {
            entity.HasKey(e => e.PaymentId).HasName("PRIMARY");

            entity.ToTable("payments");

            entity.HasIndex(e => e.InvoiceId, "IDX_Payments_InvoiceID");

            entity.Property(e => e.PaymentId).HasColumnName("PaymentID");
            entity.Property(e => e.Amount).HasPrecision(10, 2);
            entity.Property(e => e.Currency)
                .HasMaxLength(10)
                .HasDefaultValueSql("'CAD'");
            entity.Property(e => e.InvoiceId).HasColumnName("InvoiceID");
            entity.Property(e => e.Notes).HasColumnType("text");
            entity.Property(e => e.PaymentDate)
                .HasDefaultValueSql("CURRENT_TIMESTAMP")
                .HasColumnType("datetime");
            entity.Property(e => e.PaymentProvider).HasMaxLength(50);
            entity.Property(e => e.PaymentStatus).HasColumnType("enum('Pending','Succeeded','Failed','Refunded')");
            entity.Property(e => e.ProviderTransactionId)
                .HasMaxLength(200)
                .HasColumnName("ProviderTransactionID");

            entity.HasOne(d => d.Invoice).WithMany(p => p.Payments)
                .HasForeignKey(d => d.InvoiceId)
                .HasConstraintName("FK_Payments_Invoices");
        });

        modelBuilder.Entity<Planfeature>(entity =>
        {
            entity.HasKey(e => e.PlanFeatureId).HasName("PRIMARY");

            entity.ToTable("planfeatures");

            entity.HasIndex(e => e.FeatureId, "FK_PlanFeatures_Features");

            entity.HasIndex(e => new { e.PlanId, e.FeatureId }, "UK_Plan_Feature").IsUnique();

            entity.Property(e => e.PlanFeatureId).HasColumnName("PlanFeatureID");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP")
                .HasColumnType("datetime");
            entity.Property(e => e.FeatureId).HasColumnName("FeatureID");
            entity.Property(e => e.PlanId).HasColumnName("PlanID");

            entity.HasOne(d => d.Feature).WithMany(p => p.Planfeatures)
                .HasForeignKey(d => d.FeatureId)
                .HasConstraintName("FK_PlanFeatures_Features");

            entity.HasOne(d => d.Plan).WithMany(p => p.Planfeatures)
                .HasForeignKey(d => d.PlanId)
                .HasConstraintName("FK_PlanFeatures_Plans");
        });

        modelBuilder.Entity<Promotion>(entity =>
        {
            entity.HasKey(e => e.PromotionId).HasName("PRIMARY");

            entity.ToTable("promotions");

            entity.HasIndex(e => e.PlanId, "FK_Promotions_Plans");

            entity.HasIndex(e => e.IsActive, "IDX_Promotions_IsActive");

            entity.Property(e => e.PromotionId).HasColumnName("PromotionID");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP")
                .HasColumnType("datetime");
            entity.Property(e => e.DiscountType).HasColumnType("enum('Percentage','FixedAmount','PriceOverride')");
            entity.Property(e => e.DiscountValue).HasPrecision(10, 2);
            entity.Property(e => e.IsActive)
                .IsRequired()
                .HasDefaultValueSql("'1'");
            entity.Property(e => e.PlanId).HasColumnName("PlanID");
            entity.Property(e => e.PromotionName).HasMaxLength(200);

            entity.HasOne(d => d.Plan).WithMany(p => p.Promotions)
                .HasForeignKey(d => d.PlanId)
                .HasConstraintName("FK_Promotions_Plans");
        });

        modelBuilder.Entity<SubscriptionEvent>(entity =>
        {
            entity.HasKey(e => e.SubscriptionEventId).HasName("PRIMARY");

            entity.ToTable("subscription_events");

            entity.HasIndex(e => e.NewPlanId, "FK_SubEvents_NewPlan");

            entity.HasIndex(e => e.OldPlanId, "FK_SubEvents_OldPlan");

            entity.HasIndex(e => e.EffectiveAt, "IDX_SubEvents_EffectiveAt");

            entity.HasIndex(e => e.EventType, "IDX_SubEvents_EventType");

            entity.HasIndex(e => e.OrganizationId, "IDX_SubEvents_OrganizationID");

            entity.HasIndex(e => e.OrganizationSubscriptionId, "IDX_SubEvents_SubscriptionID");

            entity.HasIndex(e => e.OrganizationAddOnSubscriptionId, "IDX_SubEvents_AddOnSubscriptionID");

            entity.Property(e => e.SubscriptionEventId).HasColumnName("SubscriptionEventID");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP")
                .HasColumnType("datetime");
            entity.Property(e => e.CreatedBy).HasMaxLength(100);
            entity.Property(e => e.EffectiveAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP")
                .HasColumnType("datetime");
            entity.Property(e => e.EventType).HasColumnType("enum('Created','Activated','PlanChanged','Cancelled','Expired','Suspended','Reactivated','TrialStarted','TrialEnded','PaymentReceived','PaymentFailed','CancellationRequested')");
            entity.Property(e => e.NewPlanId).HasColumnName("NewPlanID");
            entity.Property(e => e.NewStatus).HasMaxLength(50);
            entity.Property(e => e.OldPlanId).HasColumnName("OldPlanID");
            entity.Property(e => e.OldStatus).HasMaxLength(50);
            entity.Property(e => e.OrganizationId).HasColumnName("OrganizationID");
            entity.Property(e => e.OrganizationSubscriptionId).HasColumnName("OrganizationSubscriptionID");
            entity.Property(e => e.OrganizationAddOnSubscriptionId).HasColumnName("OrganizationAddOnSubscriptionID");
            entity.Property(e => e.AddOnId).HasColumnName("AddOnID");
            entity.Property(e => e.Scope).HasMaxLength(20).HasDefaultValue("Plan");
            entity.Property(e => e.Reason).HasColumnType("text");

            entity.HasOne(d => d.NewPlan).WithMany(p => p.SubscriptionEventNewPlans)
                .HasForeignKey(d => d.NewPlanId)
                .HasConstraintName("FK_SubEvents_NewPlan");

            entity.HasOne(d => d.OldPlan).WithMany(p => p.SubscriptionEventOldPlans)
                .HasForeignKey(d => d.OldPlanId)
                .HasConstraintName("FK_SubEvents_OldPlan");

            entity.HasOne(d => d.Organization).WithMany(p => p.SubscriptionEvents)
                .HasForeignKey(d => d.OrganizationId)
                .HasConstraintName("FK_SubEvents_Organizations");

            entity.HasOne(d => d.OrganizationSubscription).WithMany(p => p.SubscriptionEvents)
                .HasForeignKey(d => d.OrganizationSubscriptionId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_SubEvents_Subscriptions");

            entity.HasOne(d => d.OrganizationAddOnSubscription).WithMany()
                .HasForeignKey(d => d.OrganizationAddOnSubscriptionId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_SubEvents_AddOnSubscriptions");

            entity.HasOne(d => d.AddOn).WithMany()
                .HasForeignKey(d => d.AddOnId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("FK_SubEvents_AddOns");
        });

        modelBuilder.Entity<Subscriptionplan>(entity =>
        {
            entity.HasKey(e => e.PlanId).HasName("PRIMARY");

            entity.ToTable("subscriptionplans");

            entity.HasIndex(e => e.IsActive, "IDX_SubscriptionPlans_IsActive");

            entity.HasIndex(e => e.PlanName, "PlanName").IsUnique();

            entity.Property(e => e.PlanId).HasColumnName("PlanID");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP")
                .HasColumnType("datetime");
            entity.Property(e => e.Description).HasColumnType("text");
            entity.Property(e => e.IsActive)
                .IsRequired()
                .HasDefaultValueSql("'1'");
            entity.Property(e => e.PlanName).HasMaxLength(100);
            entity.Property(e => e.PricePerCoach).HasPrecision(10, 2);
        });

        modelBuilder.Entity<Tenantregistry>(entity =>
        {
            entity.HasKey(e => e.TenantRegistryId).HasName("PRIMARY");

            entity.ToTable("tenantregistry");

            entity.HasIndex(e => e.OrganizationId, "IDX_TenantRegistry_OrganizationID");

            entity.Property(e => e.TenantRegistryId).HasColumnName("TenantRegistryID");
            //entity.Property(e => e.ConnectionString).HasColumnType("text");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP")
                .HasColumnType("datetime");
            entity.Property(e => e.DatabaseName).HasMaxLength(200);
            entity.Property(e => e.IsActive)
                .IsRequired()
                .HasDefaultValueSql("'1'")
                // true 是数据库默认值；false 必须显式写入，供 PublicSignup 创建未激活租户。
                .HasSentinel(true);
            entity.Property(e => e.OrganizationId).HasColumnName("OrganizationID");
            entity.Property(e => e.Subdomain).HasMaxLength(100);
            entity.Property(e => e.UpdatedAt)
                .ValueGeneratedOnAddOrUpdate()
                .HasColumnType("datetime");
            entity.Property(e => e.EmailVerificationTokenHash)
                .HasMaxLength(64)
                .IsFixedLength();
            entity.Property(e => e.EmailVerificationExpiresAt).HasColumnType("datetime");
            entity.Property(e => e.ActivatedAt).HasColumnType("datetime");
            entity.HasIndex(e => e.EmailVerificationTokenHash).IsUnique();

            entity.HasOne(d => d.Organization).WithMany(p => p.Tenantregistries)
                .HasForeignKey(d => d.OrganizationId)
                .HasConstraintName("FK_TenantRegistry_Organizations");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
