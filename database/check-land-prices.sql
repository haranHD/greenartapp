-- Read-only. Archive observations and app-generated valuations are separate.
SELECT
    (SELECT count(*) FROM public.land_price_records) AS archive_rows,
    (SELECT count(*) FROM public.land_price_records
      WHERE normalized_rate_per_cent > 0 AND is_synthetic IS FALSE) AS non_synthetic_rates,
    (SELECT count(*) FROM public.valuation_usage_requests) AS allowance_requests,
    (SELECT count(*) FROM public.valuation_research_attempts) AS research_attempts,
    (SELECT count(*) FROM public.valuation_cache WHERE response_json IS NOT NULL) AS cached_results,
    (SELECT count(*) FROM public.valuation_snapshots) AS saved_snapshots,
    (SELECT count(*) FROM public.valuation_category_history) AS available_prices,
    to_regclass('public.premium_subscriptions') IS NOT NULL AS subscription_table_present,
    to_regclass('public.user_memberships') IS NOT NULL AS membership_table_present;
