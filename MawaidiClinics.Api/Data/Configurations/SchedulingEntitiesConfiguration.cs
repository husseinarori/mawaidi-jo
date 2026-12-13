using MawaidiClinics.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MawaidiClinics.Api.Data.Configurations;

public class DoctorScheduleConfiguration : IEntityTypeConfiguration<DoctorSchedule>
{
    public void Configure(EntityTypeBuilder<DoctorSchedule> builder)
    {
        builder.ToTable("DoctorSchedules");
        builder.HasKey(s => s.Id);

        builder.Property(s => s.StartTime).HasColumnType("time");
        builder.Property(s => s.EndTime).HasColumnType("time");
        builder.Property(s => s.BreakStart).HasColumnType("time");
        builder.Property(s => s.BreakEnd).HasColumnType("time");
        builder.Property(s => s.IsWorkingDay).HasDefaultValue(true);

        builder.HasOne(s => s.Doctor)
            .WithMany(d => d.Schedules)
            .HasForeignKey(s => s.DoctorId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(s => new { s.DoctorId, s.DayOfWeek })
            .IsUnique()
            .HasDatabaseName("UX_DoctorSchedules_DoctorId_DayOfWeek");
    }
}

public class DoctorTimeOffConfiguration : IEntityTypeConfiguration<DoctorTimeOff>
{
    public void Configure(EntityTypeBuilder<DoctorTimeOff> builder)
    {
        builder.ToTable("DoctorTimeOffs");
        builder.HasKey(t => t.Id);

        builder.Property(t => t.Date).HasColumnType("date");
        builder.Property(t => t.StartTime).HasColumnType("time");
        builder.Property(t => t.EndTime).HasColumnType("time");
        builder.Property(t => t.ReasonAr).HasMaxLength(250);

        builder.HasOne(t => t.Doctor)
            .WithMany(d => d.TimeOffs)
            .HasForeignKey(t => t.DoctorId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(t => new { t.DoctorId, t.Date })
            .HasDatabaseName("IX_DoctorTimeOffs_DoctorId_Date");
    }
}

public class AppointmentConfiguration : IEntityTypeConfiguration<Appointment>
{
    public void Configure(EntityTypeBuilder<Appointment> builder)
    {
        builder.ToTable("Appointments");
        builder.HasKey(a => a.Id);

        builder.Property(a => a.BookingReference).IsRequired().HasMaxLength(40);
        builder.Property(a => a.PatientName).IsRequired().HasMaxLength(150);
        builder.Property(a => a.PatientPhone).IsRequired().HasMaxLength(20);
        builder.Property(a => a.PatientNotes).HasMaxLength(500);
        builder.Property(a => a.ClinicDecisionNote).HasMaxLength(400);
        builder.Property(a => a.ProposedDate).HasColumnType("date");
        builder.Property(a => a.ProposedStartTime).HasColumnType("time");
        builder.Property(a => a.AppointmentDate).HasColumnType("date");
        builder.Property(a => a.StartTime).HasColumnType("time");
        builder.Property(a => a.EndTime).HasColumnType("time");
        builder.Property(a => a.ExternalClinicAppointmentId).HasMaxLength(100);
        builder.Property(a => a.IdempotencyKey).HasMaxLength(100);
        builder.Property(a => a.CreatedAt).HasColumnType("datetime2");
        builder.Property(a => a.UpdatedAt).HasColumnType("datetime2");
        builder.Property(a => a.RowVersion).IsRowVersion();

        // Use Restrict to avoid SQL Server multiple cascade paths (Clinics -> Doctors -> Appointments)
        builder.HasOne(a => a.Clinic)
            .WithMany(c => c.Appointments)
            .HasForeignKey(a => a.ClinicId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(a => a.Doctor)
            .WithMany(d => d.Appointments)
            .HasForeignKey(a => a.DoctorId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(a => a.PatientAccount)
            .WithMany()
            .HasForeignKey(a => a.PatientAccountId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(a => a.PatientAccountId)
            .HasDatabaseName("IX_Appointments_PatientAccountId");

        builder.HasIndex(a => a.BookingReference)
            .IsUnique()
            .HasDatabaseName("UX_Appointments_BookingReference");

        builder.HasIndex(a => new { a.DoctorId, a.AppointmentDate, a.StartTime })
            .HasDatabaseName("IX_Appointments_DoctorId_Date_StartTime");

        builder.HasIndex(a => new { a.ClinicId, a.AppointmentDate, a.StartTime })
            .HasDatabaseName("IX_Appointments_ClinicId_Date_StartTime");

        builder.HasIndex(a => new { a.ClinicId, a.Status, a.AppointmentDate })
            .HasDatabaseName("IX_Appointments_ClinicId_Status_Date");

        builder.HasIndex(a => new { a.PatientPhone, a.AppointmentDate })
            .HasDatabaseName("IX_Appointments_PatientPhone_Date");

        builder.HasIndex(a => a.CreatedAt)
            .HasDatabaseName("IX_Appointments_CreatedAt");

        builder.HasIndex(a => new { a.ClinicId, a.PatientPhone, a.IdempotencyKey })
            .IsUnique()
            .HasFilter("[IdempotencyKey] IS NOT NULL")
            .HasDatabaseName("UX_Appointments_Clinic_Phone_IdempotencyKey");
    }
}

public class AppointmentStatusHistoryConfiguration : IEntityTypeConfiguration<AppointmentStatusHistory>
{
    public void Configure(EntityTypeBuilder<AppointmentStatusHistory> builder)
    {
        builder.ToTable("AppointmentStatusHistories");
        builder.HasKey(h => h.Id);

        builder.Property(h => h.ChangedBy).IsRequired().HasMaxLength(120);
        builder.Property(h => h.ChangedAt).HasColumnType("datetime2");
        builder.Property(h => h.Reason).HasMaxLength(300);
        builder.Property(h => h.Notes).HasMaxLength(600);
        builder.Property(h => h.Source).IsRequired().HasMaxLength(60).HasDefaultValue("System");

        builder.HasOne(h => h.Appointment)
            .WithMany()
            .HasForeignKey(h => h.AppointmentId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(h => new { h.AppointmentId, h.ChangedAt })
            .HasDatabaseName("IX_AppointmentStatusHistories_AppointmentId_ChangedAt");
    }
}
