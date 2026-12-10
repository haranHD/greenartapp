BEGIN;

CREATE TABLE IF NOT EXISTS public.valuation_snapshots (
    valuation_id uuid PRIMARY KEY,
    location_key text NOT NULL REFERENCES public.valuation_cache(location_key) DEFERRABLE INITIALLY DEFERRED,
    latitude double precision NOT NULL CHECK (latitude BETWEEN -90 AND 90),
    longitude double precision NOT NULL CHECK (longitude BETWEEN -180 AND 180),
    research_provider text NOT NULL,
    model text,
    methodology_version text NOT NULL,
    created_utc timestamptz NOT NULL,
    expires_utc timestamptz NOT NULL,
    next_refresh_utc timestamptz NOT NULL,
    response_json jsonb NOT NULL,
    provenance_json jsonb,
    UNIQUE (location_key, valuation_id)
);
CREATE INDEX IF NOT EXISTS valuation_snapshots_location_date
    ON public.valuation_snapshots (location_key, created_utc DESC);

ALTER TABLE public.valuation_cache
    ADD COLUMN IF NOT EXISTS next_refresh_utc timestamptz,
    ADD COLUMN IF NOT EXISTS cache_hits bigint NOT NULL DEFAULT 0;
CREATE INDEX IF NOT EXISTS valuation_cache_due
    ON public.valuation_cache (next_refresh_utc) WHERE valuation_id IS NOT NULL;

-- Preserve the original financial data, identifier, timestamps and provenance availability.
INSERT INTO public.valuation_snapshots
    (valuation_id, location_key, latitude, longitude, research_provider, model, methodology_version,
     created_utc, expires_utc, next_refresh_utc, response_json)
SELECT valuation_id, location_key, latitude, longitude, research_provider, model, methodology_version,
       created_utc, expires_utc, created_utc + interval '30 days', response_json
FROM public.valuation_cache WHERE valuation_id IS NOT NULL AND response_json IS NOT NULL
ON CONFLICT (valuation_id) DO NOTHING;

UPDATE public.valuation_cache SET next_refresh_utc = created_utc + interval '30 days'
WHERE valuation_id IS NOT NULL AND next_refresh_utc IS NULL;

ALTER TABLE public.valuation_cache DROP CONSTRAINT IF EXISTS valuation_cache_snapshot;
ALTER TABLE public.valuation_cache ADD CONSTRAINT valuation_cache_snapshot CHECK (
    (valuation_id IS NULL AND response_json IS NULL AND created_utc IS NULL AND expires_utc IS NULL)
    OR (valuation_id IS NOT NULL AND created_utc IS NOT NULL AND expires_utc > created_utc
        AND research_provider IS NOT NULL AND methodology_version IS NOT NULL)
);
ALTER TABLE public.valuation_cache DROP CONSTRAINT IF EXISTS valuation_cache_snapshot_reference;
ALTER TABLE public.valuation_cache ADD CONSTRAINT valuation_cache_snapshot_reference
    FOREIGN KEY (location_key, valuation_id) REFERENCES public.valuation_snapshots(location_key, valuation_id);

-- The snapshot is now the single copy of each response.
UPDATE public.valuation_cache SET response_json = NULL WHERE valuation_id IS NOT NULL AND response_json IS NOT NULL;

CREATE TABLE IF NOT EXISTS public.valuation_research_attempts (
    id uuid PRIMARY KEY,
    location_key text NOT NULL,
    due_utc timestamptz,
    started_utc timestamptz NOT NULL,
    finished_utc timestamptz,
    status text NOT NULL,
    reserved_cost_usd numeric NOT NULL DEFAULT 0,
    estimated_cost_usd numeric,
    ai_calls integer NOT NULL DEFAULT 0,
    input_tokens integer,
    output_tokens integer,
    tavily_calls integer NOT NULL DEFAULT 0,
    UNIQUE (location_key, due_utc)
);
CREATE INDEX IF NOT EXISTS valuation_research_attempts_schedule
    ON public.valuation_research_attempts (started_utc) WHERE due_utc IS NOT NULL;

CREATE OR REPLACE VIEW public.valuation_category_history AS
SELECT s.valuation_id, s.location_key, s.latitude, s.longitude, s.research_provider, s.model,
       s.methodology_version, s.created_utc, s.expires_utc, s.next_refresh_utc,
       s.response_json->>'locality' AS locality, s.response_json->>'taluk' AS taluk,
       s.response_json->>'district' AS district, s.response_json->>'state' AS state,
       s.response_json->>'researchDate' AS research_date, c->>'category' AS category,
       (c->'central'->>'perCent')::numeric AS central_per_cent,
       (c->'low'->>'perCent')::numeric AS low_per_cent,
       (c->'high'->>'perCent')::numeric AS high_per_cent,
       (c->'central'->>'perSqFt')::numeric AS central_per_sq_ft,
       (c->'central'->>'perAcre')::numeric AS central_per_acre,
       c->>'reliability' AS confidence, c->>'evidenceType' AS evidence_type,
       c->>'localityScope' AS evidence_scope,
       (c->>'usableComparablesCount')::integer AS comparable_count,
       coalesce((SELECT jsonb_agg(source->>'attribution')
                 FROM jsonb_array_elements(s.provenance_json) AS source), '[]'::jsonb)::text AS attribution,
       'AiAssistedMarketEstimate'::text AS record_kind
FROM public.valuation_snapshots s
CROSS JOIN LATERAL jsonb_array_elements(s.response_json->'categories') AS c
WHERE c->>'status' = 'Available' AND (c->'central'->>'perCent')::numeric > 0;

CREATE OR REPLACE VIEW public.valuation_current_categories AS
SELECT DISTINCT ON (location_key, category) *
FROM public.valuation_category_history
ORDER BY location_key, category, created_utc DESC, valuation_id DESC;

REVOKE ALL ON public.valuation_snapshots, public.valuation_research_attempts,
    public.valuation_category_history, public.valuation_current_categories FROM PUBLIC;

COMMIT;
