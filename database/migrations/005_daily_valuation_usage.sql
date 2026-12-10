BEGIN;

CREATE TABLE IF NOT EXISTS public.valuation_usage_settings (
    id integer PRIMARY KEY CHECK (id = 1),
    free_allowance integer NOT NULL CHECK (free_allowance BETWEEN 0 AND 30),
    paid_allowance integer NOT NULL CHECK (paid_allowance BETWEEN 0 AND 100),
    daily_paid_cap integer NOT NULL CHECK (daily_paid_cap BETWEEN 0 AND 100),
    enabled boolean NOT NULL DEFAULT false,
    android_product varchar(120),
    ios_product varchar(120),
    revision integer NOT NULL DEFAULT 1 CHECK (revision > 0)
);

INSERT INTO public.valuation_usage_settings (id, free_allowance, paid_allowance, daily_paid_cap)
VALUES (1, 3, 0, 0) ON CONFLICT (id) DO NOTHING;

CREATE TABLE IF NOT EXISTS public.valuation_usage_requests (
    user_id uuid NOT NULL REFERENCES public.users (id),
    request_id uuid NOT NULL,
    usage_date date NOT NULL,
    fingerprint varchar(64) NOT NULL,
    state varchar(12) NOT NULL CHECK (state IN ('Reserved', 'Consumed', 'Released', 'Denied')),
    paid boolean NOT NULL,
    lease_id uuid NOT NULL,
    lease_until timestamptz NOT NULL,
    snapshot_id uuid REFERENCES public.valuation_snapshots (valuation_id) ON DELETE SET NULL,
    created_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL,
    PRIMARY KEY (user_id, request_id)
);
CREATE INDEX IF NOT EXISTS valuation_usage_today_idx ON public.valuation_usage_requests (usage_date, user_id, state);

CREATE TABLE IF NOT EXISTS public.valuation_day_passes (
    id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES public.users (id),
    provider varchar(12) NOT NULL CHECK (provider IN ('android', 'ios')),
    product varchar(120) NOT NULL,
    reference varchar(160) NOT NULL,
    protected_reference text NOT NULL,
    needs_finish boolean NOT NULL DEFAULT false,
    state varchar(12) NOT NULL CHECK (state IN ('Pending', 'Verified', 'Failed', 'Refunded', 'Revoked')),
    allowance integer NOT NULL CHECK (allowance BETWEEN 0 AND 100),
    amount_minor bigint CHECK (amount_minor >= 0),
    currency varchar(3),
    purchased_at timestamptz NOT NULL,
    expires_at timestamptz NOT NULL,
    updated_at timestamptz NOT NULL,
    UNIQUE (provider, reference)
);
CREATE INDEX IF NOT EXISTS valuation_day_pass_user_idx ON public.valuation_day_passes (user_id, expires_at, state);

CREATE TABLE IF NOT EXISTS public.valuation_checkout_holds (
    user_id uuid PRIMARY KEY REFERENCES public.users (id),
    hold_id uuid NOT NULL,
    provider varchar(12) NOT NULL CHECK (provider IN ('android', 'ios')),
    product varchar(120) NOT NULL,
    expires_at timestamptz NOT NULL
);

CREATE TABLE IF NOT EXISTS public.valuation_usage_audit (
    id uuid PRIMARY KEY,
    actor_id uuid NOT NULL REFERENCES public.users (id),
    action varchar(50) NOT NULL,
    detail varchar(500) NOT NULL,
    created_at timestamptz NOT NULL
);

REVOKE ALL ON TABLE public.valuation_usage_settings, public.valuation_usage_requests,
    public.valuation_day_passes, public.valuation_checkout_holds, public.valuation_usage_audit FROM PUBLIC;
COMMIT;
