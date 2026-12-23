
using Microsoft.AspNetCore.Mvc.ViewEngines;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using System.Xml.Serialization;
using Core.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;





namespace Core.Contexts
{


    //public class AppDbContext : IdentityDbContext<User, IdentityRole<int>, int> //DbContext
    public class AppDbContext : IdentityDbContext<User, IdentityRole<int>, int,
        IdentityUserClaim<int>, IdentityUserRole<int>, IdentityUserLogin<int>,
        IdentityRoleClaim<int>, IdentityUserToken<int>>
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        //protected override void OnModelCreating(ModelBuilder builder)
        //{
        //    base.OnModelCreating(builder);

        //    // Explicitly define the primary key for Identity tables
        //    builder.Entity<IdentityUserLogin<int>>().HasKey(x => new { x.LoginProvider, x.ProviderKey });
        //    builder.Entity<IdentityUserRole<int>>().HasKey(x => new { x.UserId, x.RoleId });
        //    builder.Entity<IdentityUserToken<int>>().HasKey(x => new { x.UserId, x.LoginProvider, x.Name });
        //}


        public DbSet<User> Users { get; set; }
        public DbSet<Admin> Admins { get; set; }
        public DbSet<Staff> Staff { get; set; }
        public DbSet<Coach> Coaches { get; set; }

        
        public DbSet<Child> Children { get; set; }

       

        public DbSet<EmergencyContact> EmergencyContacts { get; set; }

        //protected override void OnModelCreating(ModelBuilder modelBuilder)
        //{
        //    modelBuilder.Entity<User>()
        //        .HasOne(a => a.Admin)
        //        .WithOne(a => a.User)
        //        .HasForeignKey<Admin>(a => a.UserId);

        //    modelBuilder.Entity<User>()
        //        .HasOne(s => s.Staff)
        //        .WithOne(s => s.User)
        //        .HasForeignKey<Staff>(s => s.UserId);

        //    modelBuilder.Entity<User>()
        //        .HasOne(c => c.Coach)
        //        .WithOne(c => c.User)
        //        .HasForeignKey<Coach>(c => c.UserId);

        //    modelBuilder.Entity<User>()
        //        .HasOne(ch => ch.Child)
        //        .WithOne(ch => ch.User)
        //        .HasForeignKey<Child>(ch => ch.UserId);
        //}
        //}





        public DbSet<Course> Courses { get; set; }
        public DbSet<Core.Models.Activity> Activities { get; set; }
        public DbSet<Core.Models.ActivitySession> ActivitySessions { get; set; }
        public DbSet<Parent> Parents { get; set; }
        public DbSet<ParentChild> ParentChild { get; set; }
        public DbSet<Payment> Payments { get; set; }
        public DbSet<ActivityNotification> ActivityNotifications { get; set; }
        public DbSet<CourseNotification> CourseNotifications { get; set; }
        public DbSet<Coach> CoacheIncomes { get; set; }
        public DbSet<CourseEnrollment> CourseEnrollments { get; set; }
        public DbSet<ProgressReportDraft> ProgressReportDrafts { get; set; }
        public DbSet<ActivityEnrollment> ActivityEnrollments { get; set; }
        public DbSet<PaymentPackage> PaymentPackages { get; set; }

        public DbSet<Specialty> Specialties { get; set; }

        public DbSet<City> Cities { get; set; }
        public DbSet<Province> Provinces { get; set; }

        public DbSet<CoachSpecialty> CoachSpecialties { get; set; }

        public DbSet<CoachIncome> CoachIncomes { get; set; }

        public DbSet<ChildBalance> ChildBalances { get; set; }

        public DbSet<Fee> Fees { get; set; }

        public DbSet<OrganizationEmailSettings> OrganizationEmailSettings { get; set; }
        public DbSet<OrganizationPaymentSettings> OrganizationPaymentSettings { get; set; }
        public DbSet<OrganizationSettings> OrganizationSettings { get; set; }



        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<OrganizationEmailSettings>(entity =>
            {
                entity.ToTable("organization_email_settings");
                entity.HasKey(settings => settings.OrganizationEmailSettingsId);
                entity.Property(settings => settings.OrganizationEmailSettingsId)
                    .HasColumnName("OrganizationEmailSettingsID")
                    .ValueGeneratedNever();
                entity.Property(settings => settings.ReplyToEmail)
                    .HasColumnName("ReplyToEmail")
                    .HasMaxLength(254)
                    .IsRequired();
                entity.Property(settings => settings.ReceiverEmail)
                    .HasColumnName("ReceiverEmail")
                    .HasMaxLength(254)
                    .IsRequired();
                entity.Property(settings => settings.CreatedAtUtc)
                    .HasColumnName("CreatedAtUtc");
                entity.Property(settings => settings.UpdatedAtUtc)
                    .HasColumnName("UpdatedAtUtc");
            });

            modelBuilder.Entity<OrganizationPaymentSettings>(entity =>
            {
                entity.ToTable("organization_payment_settings");
                entity.HasKey(settings => settings.OrganizationPaymentSettingsId);
                entity.Property(settings => settings.OrganizationPaymentSettingsId).HasColumnName("OrganizationPaymentSettingsID").ValueGeneratedNever();
                entity.Property(settings => settings.DirectPaymentInstructionTemplate).HasMaxLength(2000).IsRequired();
                entity.Property(settings => settings.CreatedAtUtc).HasColumnName("CreatedAtUtc");
                entity.Property(settings => settings.UpdatedAtUtc).HasColumnName("UpdatedAtUtc");
            });

            modelBuilder.Entity<OrganizationSettings>(entity =>
            {
                entity.ToTable("organization_settings");
                entity.HasKey(settings => settings.OrganizationSettingsId);
                entity.Property(settings => settings.OrganizationSettingsId)
                    .HasColumnName("OrganizationSettingsID")
                    .ValueGeneratedNever();
                entity.Property(settings => settings.OrganizationType).HasMaxLength(40).IsRequired();
                entity.Property(settings => settings.ProviderSingular).HasMaxLength(40).IsRequired();
                entity.Property(settings => settings.ProviderPlural).HasMaxLength(40).IsRequired();
                entity.Property(settings => settings.ParticipantSingular).HasMaxLength(40).IsRequired();
                entity.Property(settings => settings.ParticipantPlural).HasMaxLength(40).IsRequired();
                entity.Property(settings => settings.CreatedAtUtc).HasColumnName("CreatedAtUtc");
                entity.Property(settings => settings.UpdatedAtUtc).HasColumnName("UpdatedAtUtc");
            });

            modelBuilder.Entity<User>()
        .ToTable("users"); // Explicitly map to the table name


            modelBuilder.Entity<IdentityRole<int>>().ToTable("roles");
            modelBuilder.Entity<IdentityUserRole<int>>().ToTable("userroles");
            modelBuilder.Entity<IdentityUserClaim<int>>().ToTable("userclaims");
            modelBuilder.Entity<IdentityUserLogin<int>>().ToTable("userlogins");
            modelBuilder.Entity<IdentityRoleClaim<int>>().ToTable("roleclaims");
            modelBuilder.Entity<IdentityUserToken<int>>().ToTable("usertokens");
            // Explicitly define the primary key for Identity tables
            modelBuilder.Entity<IdentityUserLogin<int>>().HasKey(x => new { x.LoginProvider, x.ProviderKey });
            modelBuilder.Entity<IdentityUserRole<int>>().HasKey(x => new { x.UserId, x.RoleId });
            modelBuilder.Entity<IdentityUserToken<int>>().HasKey(x => new { x.UserId, x.LoginProvider, x.Name });

            //modelBuilder.Entity<ApplicationUser>()
            //    .ToTable("users"); // Explicitly map to "users" table

            //modelBuilder.Entity<ApplicationUser>()
            //    .HasKey(u => u.Id); // Set primary key

            // Ensure relationships between User and your custom tables
            modelBuilder.Entity<Admin>().HasOne(a => a.User).WithOne().HasForeignKey<Admin>(a => a.UserID);
            modelBuilder.Entity<Staff>().HasOne(s => s.User).WithOne().HasForeignKey<Staff>(s => s.UserID);
            modelBuilder.Entity<Coach>().HasOne(c => c.User).WithOne().HasForeignKey<Coach>(c => c.UserID);
            modelBuilder.Entity<Child>().HasOne(c => c.User).WithOne().HasForeignKey<Child>(c => c.UserID);

            modelBuilder.Entity<Core.Models.Activity>()
            .ToTable("activities"); // Explicitly map to the table name
            modelBuilder.Entity<Core.Models.Activity>()
                .Property(a => a.ScheduleType).HasDefaultValue(ActivityScheduleTypes.OneTime);

            modelBuilder.Entity<Core.Models.ActivitySession>().ToTable("activity_sessions");
            modelBuilder.Entity<Core.Models.ActivitySession>()
                .HasOne(s => s.Activity).WithMany(a => a.Sessions)
                .HasForeignKey(s => s.ActivityID).OnDelete(DeleteBehavior.Cascade);
            modelBuilder.Entity<Core.Models.ActivitySession>()
                .HasOne(s => s.Contact).WithMany()
                .HasForeignKey(s => s.ContactID).OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<ActivityEnrollment>()
                .ToTable("activity_enrollments"); // Explicitly map to the table name


            modelBuilder.Entity<ActivityFeedback>()
           .ToTable("activity_feedback"); // Explicitly map to the table name

            modelBuilder.Entity<Admin>()
          .ToTable("admins"); // Explicitly map to the table name

            modelBuilder.Entity<Child>()
          .ToTable("children"); // Explicitly map to the table name

            modelBuilder.Entity<EmergencyContact>()
         .ToTable("emergency_contacts"); // Explicitly map to the table name

            modelBuilder.Entity<ChildBalance>()
          .ToTable("child_balance"); // Explicitly map to the table name

            modelBuilder.Entity<Fee>()
         .ToTable("fees"); // Explicitly map to the table name

            modelBuilder.Entity<Coach>()
          .ToTable("coaches"); // Explicitly map to the table name

            modelBuilder.Entity<CoachIncome>()
          .ToTable("coach_income"); // Explicitly map to the table name

            modelBuilder.Entity<Course>()
                .Property(c => c.CourseStatus)
                .HasMaxLength(20)
                .HasDefaultValue("Active");

            modelBuilder.Entity<Course>()
          .ToTable("courses"); // Explicitly map to the table name


            modelBuilder.Entity<CourseEnrollment>()
          .ToTable("course_enrollments"); // Explicitly map to the table name

            modelBuilder.Entity<CourseEnrollment>()
                .Property(e => e.SchedulePreference)
                .HasMaxLength(2000);

            modelBuilder.Entity<CourseEnrollment>()
                .Property(e => e.ScheduledAt)
                .HasConversion(
                    value => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : value,
                    value => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : value);

            // High-frequency participant schedule and registration queries.
            modelBuilder.Entity<CourseEnrollment>()
                .HasIndex(e => new { e.ChildID, e.Status, e.EnrollmentID_Ref, e.ScheduledAt })
                .HasDatabaseName("IX_course_enrollments_Child_Status_Ref_ScheduledAt");

            // Private-course session queries that start from a root registration.
            modelBuilder.Entity<CourseEnrollment>()
                .HasIndex(e => new { e.EnrollmentID_Ref, e.Status, e.ScheduledAt })
                .HasDatabaseName("IX_course_enrollments_Ref_Status_ScheduledAt");

            // Staff and Provider management queries scoped to one course and participant.
            modelBuilder.Entity<CourseEnrollment>()
                .HasIndex(e => new { e.CourseID, e.ChildID, e.Status, e.EnrollmentID_Ref, e.ScheduledAt })
                .HasDatabaseName("IX_course_enrollments_Course_Child_Status_Ref_ScheduledAt");

            modelBuilder.Entity<CourseNotification>()
          .ToTable("course_notifications"); // Explicitly map to the table name

            modelBuilder.Entity<Parent>()
          .ToTable("parents"); // Explicitly map to the table name

            modelBuilder.Entity<ParentChild>()
         .ToTable("parent_child"); // Explicitly map to the table name

            modelBuilder.Entity<Fee>()
         .ToTable("fees"); // Explicitly map to the table name

            modelBuilder.Entity<Payment>()
         .ToTable("payments"); // Explicitly map to the table name

            modelBuilder.Entity<PaymentPackage>()
         .ToTable("payment_package"); // Explicitly map to the table name

            
            modelBuilder.Entity<Staff>()
         .ToTable("staff"); // Explicitly map to the table name

           

            modelBuilder.Entity<Specialty>()
        .ToTable("specialties"); // Explicitly map to the table name

            modelBuilder.Entity<City>()
        .ToTable("cities"); // Explicitly map to the table name

            modelBuilder.Entity<Province>()
        .ToTable("provinces");

            modelBuilder.Entity<City>()
                .HasOne(city => city.Province)
                .WithMany(province => province.Cities)
                .HasForeignKey(city => city.ProvinceID)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<CoachSpecialty>()
        .ToTable("coach_specialty"); // Explicitly map to the table name

            modelBuilder.Entity<CoachSpecialty>()
        .HasKey(cs => new { cs.CoachID, cs.SpecialtyID }); // Composite Primary Key

            modelBuilder.Entity<CoachSpecialty>()
                .HasOne(cs => cs.Coach)
                .WithMany(c => c.CoachSpecialties)
                .HasForeignKey(cs => cs.CoachID);

           


            //modelBuilder.Entity<CoachSpecialty>()
            //.HasKey(cs => new { cs.CoachId, cs.SpecialtyId });

            //modelBuilder.Entity<CoachSpecialty>()
            //    .HasOne(cs => cs.Coach)
            //    .WithMany(c => c.CoachSpecialties)
            //    .HasForeignKey(cs => cs.CoachId);

            //modelBuilder.Entity<CoachSpecialty>()
            //    .HasOne(cs => cs.Specialty)
            //    .WithMany(s => s.CoachSpecialties)
            //    .HasForeignKey(cs => cs.SpecialtyId);
        }
    }

}
