using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SagraFacile.Domain.Features.Events;

namespace SagraFacile.Infrastructure.Data.Configurations.Events;

public class EventConfiguration : IEntityTypeConfiguration<Event>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<Event> entity)
    {
        entity.HasKey(e => e.Id);
        entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
        entity.Property(e => e.Description).HasMaxLength(1000);
        entity.Property(e => e.Currency).IsRequired().HasMaxLength(10);
        entity.Property(e => e.CurrencySymbol).IsRequired().HasMaxLength(5);
        // At most one event can be active.
        entity.HasIndex(e => e.IsActive)
            .IsUnique()
            .HasFilter("\"IsActive\"")
            .HasDatabaseName("IX_Events_SingleActive");
        entity.Property(e => e.AdditionalOptions)
            .HasColumnType("jsonb")
            .HasConversion(
                v => JsonSerializer.Serialize(v, JsonOptions),
                v => string.IsNullOrEmpty(v)
                    ? new EventAdditionalOptions()
                    : JsonSerializer.Deserialize<EventAdditionalOptions>(v, JsonOptions) ?? new EventAdditionalOptions())
            .HasDefaultValue(new EventAdditionalOptions());
    }
}
