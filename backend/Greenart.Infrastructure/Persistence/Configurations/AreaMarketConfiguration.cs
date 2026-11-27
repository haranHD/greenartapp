using Greenart.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NetTopologySuite.Geometries;

namespace Greenart.Infrastructure.Persistence.Configurations;

public sealed class AreaMarketLocationConfiguration : IEntityTypeConfiguration<AreaMarketLocation>
{
    public void Configure(EntityTypeBuilder<AreaMarketLocation> b)
    {
        b.ToTable("area_market_locations");
        b.Property<Point>("Location").HasColumnType("geography(Point,4326)");
        b.HasIndex("Location").HasMethod("gist");
        b.HasIndex(x => new { x.Latitude, x.Longitude, x.Locality, x.Taluk, x.District, x.State }).IsUnique();
        b.Property(x => x.Locality).HasMaxLength(180);
        b.Property(x => x.Taluk).HasMaxLength(120);
        b.Property(x => x.District).HasMaxLength(100);
        b.Property(x => x.State).HasMaxLength(100);
    }
}

public sealed class AreaMarketResearchConfiguration : IEntityTypeConfiguration<AreaMarketResearch>
{
    public void Configure(EntityTypeBuilder<AreaMarketResearch> b)
    {
        b.ToTable("area_market_research");
        b.HasOne(x => x.Location).WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.LocationId, x.Category }).IsUnique()
            .HasFilter("\"Status\" IN ('Queued', 'Running')");
        b.HasIndex(x => new { x.LocationId, x.Category, x.CompletedUtc });
        b.HasIndex(x => new { x.Status, x.DueUtc });
        b.HasIndex(x => x.StartedUtc);
        b.Property(x => x.CentralPerCent).HasPrecision(20, 2);
        b.Property(x => x.LowPerCent).HasPrecision(20, 2);
        b.Property(x => x.HighPerCent).HasPrecision(20, 2);
        b.Property(x => x.EvidenceJson).HasColumnType("jsonb");
    }
}
