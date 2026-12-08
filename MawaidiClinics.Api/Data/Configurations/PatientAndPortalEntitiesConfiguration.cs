using MawaidiClinics.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MawaidiClinics.Api.Data.Configurations;

public class BlockedPatientConfiguration : IEntityTypeConfiguration<BlockedPatient>
{
    public void Configure(EntityTypeBuilder<BlockedPatient> builder)
    {
        builder.ToTable("BlockedPatients");
        builder.HasKey(b => b.Id);

        builder.Property(b => b.PatientPhone).IsRequired().HasMaxLength(20);
        builder.Property(b => b.ReasonAr).HasMaxLength(300);
        builder.Property(b => b.BlockedAtUtc).HasColumnType("datetime2");

        builder.HasOne(b => b.Clinic)
            .WithMany()
            .HasForeignKey(b => b.ClinicId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(b => new { b.ClinicId, b.PatientPhone })
            .IsUnique()
            .HasFilter("[ClinicId] IS NOT NULL")
            .HasDatabaseName("UX_BlockedPatients_ClinicId_PatientPhone");

        builder.HasIndex(b => b.PatientPhone)
            .HasDatabaseName("IX_BlockedPatients_PatientPhone");
    }
}

public class WebhookDeliveryLogConfiguration : IEntityTypeConfiguration<WebhookDeliveryLog>
{
    public void Configure(EntityTypeBuilder<WebhookDeliveryLog> builder)
    {
        builder.ToTable("WebhookDeliveryLogs");
        builder.HasKey(l => l.Id);

        builder.Property(l => l.EventType).IsRequired().HasMaxLength(80);
        builder.Property(l => l.PayloadJson).IsRequired();
        builder.Property(l => l.ResponseBody).HasMaxLength(1000);
        builder.Property(l => l.SentAt).HasColumnType("datetime2");

        // Break diamond cascade path (Clinics -> Appointments -> WebhookDeliveryLogs)
        builder.HasOne(l => l.Clinic)
            .WithMany(c => c.WebhookLogs)
            .HasForeignKey(l => l.ClinicId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(l => l.Appointment)
            .WithMany()
            .HasForeignKey(l => l.AppointmentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(l => new { l.ClinicId, l.SentAt })
            .HasDatabaseName("IX_WebhookDeliveryLogs_ClinicId_SentAt");
        builder.HasIndex(l => new { l.IsSuccess, l.SentAt })
            .HasDatabaseName("IX_WebhookDeliveryLogs_IsSuccess_SentAt");
        builder.HasIndex(l => l.AppointmentId)
            .HasDatabaseName("IX_WebhookDeliveryLogs_AppointmentId");
    }
}

public class PatientAccountConfiguration : IEntityTypeConfiguration<PatientAccount>
{
    public void Configure(EntityTypeBuilder<PatientAccount> builder)
    {
        builder.ToTable("PatientAccounts");
        builder.HasKey(p => p.Id);

        builder.Property(p => p.FullName).IsRequired().HasMaxLength(150);
        builder.Property(p => p.Phone).IsRequired().HasMaxLength(20);
        builder.Property(p => p.Email).HasMaxLength(180);
        builder.Property(p => p.PasswordHash).IsRequired().HasMaxLength(200);
        builder.Property(p => p.PreferredLanguage).IsRequired().HasMaxLength(10).HasDefaultValue("ar");
        builder.Property(p => p.NotificationsEnabled).HasDefaultValue(true);
        builder.Property(p => p.FcmDeviceToken).HasMaxLength(300);
        builder.Property(p => p.IsActive).HasDefaultValue(true);
        builder.Property(p => p.FailedLoginCount).HasDefaultValue(0);
        builder.Property(p => p.LockoutEndUtc).HasColumnType("datetime2");
        builder.Property(p => p.PasswordChangedAtUtc).HasColumnType("datetime2");
        builder.Property(p => p.LastLoginAtUtc).HasColumnType("datetime2");
        builder.Property(p => p.CreatedAt).HasColumnType("datetime2");
        builder.Property(p => p.UpdatedAt).HasColumnType("datetime2");

        builder.HasIndex(p => p.Phone)
            .IsUnique()
            .HasDatabaseName("UX_PatientAccounts_Phone");
    }
}

public class PatientFavoriteConfiguration : IEntityTypeConfiguration<PatientFavorite>
{
    public void Configure(EntityTypeBuilder<PatientFavorite> builder)
    {
        builder.ToTable("PatientFavorites");
        builder.HasKey(f => f.Id);

        builder.Property(f => f.PatientPhone).IsRequired().HasMaxLength(20);
        builder.Property(f => f.CreatedAt).HasColumnType("datetime2");

        builder.HasOne(f => f.Clinic)
            .WithMany()
            .HasForeignKey(f => f.ClinicId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(f => new { f.PatientPhone, f.ClinicId })
            .IsUnique()
            .HasDatabaseName("UX_PatientFavorites_PatientPhone_ClinicId");
    }
}

public class PatientNotificationConfiguration : IEntityTypeConfiguration<PatientNotification>
{
    public void Configure(EntityTypeBuilder<PatientNotification> builder)
    {
        builder.ToTable("PatientNotifications");
        builder.HasKey(n => n.Id);

        builder.Property(n => n.PatientPhone).IsRequired().HasMaxLength(20);
        builder.Property(n => n.Type).IsRequired().HasMaxLength(60);
        builder.Property(n => n.TitleAr).IsRequired().HasMaxLength(200);
        builder.Property(n => n.TitleEn).IsRequired().HasMaxLength(200);
        builder.Property(n => n.BodyAr).IsRequired().HasMaxLength(600);
        builder.Property(n => n.BodyEn).IsRequired().HasMaxLength(600);
        builder.Property(n => n.BookingReference).HasMaxLength(40);
        builder.Property(n => n.CreatedAt).HasColumnType("datetime2");

        builder.HasIndex(n => new { n.PatientPhone, n.IsRead, n.CreatedAt })
            .HasDatabaseName("IX_PatientNotifications_Phone_IsRead_CreatedAt");
        builder.HasIndex(n => n.AppointmentId)
            .HasDatabaseName("IX_PatientNotifications_AppointmentId");
    }
}

public class ClinicUserConfiguration : IEntityTypeConfiguration<ClinicUser>
{
    public void Configure(EntityTypeBuilder<ClinicUser> builder)
    {
        builder.ToTable("ClinicUsers");
        builder.HasKey(u => u.Id);

        builder.Property(u => u.FullName).IsRequired().HasMaxLength(150);
        builder.Property(u => u.UsernameOrEmail).IsRequired().HasMaxLength(150);
        builder.Property(u => u.PasswordHash).IsRequired().HasMaxLength(200);
        builder.Property(u => u.Role).IsRequired().HasMaxLength(30).HasDefaultValue("Receptionist");
        builder.Property(u => u.IsActive).HasDefaultValue(true);
        builder.Property(u => u.FailedLoginCount).HasDefaultValue(0);
        builder.Property(u => u.LockoutEndUtc).HasColumnType("datetime2");
        builder.Property(u => u.PasswordChangedAtUtc).HasColumnType("datetime2");
        builder.Property(u => u.LastLoginAtUtc).HasColumnType("datetime2");
        builder.Property(u => u.CreatedAt).HasColumnType("datetime2");

        builder.HasOne(u => u.Clinic)
            .WithMany()
            .HasForeignKey(u => u.ClinicId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(u => u.UsernameOrEmail)
            .IsUnique()
            .HasDatabaseName("UX_ClinicUsers_UsernameOrEmail");
        builder.HasIndex(u => new { u.ClinicId, u.IsActive })
            .HasDatabaseName("IX_ClinicUsers_ClinicId_IsActive");
    }
}

public class ClinicReviewConfiguration : IEntityTypeConfiguration<ClinicReview>
{
    public void Configure(EntityTypeBuilder<ClinicReview> builder)
    {
        builder.ToTable("ClinicReviews");
        builder.HasKey(r => r.Id);

        builder.Property(r => r.ReviewerName).IsRequired().HasMaxLength(150);
        builder.Property(r => r.PatientPhone).IsRequired().HasMaxLength(20);
        builder.Property(r => r.Comment).HasMaxLength(1000);
        builder.Property(r => r.CreatedAt).HasColumnType("datetime2");
        builder.Property(r => r.UpdatedAt).HasColumnType("datetime2");

        builder.HasOne(r => r.Clinic)
            .WithMany()
            .HasForeignKey(r => r.ClinicId)
            .OnDelete(DeleteBehavior.Cascade);

        // NoAction breaks SQL Server multiple cascade paths via Clinics -> Doctors -> ClinicReviews
        builder.HasOne(r => r.Doctor)
            .WithMany()
            .HasForeignKey(r => r.DoctorId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(r => new { r.ClinicId, r.CreatedAt })
            .HasDatabaseName("IX_ClinicReviews_ClinicId_CreatedAt");
        builder.HasIndex(r => new { r.DoctorId, r.CreatedAt })
            .HasDatabaseName("IX_ClinicReviews_DoctorId_CreatedAt");
        builder.HasIndex(r => new { r.ClinicId, r.DoctorId, r.PatientPhone })
            .HasDatabaseName("IX_ClinicReviews_Clinic_Doctor_Phone");
    }
}

public class ClinicTreatmentConfiguration : IEntityTypeConfiguration<ClinicTreatment>
{
    public void Configure(EntityTypeBuilder<ClinicTreatment> builder)
    {
        builder.ToTable("ClinicTreatments");
        builder.HasKey(t => t.Id);

        builder.Property(t => t.NameAr).IsRequired().HasMaxLength(150);
        builder.Property(t => t.NameEn).HasMaxLength(150);
        builder.Property(t => t.CategoryAr).HasMaxLength(120);
        builder.Property(t => t.CategoryEn).HasMaxLength(120);
        builder.Property(t => t.DescriptionAr).HasMaxLength(600);
        builder.Property(t => t.DescriptionEn).HasMaxLength(600);
        builder.Property(t => t.PriceJod).HasColumnType("decimal(10,2)").HasPrecision(10, 2);
        builder.Property(t => t.IsAvailable).HasDefaultValue(true);
        builder.Property(t => t.CreatedAt).HasColumnType("datetime2");

        builder.HasOne(t => t.Clinic)
            .WithMany()
            .HasForeignKey(t => t.ClinicId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(t => new { t.ClinicId, t.IsAvailable })
            .HasDatabaseName("IX_ClinicTreatments_ClinicId_IsAvailable");
    }
}
