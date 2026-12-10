BEGIN;

CREATE TABLE IF NOT EXISTS public.app_version_policies (
    platform varchar(7) PRIMARY KEY CHECK (platform IN ('android', 'ios')),
    latest_version varchar(24) NOT NULL,
    latest_build varchar(32) NOT NULL,
    minimum_build varchar(32) NOT NULL,
    title varchar(120) NOT NULL,
    description varchar(1000) NOT NULL,
    release_notes varchar(4000) NOT NULL,
    mode varchar(9) NOT NULL CHECK (mode IN ('optional', 'mandatory')),
    store_url varchar(400) NOT NULL,
    enabled boolean NOT NULL DEFAULT false,
    effective_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL,
    updated_by_id uuid NOT NULL REFERENCES public.users (id),
    revision integer NOT NULL CHECK (revision > 0)
);

REVOKE ALL ON TABLE public.app_version_policies FROM PUBLIC;

COMMIT;
