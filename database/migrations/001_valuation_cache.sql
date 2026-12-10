BEGIN;

CREATE TABLE IF NOT EXISTS public.valuation_cache (
    location_key text PRIMARY KEY,
    valuation_id uuid UNIQUE,
    latitude double precision NOT NULL CHECK (latitude BETWEEN -90 AND 90),
    longitude double precision NOT NULL CHECK (longitude BETWEEN -180 AND 180),
    research_provider text,
    model text,
    methodology_version text,
    created_utc timestamptz,
    expires_utc timestamptz,
    response_json jsonb,
    retry_after_utc timestamptz,
    CONSTRAINT valuation_cache_snapshot CHECK (
        (response_json IS NULL AND valuation_id IS NULL AND created_utc IS NULL AND expires_utc IS NULL)
        OR (response_json IS NOT NULL AND valuation_id IS NOT NULL AND created_utc IS NOT NULL
            AND expires_utc IS NOT NULL AND expires_utc > created_utc
            AND research_provider IS NOT NULL AND methodology_version IS NOT NULL)
    )
);

REVOKE ALL ON TABLE public.valuation_cache FROM PUBLIC;

COMMIT;
