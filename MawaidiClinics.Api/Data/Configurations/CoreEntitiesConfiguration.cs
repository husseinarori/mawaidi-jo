using MawaidiClinics.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MawaidiClinics.Api.Data.Configurations;

public class CityAreaConfiguration : IEntityTypeConfiguration<CityArea>
{
    public void Configure(EntityTypeBuilder<CityArea> builder)
    {
        builder.ToTable("CityAreas");
        builder.HasKey(a => a.Id);

        builder.Property(a => a.GovernorateAr).IsRequired().HasMaxLength(100);
        builder.Property(a => a.AreaAr).IsRequired().HasMaxLength(100);

        builder.HasIndex(a => new { a.GovernorateAr, a.AreaAr })
            .IsUnique()
            .HasDatabaseName("UX_CityAreas_GovernorateAr_AreaAr");
    }
}

public class SpecialtyConfiguration : IEntityTypeConfiguration<Specialty>
{
    public void Configure(EntityTypeBuilder<Specialty> builder)
    {
        builder.ToTable("Specialties");
        builder.HasKey(s => s.Id);

        builder.Property(s => s.NameAr).IsRequired().HasMaxLength(120);
        builder.Property(s => s.NameEn).IsRequired().HasMaxLength(120);
        builder.Property(s => s.IconName).IsRequired().HasMaxLength(60).HasDefaultValue("medical_services");
    }
}

public class ClinicConfiguration : IEntityTypeConfiguration<Clinic>
{
    public void Configure(EntityTypeBuilder<Clinic> builder)
    {
        builder.ToTable("Clinics");
        builder.HasKey(c => c.Id);

        builder.Property(c => c.ClinicCode).IsRequired().HasMaxLength(50);
        builder.Property(c => c.PasswordHash).IsRequired().HasMaxLength(200);
        builder.Property(c => c.AutoApproveBookings).HasDefaultValue(true);
        builder.Property(c => c.MaxPatientsPerHour).HasDefaultValue(4);
        builder.Property(c => c.NameAr).IsRequired().HasMaxLength(200);
        builder.Property(c => c.NameEn).HasMaxLength(200).HasDefaultValue(string.Empty);
        builder.Property(c => c.BioAr).HasMaxLength(1000).HasDefaultValue(string.Empty);
        builder.Property(c => c.AddressAr).IsRequired().HasMaxLength(300);
        builder.Property(c => c.GoogleMapsUrl).HasMaxLength(500);
        builder.Property(c => c.Phone).IsRequired().HasMaxLength(30);
        builder.Property(c => c.Rating).HasDefaultValue(4.8);
        builder.Property(c => c.IsActive).HasDefaultValue(true);
        builder.Property(c => c.ApiKey).IsRequired().HasMaxLength(120);
        builder.Property(c => c.ApiKeyHash).HasMaxLength(64);
        builder.Property(c => c.WebhookUrl).HasMaxLength(500);
        builder.Property(c => c.WebhookSecret).IsRequired().HasMaxLength(128);
        builder.Property(c => c.CreatedAt).HasColumnType("datetime2");

        builder.HasOne(c => c.CityArea)
            .WithMany(a => a.Clinics)
            .HasForeignKey(c => c.CityAreaId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(c => c.ClinicCode).IsUnique();
        builder.HasIndex(c => c.ApiKey).IsUnique();
        builder.HasIndex(c => c.ApiKeyHash)
            .IsUnique()
            .HasFilter("[ApiKeyHash] IS NOT NULL")
            .HasDatabaseName("UX_Clinics_ApiKeyHash");
        builder.HasIndex(c => new { c.CityAreaId, c.IsActive })
            .HasDatabaseName("IX_Clinics_CityAreaId_IsActive");
        builder.HasIndex(c => new { c.IsActive, c.Rating })
            .HasDatabaseName("IX_Clinics_IsActive_Rating");
    }
}

public class DoctorConfiguration : IEntityTypeConfiguration<Doctor>
{
    public void Configure(EntityTypeBuilder<Doctor> builder)
    {
        builder.ToTable("Doctors");
        builder.HasKey(d => d.Id);

        builder.Property(d => d.FullNameAr).IsRequired().HasMaxLength(150);
        builder.Property(d => d.TitleAr).HasMaxLength(150).HasDefaultValue(string.Empty);
        builder.Property(d => d.ConsultationFeeJod).HasColumnType("decimal(10,2)").HasPrecision(10, 2);
        builder.Property(d => d.SlotDurationMinutes).HasDefaultValue(30);
        builder.Property(d => d.ExternalClinicDoctorId).HasMaxLength(100);
        builder.Property(d => d.BioAr).HasMaxLength(1000);
        builder.Property(d => d.PhotoUrl).HasMaxLength(500);
        builder.Property(d => d.IsActive).HasDefaultValue(true);

        builder.HasOne(d => d.Clinic)
            .WithMany(c => c.Doctors)
            .HasForeignKey(d => d.ClinicId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(d => d.Specialty)
            .WithMany(s => s.Doctors)
            .HasForeignKey(d => d.SpecialtyId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(d => new { d.ClinicId, d.IsActive })
            .HasDatabaseName("IX_Doctors_ClinicId_IsActive");
        builder.HasIndex(d => new { d.SpecialtyId, d.IsActive })
            .HasDatabaseName("IX_Doctors_SpecialtyId_IsActive");
    }
}
