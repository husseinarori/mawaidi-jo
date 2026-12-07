using MawaidiClinics.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MawaidiClinics.Api.Data.Configurations;

public class SuperAdminAccountConfiguration : IEntityTypeConfiguration<SuperAdminAccount>
{
    public void Configure(EntityTypeBuilder<SuperAdminAccount> builder)
    {
        builder.ToTable("SuperAdminAccounts");
        builder.HasKey(a => a.Id);

        builder.Property(a => a.Username).IsRequired().HasMaxLength(100);
        builder.Property(a => a.FullName).IsRequired().HasMaxLength(150);
        builder.Property(a => a.Email).HasMaxLength(180);
        builder.Property(a => a.PasswordHash).IsRequired().HasMaxLength(200);
        builder.Property(a => a.IsActive).HasDefaultValue(true);
        builder.Property(a => a.MustChangePassword).HasDefaultValue(false);
        builder.Property(a => a.MfaEnabled).HasDefaultValue(false);
        builder.Property(a => a.MfaSecretProtected).HasMaxLength(256);
        builder.Property(a => a.FailedLoginCount).HasDefaultValue(0);
        builder.Property(a => a.LockoutEndUtc).HasColumnType("datetime2");
        builder.Property(a => a.PasswordChangedAtUtc).HasColumnType("datetime2");
        builder.Property(a => a.LastLoginAtUtc).HasColumnType("datetime2");
        builder.Property(a => a.CreatedAt).HasColumnType("datetime2");

        builder.HasIndex(a => a.Username)
            .IsUnique()
            .HasDatabaseName("UX_SuperAdminAccounts_Username");
    }
}

public class AuthSessionConfiguration : IEntityTypeConfiguration<AuthSession>
{
    public void Configure(EntityTypeBuilder<AuthSession> builder)
    {
        builder.ToTable("AuthSessions");
        builder.HasKey(s => s.Id);

        builder.Property(s => s.ActorType).IsRequired().HasMaxLength(40);
        builder.Property(s => s.Role).IsRequired().HasMaxLength(40);
        builder.Property(s => s.CurrentTokenHash).IsRequired().HasMaxLength(128);
        builder.Property(s => s.DeviceInfo).HasMaxLength(200);
        builder.Property(s => s.IpAddress).HasMaxLength(64);
        builder.Property(s => s.CreatedAtUtc).HasColumnType("datetime2");
        builder.Property(s => s.ExpiresAtUtc).HasColumnType("datetime2");
        builder.Property(s => s.LastUsedAtUtc).HasColumnType("datetime2");
        builder.Property(s => s.RevokedAtUtc).HasColumnType("datetime2");
        builder.Property(s => s.RevocationReason).HasMaxLength(200);

        builder.HasIndex(s => new { s.ActorType, s.ActorId, s.Status })
            .HasDatabaseName("IX_AuthSessions_Actor_Status");
        builder.HasIndex(s => s.CurrentTokenHash)
            .HasDatabaseName("IX_AuthSessions_CurrentTokenHash");
        builder.HasIndex(s => s.ExpiresAtUtc)
            .HasDatabaseName("IX_AuthSessions_ExpiresAtUtc");
    }
}

public class AuthRefreshTokenConfiguration : IEntityTypeConfiguration<AuthRefreshToken>
{
    public void Configure(EntityTypeBuilder<AuthRefreshToken> builder)
    {
        builder.ToTable("AuthRefreshTokens");
        builder.HasKey(t => t.Id);

        builder.Property(t => t.TokenHash).IsRequired().HasMaxLength(128);
        builder.Property(t => t.CreatedAtUtc).HasColumnType("datetime2");
        builder.Property(t => t.ExpiresAtUtc).HasColumnType("datetime2");
        builder.Property(t => t.UsedAtUtc).HasColumnType("datetime2");
        builder.Property(t => t.RevokedAtUtc).HasColumnType("datetime2");

        builder.HasOne(t => t.Session)
            .WithMany(s => s.RefreshTokens)
            .HasForeignKey(t => t.SessionId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(t => t.TokenHash)
            .IsUnique()
            .HasDatabaseName("UX_AuthRefreshTokens_TokenHash");
        builder.HasIndex(t => t.SessionId)
            .HasDatabaseName("IX_AuthRefreshTokens_SessionId");
    }
}

public class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> builder)
    {
        builder.ToTable("AuditLogs");
        builder.HasKey(a => a.Id);

        builder.Property(a => a.ActorId).IsRequired().HasMaxLength(80);
        builder.Property(a => a.ActorType).IsRequired().HasMaxLength(40);
        builder.Property(a => a.Action).IsRequired().HasMaxLength(100);
        builder.Property(a => a.EntityType).IsRequired().HasMaxLength(80);
        builder.Property(a => a.EntityId).IsRequired().HasMaxLength(80);
        builder.Property(a => a.TimestampUtc).HasColumnType("datetime2");
        builder.Property(a => a.Result).IsRequired().HasMaxLength(40);
        builder.Property(a => a.CorrelationId).IsRequired().HasMaxLength(80);
        builder.Property(a => a.IpAddress).HasMaxLength(64);
        builder.Property(a => a.DetailsJson).HasMaxLength(1000);

        builder.HasIndex(a => a.TimestampUtc)
            .HasDatabaseName("IX_AuditLogs_TimestampUtc");
        builder.HasIndex(a => new { a.ActorType, a.ActorId, a.TimestampUtc })
            .HasDatabaseName("IX_AuditLogs_Actor_Timestamp");
        builder.HasIndex(a => new { a.ClinicId, a.TimestampUtc })
            .HasDatabaseName("IX_AuditLogs_ClinicId_Timestamp");
        builder.HasIndex(a => new { a.Action, a.Result, a.TimestampUtc })
            .HasDatabaseName("IX_AuditLogs_Action_Result_Timestamp");
    }
}
