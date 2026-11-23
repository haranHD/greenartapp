using Greenart.Domain.Enums;
using Greenart.Domain.ValueObjects;

namespace Greenart.Domain.Entities;

public class LandPriceRecord
{
    public Guid Id { get; private set; }
    public string Country { get; private set; } = "India";
    public string State { get; private set; } = "Tamil Nadu";
    public string District { get; private set; } = string.Empty;
    public string? Taluk { get; private set; }
    public string Locality { get; private set; } = string.Empty;
    public string? StreetOrLandmark { get; private set; }
    public string? SurveyNumber { get; private set; }
    public GeoCoordinate Coordinates { get; private set; }
    public LandUsageType LandUsage { get; private set; }
    public LandArea Area { get; private set; }
    public decimal OriginalPrice { get; private set; }
    public decimal NormalizedRatePerCent { get; private set; }
    public decimal NormalizedRatePerSqFt { get; private set; }
    public SourceCategory SourceCategory { get; private set; }
    public string? SourceReference { get; private set; }
    public DateTime ObservationDate { get; private set; }
    public DateTime RetrievalDate { get; private set; }
    public VerificationStatus VerificationStatus { get; private set; }
    public bool IsSynthetic { get; private set; }
    public string? Notes { get; private set; }
    public Guid? SourceDocumentId { get; private set; }
    public SourceDocument? SourceDocument { get; private set; }
    public string? DataQualityFlags { get; private set; }

    private static readonly HashSet<Guid> LegacyPilotIds =
    [
        new("11111111-1111-1111-1111-111111111101"),
        new("11111111-1111-1111-1111-111111111102"),
        new("11111111-1111-1111-1111-111111111103"),
        new("11111111-1111-1111-1111-111111111104"),
        new("11111111-1111-1111-1111-111111111105"),
        new("22222222-2222-2222-2222-222222222201"),
        new("22222222-2222-2222-2222-222222222202"),
        new("22222222-2222-2222-2222-222222222203"),
        new("22222222-2222-2222-2222-222222222204"),
        new("33333333-3333-3333-3333-333333333301"),
        new("33333333-3333-3333-3333-333333333302"),
        new("33333333-3333-3333-3333-333333333303"),
        new("33333333-3333-3333-3333-333333333304"),
    ];

    public bool IsFixture() => IsSynthetic || LegacyPilotIds.Contains(Id);

    // Navigation / compatibility properties for flat access
    public double Latitude => Coordinates.Latitude;
    public double Longitude => Coordinates.Longitude;
    public decimal OriginalArea => Area.Value;
    public AreaUnit OriginalUnit => Area.Unit;

    // EF Core constructor
    private LandPriceRecord() { }

    public LandPriceRecord(
        Guid id,
        string country,
        string state,
        string district,
        string? taluk,
        string locality,
        string? streetOrLandmark,
        string? surveyNumber,
        GeoCoordinate coordinates,
        LandUsageType landUsage,
        LandArea area,
        decimal originalPrice,
        SourceCategory sourceCategory,
        string? sourceReference,
        DateTime observationDate,
        VerificationStatus verificationStatus = VerificationStatus.Unverified,
        bool isSynthetic = false,
        string? notes = null,
        Guid? sourceDocumentId = null,
        string? dataQualityFlags = null)
    {
        if (string.IsNullOrWhiteSpace(country)) throw new ArgumentException("Country is required.", nameof(country));
        if (string.IsNullOrWhiteSpace(state)) throw new ArgumentException("State is required.", nameof(state));
        if (string.IsNullOrWhiteSpace(district)) throw new ArgumentException("District is required.", nameof(district));
        if (string.IsNullOrWhiteSpace(locality)) throw new ArgumentException("Locality is required.", nameof(locality));
        if (originalPrice <= 0) throw new ArgumentOutOfRangeException(nameof(originalPrice), "Price must be strictly positive.");

        Id = id == Guid.Empty ? Guid.NewGuid() : id;
        Country = country.Trim();
        State = state.Trim();
        District = TamilNaduGeoBounds.NormalizeDistrict(district);
        Taluk = taluk?.Trim();
        Locality = locality.Trim();
        StreetOrLandmark = streetOrLandmark?.Trim();
        SurveyNumber = surveyNumber?.Trim();
        Coordinates = coordinates;
        LandUsage = landUsage;
        Area = area;
        OriginalPrice = originalPrice;
        SourceCategory = sourceCategory;
        SourceReference = sourceReference?.Trim();
        ObservationDate = observationDate;
        RetrievalDate = DateTime.UtcNow;
        VerificationStatus = verificationStatus;
        IsSynthetic = isSynthetic;
        Notes = notes?.Trim();
        SourceDocumentId = sourceDocumentId;
        DataQualityFlags = dataQualityFlags?.Trim();

        // Calculate normalized unit rates preserving precision
        var totalCents = area.ToCents();
        var totalSqFt = area.ToSqFt();

        NormalizedRatePerCent = Math.Round(originalPrice / totalCents, 2);
        NormalizedRatePerSqFt = Math.Round(originalPrice / totalSqFt, 2);
    }

    /// <summary>
    /// Checks if this record strictly qualifies as an eligible verified completed sale for market estimation:
    /// - SourceCategory must be VerifiedTransaction (registered completed conveyance)
    /// - VerificationStatus must be Verified
    /// - IsSynthetic must be false
    /// - Price must be strictly positive (> 0)
    /// - Area value and normalized rates must be strictly positive (> 0)
    /// - ObservationDate must be valid and within the approved freshness window (default 36 months)
    /// </summary>
    public bool IsEligibleForMarketEstimation(DateTime asOfDate, int maxAgeMonths = 36)
    {
        if (SourceCategory != SourceCategory.VerifiedTransaction)
            return false;

        if (VerificationStatus != VerificationStatus.Verified)
            return false;

        if (IsFixture())
            return false;

        if (string.IsNullOrWhiteSpace(SourceReference) && SourceDocumentId == null)
            return false;

        if (OriginalPrice <= 0 || NormalizedRatePerSqFt <= 0 || NormalizedRatePerCent <= 0)
            return false;

        if (Area.Value <= 0)
            return false;

        if (ObservationDate == default || ObservationDate == DateTime.MinValue)
            return false;

        var ageInMonths = ((asOfDate.Year - ObservationDate.Year) * 12) + asOfDate.Month - ObservationDate.Month;
        return ageInMonths <= maxAgeMonths && ageInMonths >= -1; // Allow up to 1 month clock skew
    }

    /// <summary>
    /// Explains why a record was excluded from market estimation for auditability.
    /// </summary>
    public bool TryGetIneligibilityReason(DateTime asOfDate, int maxAgeMonths, out string reason)
    {
        if (SourceCategory != SourceCategory.VerifiedTransaction)
        {
            reason = $"Source category '{SourceCategory}' is not an open-market verified transaction deed.";
            return false;
        }
        if (VerificationStatus != VerificationStatus.Verified)
        {
            reason = $"Verification status '{VerificationStatus}' is not verified.";
            return false;
        }
        if (IsFixture())
        {
            reason = "Synthetic fixture records are strictly excluded from market estimation.";
            return false;
        }
        if (OriginalPrice <= 0 || NormalizedRatePerSqFt <= 0 || NormalizedRatePerCent <= 0)
        {
            reason = "Record contains non-positive price or invalid unit rates.";
            return false;
        }
        if (Area.Value <= 0)
        {
            reason = "Record contains zero or invalid parcel area.";
            return false;
        }
        if (ObservationDate == default || ObservationDate == DateTime.MinValue)
        {
            reason = "Record contains invalid transaction date.";
            return false;
        }
        var ageInMonths = ((asOfDate.Year - ObservationDate.Year) * 12) + asOfDate.Month - ObservationDate.Month;
        if (ageInMonths > maxAgeMonths)
        {
            reason = $"Transaction age ({ageInMonths} months) exceeds the approved freshness window ({maxAgeMonths} months).";
            return false;
        }
        if (ageInMonths < -1)
        {
            reason = $"Transaction date is in the future beyond allowed clock skew ({ageInMonths} months).";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    /// <summary>
    /// Computes distance in meters to target search coordinates.
    /// </summary>
    public double DistanceToMeters(GeoCoordinate target) => Coordinates.DistanceToMeters(target);

    public void MarkVerified(string? auditNote = null)
    {
        VerificationStatus = VerificationStatus.Verified;
        if (!string.IsNullOrWhiteSpace(auditNote))
        {
            Notes = string.IsNullOrWhiteSpace(Notes) ? auditNote : $"{Notes} | Verified: {auditNote}";
        }
    }

    public void MarkPendingReview(string? auditNote = null)
    {
        VerificationStatus = VerificationStatus.PendingReview;
        if (!string.IsNullOrWhiteSpace(auditNote))
        {
            Notes = string.IsNullOrWhiteSpace(Notes) ? $"PendingReview: {auditNote}" : $"{Notes} | PendingReview: {auditNote}";
        }
    }

    public void MarkRejected(string reason)
    {
        VerificationStatus = VerificationStatus.Rejected;
        Notes = string.IsNullOrWhiteSpace(Notes) ? $"Rejected: {reason}" : $"{Notes} | Rejected: {reason}";
    }

    public void Archive(string reason)
    {
        VerificationStatus = VerificationStatus.Archived;
        Notes = string.IsNullOrWhiteSpace(Notes) ? $"Archived: {reason}" : $"{Notes} | Archived: {reason}";
    }

    public void AttachSourceDocument(Guid sourceDocumentId)
    {
        if (sourceDocumentId == Guid.Empty) throw new ArgumentException("SourceDocumentId cannot be empty.", nameof(sourceDocumentId));
        SourceDocumentId = sourceDocumentId;
    }

    public void SetDataQualityFlags(string? flags)
    {
        DataQualityFlags = flags?.Trim();
    }
}
