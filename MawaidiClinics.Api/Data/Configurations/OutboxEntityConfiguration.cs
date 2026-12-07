using MawaidiClinics.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MawaidiClinics.Api.Data.Configurations;

public class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("OutboxMessages");
        builder.HasKey(o => o.Id);

        builder.Property(o => o.EventType).IsRequired().HasMaxLength(80);
        builder.Property(o => o.Payload).IsRequired();
        builder.Property(o => o.CreatedAt).HasColumnType("datetime2");
        builder.Property(o => o.ProcessedAt).HasColumnType("datetime2");
        builder.Property(o => o.Status).IsRequired();
        builder.Property(o => o.RetryCount).HasDefaultValue(0);
        builder.Property(o => o.NextRetryAt).HasColumnType("datetime2");
        builder.Property(o => o.LastError).HasMaxLength(1000);
        builder.Property(o => o.CorrelationId).IsRequired().HasMaxLength(80);
        builder.Property(o => o.IdempotencyKey).IsRequired().HasMaxLength(180);

        builder.HasIndex(o => o.IdempotencyKey)
            .IsUnique()
            .HasDatabaseName("UX_OutboxMessages_IdempotencyKey");

        builder.HasIndex(o => new { o.Status, o.NextRetryAt, o.CreatedAt })
            .HasDatabaseName("IX_OutboxMessages_Status_NextRetryAt_CreatedAt");

        builder.HasIndex(o => o.CorrelationId)
            .HasDatabaseName("IX_OutboxMessages_CorrelationId");
    }
}
