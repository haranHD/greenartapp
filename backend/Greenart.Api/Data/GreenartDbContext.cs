using Greenart.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace Greenart.Api.Data;

/// <summary>
/// Preserved PostgreSQL + PostGIS DbContext.
/// Never calls EnsureCreated or destructive migrations against the preserved database.
/// </summary>
public sealed class GreenartDbContext(DbContextOptions<GreenartDbContext> options) : DbContext(options)
{
    public DbSet<GpsEvidence> Evidence => Set<GpsEvidence>();
    public DbSet<GpsReview> EvidenceReviews => Set<GpsReview>();
    public DbSet<UserMembership> Memberships => Set<UserMembership>();
    public DbSet<MembershipEvent> MembershipHistory => Set<MembershipEvent>();
    public DbSet<MembershipPlan> MembershipPlans => Set<MembershipPlan>();
    public DbSet<UserEntity> Users => Set<UserEntity>();
    public DbSet<UserRefreshTokenEntity> UserRefreshTokens => Set<UserRefreshTokenEntity>();
    public DbSet<SellerApplicationEntity> SellerApplications => Set<SellerApplicationEntity>();
    public DbSet<SellerProfileEntity> SellerProfiles => Set<SellerProfileEntity>();
    public DbSet<MarketplaceListingEntity> MarketplaceListings => Set<MarketplaceListingEntity>();
    public DbSet<ListingMediaEntity> ListingMedia => Set<ListingMediaEntity>();
    public DbSet<ListingMediaBlobEntity> ListingMediaBlobs => Set<ListingMediaBlobEntity>();
    public DbSet<ListingPriceChangeEntity> ListingPriceChanges => Set<ListingPriceChangeEntity>();
    public DbSet<ListingModerationChangeEntity> ListingModerationChanges => Set<ListingModerationChangeEntity>();
    public DbSet<ListingFavouriteEntity> ListingFavourites => Set<ListingFavouriteEntity>();
    public DbSet<ListingEnquiryEntity> ListingEnquiries => Set<ListingEnquiryEntity>();

    public DbSet<ValuationCacheEntry> ValuationCache => Set<ValuationCacheEntry>();

    public DbSet<ValuationSnapshot> ValuationSnapshots => Set<ValuationSnapshot>();
    public DbSet<ValuationResearchAttempt> ValuationResearchAttempts => Set<ValuationResearchAttempt>();

    public DbSet<PremiumSubscription> PremiumSubscriptions => Set<PremiumSubscription>();
    public DbSet<PremiumSubscriptionEvent> PremiumSubscriptionEvents => Set<PremiumSubscriptionEvent>();
    public DbSet<PremiumSubscriptionOrder> PremiumSubscriptionOrders => Set<PremiumSubscriptionOrder>();
    public DbSet<PremiumBrokerProfile> PremiumBrokerProfiles => Set<PremiumBrokerProfile>();
    public DbSet<ValuationUsageSettings> ValuationUsageSettings => Set<ValuationUsageSettings>();
    public DbSet<ValuationUsageRequest> ValuationUsageRequests => Set<ValuationUsageRequest>();
    public DbSet<ValuationDayPass> ValuationDayPasses => Set<ValuationDayPass>();
    public DbSet<ValuationCheckoutHold> ValuationCheckoutHolds => Set<ValuationCheckoutHold>();
    public DbSet<ValuationUsageAudit> ValuationUsageAudit => Set<ValuationUsageAudit>();

    public DbSet<AppVersionPolicy> AppVersionPolicies => Set<AppVersionPolicy>();

    public DbSet<TitleVaultDocument> TitleDocuments => Set<TitleVaultDocument>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<ValuationUsageRequest>().HasKey(row => new { row.UserId, row.RequestId });

        modelBuilder.Entity<AppVersionPolicy>(entity =>
        {
            entity.ToTable("app_version_policies", "public");
            entity.HasKey(policy => policy.Platform);
            entity.Property(policy => policy.Platform).HasColumnName("platform");
            entity.Property(policy => policy.LatestVersion).HasColumnName("latest_version");
            entity.Property(policy => policy.LatestBuild).HasColumnName("latest_build");
            entity.Property(policy => policy.MinimumBuild).HasColumnName("minimum_build");
            entity.Property(policy => policy.Title).HasColumnName("title");
            entity.Property(policy => policy.Description).HasColumnName("description");
            entity.Property(policy => policy.ReleaseNotes).HasColumnName("release_notes");
            entity.Property(policy => policy.Mode).HasColumnName("mode");
            entity.Property(policy => policy.StoreUrl).HasColumnName("store_url");
            entity.Property(policy => policy.Enabled).HasColumnName("enabled");
            entity.Property(policy => policy.EffectiveAt).HasColumnName("effective_at");
            entity.Property(policy => policy.UpdatedAt).HasColumnName("updated_at");
            entity.Property(policy => policy.UpdatedById).HasColumnName("updated_by_id");
            entity.Property(policy => policy.Revision).HasColumnName("revision").IsConcurrencyToken();
        });

        modelBuilder.Entity<TitleVaultDocument>(entity =>
        {
            entity.ToTable("title_vault_documents", "public");
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).HasColumnName("id");
            entity.Property(row => row.UserId).HasColumnName("user_id");
            entity.Property(row => row.FileName).HasColumnName("file_name");
            entity.Property(row => row.DocumentType).HasColumnName("document_type");
            entity.Property(row => row.Content).HasColumnName("content");
            entity.Property(row => row.FileSizeBytes).HasColumnName("file_size_bytes");
            entity.Property(row => row.FileChecksumSha256).HasColumnName("file_checksum_sha256");
            entity.Property(row => row.Status).HasColumnName("status").IsConcurrencyToken();
            entity.Property(row => row.SurveyNumber).HasColumnName("survey_number");
            entity.Property(row => row.Locality).HasColumnName("locality");
            entity.Property(row => row.District).HasColumnName("district");
            entity.Property(row => row.ReviewNotes).HasColumnName("review_notes");
            entity.Property(row => row.ReviewedById).HasColumnName("reviewed_by_id");
            entity.Property(row => row.SubmittedAt).HasColumnName("submitted_at");
            entity.Property(row => row.ReviewedAt).HasColumnName("reviewed_at");
        });


        modelBuilder.Entity<ValuationCacheEntry>(entity =>
        {
            entity.ToTable("valuation_cache", "public");
            entity.HasKey(row => row.LocationKey);
            entity.Property(row => row.LocationKey).HasColumnName("location_key");
            entity.Property(row => row.ValuationId).HasColumnName("valuation_id");
            entity.HasIndex(row => row.ValuationId).IsUnique();
            entity.Property(row => row.Latitude).HasColumnName("latitude");
            entity.Property(row => row.Longitude).HasColumnName("longitude");
            entity.Property(row => row.ResearchProvider).HasColumnName("research_provider");
            entity.Property(row => row.Model).HasColumnName("model");
            entity.Property(row => row.MethodologyVersion).HasColumnName("methodology_version");
            entity.Property(row => row.CreatedUtc).HasColumnName("created_utc");
            entity.Property(row => row.ExpiresUtc).HasColumnName("expires_utc");
            entity.Property(row => row.NextRefreshUtc).HasColumnName("next_refresh_utc");
            entity.Property(row => row.CacheHits).HasColumnName("cache_hits");
            entity.HasOne(row => row.Snapshot).WithMany().HasForeignKey(row => row.ValuationId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.Property(row => row.RetryAfterUtc).HasColumnName("retry_after_utc");
        });

        modelBuilder.Entity<ValuationSnapshot>(entity =>
        {
            entity.ToTable("valuation_snapshots", "public");
            entity.HasKey(row => row.ValuationId);
            entity.Property(row => row.ValuationId).HasColumnName("valuation_id");
            entity.Property(row => row.LocationKey).HasColumnName("location_key");
            entity.Property(row => row.Latitude).HasColumnName("latitude");
            entity.Property(row => row.Longitude).HasColumnName("longitude");
            entity.Property(row => row.ResearchProvider).HasColumnName("research_provider");
            entity.Property(row => row.Model).HasColumnName("model");
            entity.Property(row => row.MethodologyVersion).HasColumnName("methodology_version");
            entity.Property(row => row.CreatedUtc).HasColumnName("created_utc");
            entity.Property(row => row.ExpiresUtc).HasColumnName("expires_utc");
            entity.Property(row => row.NextRefreshUtc).HasColumnName("next_refresh_utc");
            entity.Property(row => row.ResponseJson).HasColumnName("response_json").HasColumnType("jsonb");
            entity.Property(row => row.ProvenanceJson).HasColumnName("provenance_json").HasColumnType("jsonb");
        });

        modelBuilder.Entity<ValuationResearchAttempt>(entity =>
        {
            entity.ToTable("valuation_research_attempts", "public");
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).HasColumnName("id");
            entity.Property(row => row.LocationKey).HasColumnName("location_key");
            entity.Property(row => row.DueUtc).HasColumnName("due_utc");
            entity.Property(row => row.StartedUtc).HasColumnName("started_utc");
            entity.Property(row => row.FinishedUtc).HasColumnName("finished_utc");
            entity.Property(row => row.Status).HasColumnName("status");
            entity.Property(row => row.ReservedCostUsd).HasColumnName("reserved_cost_usd");
            entity.Property(row => row.EstimatedCostUsd).HasColumnName("estimated_cost_usd");
            entity.Property(row => row.AiCalls).HasColumnName("ai_calls");
            entity.Property(row => row.InputTokens).HasColumnName("input_tokens");
            entity.Property(row => row.OutputTokens).HasColumnName("output_tokens");
            entity.Property(row => row.TavilyCalls).HasColumnName("tavily_calls");
        });

        modelBuilder.Entity<PremiumSubscriptionOrder>().HasOne<PremiumSubscription>()
            .WithMany().HasForeignKey(order => order.Reference);
        modelBuilder.Entity<PremiumSubscriptionEvent>().HasOne<PremiumSubscription>()
            .WithMany().HasForeignKey(entry => entry.Reference);

        modelBuilder.Entity<UserEntity>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(u => u.Id);
            entity.Property(u => u.Id).HasColumnName("id");
            entity.Property(u => u.Email).HasColumnName("email").HasMaxLength(256).IsRequired();
            entity.HasIndex(u => u.Email).IsUnique().HasDatabaseName("idx_users_email_unique");
            entity.Property(u => u.FullName).HasColumnName("full_name").HasMaxLength(150).IsRequired();
            entity.Property(u => u.PhoneNumber).HasColumnName("phone_number").HasMaxLength(25);
            entity.Property(u => u.GoogleSubjectId).HasColumnName("google_subject_id").HasMaxLength(255).IsRequired();
            entity.HasIndex(u => u.GoogleSubjectId).IsUnique().HasDatabaseName("idx_users_google_subject_id_unique");
            entity.Property(u => u.AvatarUrl).HasColumnName("avatar_url").HasMaxLength(1000);
            entity.Property(u => u.Role).HasColumnName("role").HasConversion<string>().HasMaxLength(50).IsRequired();
            entity.Property(u => u.AccountStatus).HasColumnName("account_status").HasConversion<string>().HasMaxLength(50).IsRequired();
            entity.Property(u => u.IsSellerVerified).HasColumnName("is_seller_verified").IsRequired();
            entity.Property(u => u.SellerType).HasColumnName("seller_type").HasConversion<string>().HasMaxLength(50).IsRequired();
            entity.Property(u => u.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(u => u.LastLoginAtUtc).HasColumnName("last_login_at_utc").HasColumnType("timestamp with time zone");
            entity.Property(u => u.PasswordHash).HasColumnName("password_hash").HasMaxLength(256);
            entity.Property(u => u.PasswordSalt).HasColumnName("password_salt").HasMaxLength(128);
            entity.Property(u => u.RecoveryAttempts).HasColumnName("recovery_attempts");
            entity.Property(u => u.RecoveryRequestedAt).HasColumnName("recovery_requested_at");
            entity.Property(u => u.OtpHash).IsConcurrencyToken().HasColumnName("otp_hash").HasMaxLength(256);
            entity.Property(u => u.OtpExpiresAtUtc).HasColumnName("otp_expires_at_utc").HasColumnType("timestamp with time zone");
            entity.Property(u => u.IsEmailVerified).HasColumnName("is_email_verified").IsRequired().HasDefaultValue(false);
        });

        modelBuilder.Entity<UserRefreshTokenEntity>(entity =>
        {
            entity.ToTable("user_refresh_tokens");
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Id).HasColumnName("id");
            entity.Property(t => t.UserId).HasColumnName("user_id").IsRequired();
            entity.Property(t => t.TokenHash).HasColumnName("token_hash").HasMaxLength(128).IsRequired();
            entity.Property(t => t.ExpiresAtUtc).HasColumnName("expires_at_utc").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(t => t.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(t => t.RevokedAtUtc).HasColumnName("revoked_at_utc").HasColumnType("timestamp with time zone");

            entity.HasIndex(t => t.TokenHash).HasDatabaseName("idx_user_refresh_tokens_token_hash");
            entity.HasIndex(t => new { t.UserId, t.ExpiresAtUtc }).HasDatabaseName("idx_user_refresh_tokens_user_expiry");

            entity.HasOne(t => t.User)
                .WithMany(u => u.RefreshTokens)
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SellerApplicationEntity>(entity =>
        {
            entity.ToTable("seller_applications");
            entity.HasKey(a => a.Id);
            entity.Property(a => a.Id).HasColumnName("id");
            entity.Property(a => a.UserId).HasColumnName("user_id");
            entity.Property(a => a.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32);
            entity.Property(a => a.ApplicantFeedback).HasColumnName("applicant_feedback").HasMaxLength(1000);
            entity.Property(a => a.ReviewNotes).HasColumnName("review_notes").HasMaxLength(2000);
            entity.Property(a => a.ReviewedByUserId).HasColumnName("reviewed_by_user_id");
            entity.Property(a => a.ReviewedAtUtc).HasColumnName("reviewed_at_utc").HasColumnType("timestamp with time zone");
            entity.Property(a => a.SubmittedAtUtc).HasColumnName("submitted_at_utc").HasColumnType("timestamp with time zone");
            entity.Property(a => a.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone");
            entity.Property(a => a.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType("timestamp with time zone");
            entity.Property(a => a.Version).HasColumnName("version").IsConcurrencyToken();
            entity.OwnsOne(a => a.Details, details =>
            {
                details.Property(d => d.ApplicantName).HasColumnName("applicant_name").HasMaxLength(150);
                details.Property(d => d.SellerType).HasColumnName("seller_type").HasConversion<string>().HasMaxLength(32);
                details.Property(d => d.ContactInformation).HasColumnName("contact_information").HasMaxLength(250);
                details.Property(d => d.OperatingDistrict).HasColumnName("operating_district").HasMaxLength(100);
                details.Property(d => d.OperatingLocality).HasColumnName("operating_locality").HasMaxLength(150);
                details.Property(d => d.BusinessDetails).HasColumnName("business_details").HasMaxLength(1000);
                details.Property(d => d.AuthorisationInformation).HasColumnName("authorisation_information").HasMaxLength(2000);
                details.Property(d => d.DeclaresAccuracy).HasColumnName("declares_accuracy");
            });
            entity.HasOne<UserEntity>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<UserEntity>().WithMany().HasForeignKey(a => a.ReviewedByUserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SellerProfileEntity>(entity =>
        {
            entity.ToTable("seller_profiles");
            entity.HasKey(p => p.UserId);
            entity.Property(p => p.UserId).HasColumnName("user_id");
            entity.Property(p => p.CurrentApplicationId).HasColumnName("current_application_id");
            entity.Property(p => p.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32);
            entity.Property(p => p.ApprovedAtUtc).HasColumnName("approved_at_utc").HasColumnType("timestamp with time zone");
            entity.Property(p => p.SuspendedAtUtc).HasColumnName("suspended_at_utc").HasColumnType("timestamp with time zone");
            entity.Property(p => p.SuspensionReason).HasColumnName("suspension_reason").HasMaxLength(1000);
            entity.Property(p => p.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone");
            entity.Property(p => p.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType("timestamp with time zone");
            entity.HasOne<UserEntity>().WithOne().HasForeignKey<SellerProfileEntity>(p => p.UserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SellerApplicationEntity>().WithOne().HasForeignKey<SellerProfileEntity>(p => p.CurrentApplicationId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<MarketplaceListingEntity>(entity =>
        {
            entity.ToTable("marketplace_listings");
            entity.HasKey(l => l.Id);
            entity.Property(l => l.Id).HasColumnName("id");
            entity.Property(l => l.Title).HasColumnName("title").HasMaxLength(250).IsRequired();
            entity.Property(l => l.Description).HasColumnName("description").HasColumnType("text").IsRequired();
            entity.Property(l => l.SellerId).HasColumnName("seller_id").IsRequired();
            entity.Property(l => l.Locality).HasColumnName("locality").HasMaxLength(150).IsRequired();
            entity.Property(l => l.District).HasColumnName("district").HasMaxLength(100).IsRequired();
            entity.Property(l => l.State).HasColumnName("state").HasMaxLength(100).IsRequired();
            entity.Property(l => l.Taluk).HasColumnName("taluk").HasMaxLength(100);
            entity.Property(l => l.StreetAddress).HasColumnName("street_address").HasMaxLength(250);
            entity.Property(l => l.SurveyNumber).HasColumnName("survey_number").HasMaxLength(100);
            entity.Property(l => l.Location).HasColumnName("location").HasColumnType("geography(Point, 4326)").IsRequired();
            entity.Property(l => l.HasExactLocation).HasColumnName("has_exact_location");
            entity.Property(l => l.Village).HasColumnName("village").HasMaxLength(150);
            entity.Property(l => l.Landmark).HasColumnName("landmark").HasMaxLength(200);
            entity.Property(l => l.LandClassification).HasColumnName("land_classification").HasMaxLength(100);
            entity.Property(l => l.SellerRelationship).HasColumnName("seller_relationship").HasMaxLength(100);
            entity.Property(l => l.EnteredArea).HasColumnName("entered_area").HasPrecision(18, 4);
            entity.Property(l => l.EnteredAreaUnit).HasColumnName("entered_area_unit").HasConversion(
                v => v.HasValue ? (v.Value == PropertyAreaUnit.Cents ? "Cent" : v.Value == PropertyAreaUnit.Acres ? "Acre" : "SqFt") : null,
                s => s == null ? (PropertyAreaUnit?)PropertyAreaUnit.Cents
                    : s == "Acre" || s == "Acres" ? PropertyAreaUnit.Acres
                    : s == "SqFt" || s == "SquareFeet" ? PropertyAreaUnit.SquareFeet
                    : PropertyAreaUnit.Cents
            ).HasMaxLength(20);
            entity.Property(l => l.OriginalAskingPrice).HasColumnName("original_asking_price").HasPrecision(18, 2);
            entity.Property(l => l.Negotiable).HasColumnName("negotiable");
            entity.Property(l => l.PricingNotes).HasColumnName("pricing_notes").HasMaxLength(1000);
            entity.Property(l => l.ParcelFingerprint).HasColumnName("parcel_fingerprint").HasMaxLength(64);
            entity.Property(l => l.CreationRequestId).HasColumnName("creation_request_id");
            entity.Property(l => l.Version).HasColumnName("version").IsConcurrencyToken();
            entity.Property(l => l.SaleStatus).HasColumnName("sale_status").HasConversion<string>().HasMaxLength(25);
            entity.Property(l => l.PublishedAtUtc).HasColumnName("published_at_utc").HasColumnType("timestamp with time zone");
            entity.Property(l => l.LandUsage).HasColumnName("land_usage").HasConversion<string>().HasMaxLength(50).IsRequired();
            entity.Property(l => l.ExtentCent).HasColumnName("extent_cent").HasPrecision(18, 4).IsRequired();
            entity.Property(l => l.ExtentSqFt).HasColumnName("extent_sqft").HasPrecision(18, 2).IsRequired();
            entity.Property(l => l.AskingPriceTotal).HasColumnName("asking_price_total").HasPrecision(18, 2).IsRequired();
            entity.Property(l => l.AskingRatePerCent).HasColumnName("asking_rate_per_cent").HasPrecision(18, 2).IsRequired();
            entity.Property(l => l.AskingRatePerSqFt).HasColumnName("asking_rate_per_sqft").HasPrecision(18, 2).IsRequired();
            entity.Property(l => l.GuidelineRatePerCent).HasColumnName("guideline_rate_per_cent").HasPrecision(18, 2);
            entity.Property(l => l.GuidelineRatePerSqFt).HasColumnName("guideline_rate_per_sqft").HasPrecision(18, 2);
            entity.Property(l => l.EstimatedMarketMedianPerCent).HasColumnName("estimated_market_median_per_cent").HasPrecision(18, 2);
            entity.Property(l => l.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(50).IsRequired();
            entity.Property(l => l.RejectionReason).HasColumnName("rejection_reason").HasMaxLength(1000);
            entity.Property(l => l.ModerationNotes).HasColumnName("moderation_notes").HasMaxLength(2000);
            entity.Property(l => l.ReviewedByUserId).HasColumnName("reviewed_by_user_id");
            entity.Property(l => l.ReviewedSellerApplicationId).HasColumnName("reviewed_seller_application_id");
            entity.Property(l => l.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(l => l.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType("timestamp with time zone").IsRequired();

            entity.OwnsOne(l => l.Features, features =>
            {
                features.Property(f => f.RoadAccess).HasColumnName("road_access").HasMaxLength(100);
                features.Property(f => f.RoadWidthFeet).HasColumnName("road_width_feet").HasPrecision(8, 2);
                features.Property(f => f.RoadFrontageFeet).HasColumnName("road_frontage_feet").HasPrecision(8, 2);
                features.Property(f => f.WaterAvailable).HasColumnName("water_available");
                features.Property(f => f.ElectricityAvailable).HasColumnName("electricity_available");
                features.Property(f => f.Fenced).HasColumnName("fenced");
                features.Property(f => f.PlotDimensions).HasColumnName("plot_dimensions").HasMaxLength(120);
                features.Property(f => f.ApprovalDetails).HasColumnName("approval_details").HasMaxLength(500);
            });

            entity.OwnsOne(l => l.Coordinates, coord =>
            {
                coord.Property(c => c.Latitude).HasColumnName("latitude").HasPrecision(9, 6).IsRequired();
                coord.Property(c => c.Longitude).HasColumnName("longitude").HasPrecision(9, 6).IsRequired();
            });

            entity.HasOne(l => l.Seller).WithMany().HasForeignKey(l => l.SellerId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<UserEntity>().WithMany().HasForeignKey(l => l.ReviewedByUserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<SellerApplicationEntity>().WithMany().HasForeignKey(l => l.ReviewedSellerApplicationId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ListingMediaEntity>(entity =>
        {
            entity.ToTable("listing_media");
            entity.HasKey(m => m.Id);
            entity.Property(m => m.Id).HasColumnName("id");
            entity.Property(m => m.ListingId).HasColumnName("listing_id");
            entity.Property(m => m.Kind).HasColumnName("kind").HasConversion<string>().HasMaxLength(25);
            entity.Property(m => m.ContentType).HasColumnName("content_type").HasMaxLength(60);
            entity.Property(m => m.IsCover).HasColumnName("is_cover");
            entity.Property(m => m.SortOrder).HasColumnName("sort_order");
            entity.Property(m => m.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone");
            entity.HasOne<MarketplaceListingEntity>().WithMany().HasForeignKey(m => m.ListingId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ListingMediaBlobEntity>(entity =>
        {
            entity.ToTable("listing_media_blobs");
            entity.HasKey(b => b.MediaId);
            entity.Property(b => b.MediaId).HasColumnName("media_id");
            entity.Property(b => b.Content).HasColumnName("content");
            entity.HasOne<ListingMediaEntity>().WithOne().HasForeignKey<ListingMediaBlobEntity>(b => b.MediaId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ListingPriceChangeEntity>(entity =>
        {
            entity.ToTable("listing_price_changes");
            entity.HasKey(h => h.Id);
            entity.Property(h => h.Id).HasColumnName("id");
            entity.Property(h => h.ListingId).HasColumnName("listing_id");
            entity.Property(h => h.ChangedByUserId).HasColumnName("changed_by_user_id");
            entity.Property(h => h.PreviousPrice).HasColumnName("previous_price").HasPrecision(18, 2);
            entity.Property(h => h.NewPrice).HasColumnName("new_price").HasPrecision(18, 2);
            entity.Property(h => h.ChangedAtUtc).HasColumnName("changed_at_utc").HasColumnType("timestamp with time zone");
        });

        modelBuilder.Entity<ListingModerationChangeEntity>(entity =>
        {
            entity.ToTable("listing_moderation_changes");
            entity.HasKey(h => h.Id);
            entity.Property(h => h.Id).HasColumnName("id");
            entity.Property(h => h.ListingId).HasColumnName("listing_id");
            entity.Property(h => h.ActorUserId).HasColumnName("actor_user_id");
            entity.Property(h => h.PreviousStatus).HasColumnName("previous_status").HasConversion<string>().HasMaxLength(25);
            entity.Property(h => h.NewStatus).HasColumnName("new_status").HasConversion<string>().HasMaxLength(25);
            entity.Property(h => h.ListingVersion).HasColumnName("listing_version");
            entity.Property(h => h.Reason).HasColumnName("reason").HasMaxLength(1000);
            entity.Property(h => h.Notes).HasColumnName("notes").HasMaxLength(2000);
            entity.Property(h => h.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone");
        });

        modelBuilder.Entity<ListingFavouriteEntity>(entity =>
        {
            entity.ToTable("listing_favourites");
            entity.HasKey(f => new { f.UserId, f.ListingId });
            entity.Property(f => f.UserId).HasColumnName("user_id");
            entity.Property(f => f.ListingId).HasColumnName("listing_id");
            entity.Property(f => f.CreatedAtUtc).HasColumnName("created_at_utc").HasColumnType("timestamp with time zone");
            entity.HasOne<MarketplaceListingEntity>().WithMany().HasForeignKey(f => f.ListingId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<UserEntity>().WithMany().HasForeignKey(f => f.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ListingEnquiryEntity>(entity =>
        {
            entity.ToTable("listing_enquiries");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.ListingId).HasColumnName("listing_id").IsRequired();
            entity.Property(e => e.BuyerUserId).HasColumnName("buyer_user_id").IsRequired();
            entity.Property(e => e.OfferedPriceTotal).HasColumnName("offered_price_total").HasPrecision(18, 2);
            entity.Property(e => e.Message).HasColumnName("message").HasMaxLength(2000).IsRequired();
            entity.Property(e => e.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(50).IsRequired();
            entity.Property(e => e.ShareContact).HasColumnName("share_contact");
            entity.Property(e => e.SubmittedAtUtc).HasColumnName("submitted_at_utc").HasColumnType("timestamp with time zone").IsRequired();
            entity.Property(e => e.UpdatedAtUtc).HasColumnName("updated_at_utc").HasColumnType("timestamp with time zone");
            entity.HasOne<MarketplaceListingEntity>().WithMany().HasForeignKey(e => e.ListingId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<UserEntity>().WithMany().HasForeignKey(e => e.BuyerUserId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

public sealed class DatabaseHealthService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly bool _isConfigured;

    public DatabaseHealthService(IServiceProvider serviceProvider, bool isConfigured)
    {
        _serviceProvider = serviceProvider;
        _isConfigured = isConfigured;
    }

    public async Task<DatabaseStatusSnapshot> CheckStatusAsync(CancellationToken cancellationToken)
    {
        if (!_isConfigured)
        {
            return new DatabaseStatusSnapshot("NotConfigured", false, "No PostgreSQL connection string configured.");
        }

        try
        {
            using var scope = _serviceProvider.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<GreenartDbContext>();
            var canConnect = await dbContext.Database.CanConnectAsync(cancellationToken);
            return canConnect
                ? new DatabaseStatusSnapshot("Connected", true, null)
                : new DatabaseStatusSnapshot("Unavailable", false, "PostgreSQL connection check returned false.");
        }
        catch (Exception ex)
        {
            return new DatabaseStatusSnapshot("Unavailable", false, ex.GetType().Name);
        }
    }
}

public sealed record DatabaseStatusSnapshot(string Status, bool Connected, string? Detail);
