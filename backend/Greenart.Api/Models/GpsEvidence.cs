using System.ComponentModel.DataAnnotations.Schema;
using System.Text.Json.Serialization;

namespace Greenart.Api.Models;

[Table("gps_evidence")]
public sealed class GpsEvidence
{
    [Column("id")] public Guid Id { get; set; }
    [Column("listing_id")] public Guid ListingId { get; set; }
    [Column("seller_id")] public Guid SellerId { get; set; }
    [Column("media_id")] public Guid? MediaId { get; set; }
    [Column("latitude")] public double Latitude { get; set; }
    [Column("longitude")] public double Longitude { get; set; }
    [Column("accuracy")] public double Accuracy { get; set; }
    [Column("selected_latitude")] public double SelectedLatitude { get; set; }
    [Column("selected_longitude")] public double SelectedLongitude { get; set; }
    [Column("distance")] public double Distance { get; set; }
    [Column("mismatch")] public bool Mismatch { get; set; }
    [Column("mocked")] public bool? Mocked { get; set; }
    [Column("captured_at")] public DateTime CapturedAt { get; set; }
    [Column("reading_at")] public DateTime ReadingAt { get; set; }
    [Column("received_at")] public DateTime ReceivedAt { get; set; }
    [Column("offset_minutes")] public int OffsetMinutes { get; set; }
    [JsonIgnore]
    [Column("hash")] public string Hash { get; set; } = null!;
    [Column("quality")] public string Quality { get; set; } = null!;
    [Column("address")] public string? Address { get; set; }
    [Column("locality")] public string? Locality { get; set; }
    [Column("district")] public string? District { get; set; }
    [Column("state")] public string? State { get; set; }
    [JsonIgnore]
    [Column("original")] public byte[] Original { get; set; } = null!;
    [JsonIgnore]
    [Column("watermarked")] public byte[] Watermarked { get; set; } = null!;
}

[Table("gps_review")]
public sealed class GpsReview
{
    [Column("id")] public Guid Id { get; set; }
    [Column("evidence_id")] public Guid EvidenceId { get; set; }
    [Column("reviewer_id")] public Guid ReviewerId { get; set; }
    [Column("reviewed_at")] public DateTime ReviewedAt { get; set; }
    [Column("status")] public string Status { get; set; } = null!;
    [Column("comments")] public string? Comments { get; set; }
}
