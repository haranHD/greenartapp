BEGIN;
ALTER TABLE public.valuation_usage_settings
    ADD COLUMN IF NOT EXISTS premium_additional_allowance integer NOT NULL DEFAULT 5 CHECK (premium_additional_allowance BETWEEN 0 AND 30),
    ADD COLUMN IF NOT EXISTS premium_enabled boolean NOT NULL DEFAULT false,
    ADD COLUMN IF NOT EXISTS premium_checkout_enabled boolean NOT NULL DEFAULT false,
    ADD COLUMN IF NOT EXISTS broker_cards_enabled boolean NOT NULL DEFAULT false;

CREATE TABLE IF NOT EXISTS public.premium_subscriptions (
    reference text PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES public.users(id),
    product text NOT NULL,
    protected_token text NOT NULL,
    state text NOT NULL CHECK (state IN ('Pending','Active','Grace','Hold','Paused','Cancelled','Expired','Revoked','Superseded')),
    starts_at timestamptz,
    expires_at timestamptz,
    order_reference text,
    auto_renews boolean NOT NULL,
    superseded boolean NOT NULL DEFAULT false,
    replaces_reference text,
    updated_at timestamptz NOT NULL
);
CREATE INDEX IF NOT EXISTS premium_subscriptions_user_expiry
    ON public.premium_subscriptions (user_id, expires_at DESC);
CREATE INDEX IF NOT EXISTS premium_subscriptions_replacement
    ON public.premium_subscriptions (replaces_reference) WHERE replaces_reference IS NOT NULL;

CREATE TABLE IF NOT EXISTS public.premium_subscription_events (
    id uuid PRIMARY KEY,
    reference text NOT NULL REFERENCES public.premium_subscriptions(reference),
    state text NOT NULL,
    expires_at timestamptz,
    order_reference text,
    auto_renews boolean NOT NULL,
    recorded_at timestamptz NOT NULL
);
CREATE INDEX IF NOT EXISTS premium_subscription_events_reference
    ON public.premium_subscription_events(reference, recorded_at DESC);

CREATE TABLE IF NOT EXISTS public.premium_subscription_orders (
    order_reference text PRIMARY KEY,
    reference text NOT NULL REFERENCES public.premium_subscriptions(reference),
    state text NOT NULL CHECK (state IN ('PROCESSED','REFUNDED','PARTIALLY_REFUNDED','CANCELED')),
    amount_minor bigint,
    currency varchar(3),
    updated_at timestamptz NOT NULL
);
CREATE INDEX IF NOT EXISTS premium_subscription_orders_reference
    ON public.premium_subscription_orders(reference);

CREATE TABLE IF NOT EXISTS public.premium_broker_profiles (
    user_id uuid PRIMARY KEY REFERENCES public.users(id),
    broker_id uuid NOT NULL UNIQUE,
    broker_name varchar(120) NOT NULL,
    business_name varchar(150) NOT NULL,
    operating_location varchar(150) NOT NULL,
    business_description varchar(500),
    public_phone varchar(25),
    photo_url varchar(500),
    suspended boolean NOT NULL DEFAULT false,
    updated_at timestamptz NOT NULL
);
ALTER TABLE public.premium_subscriptions ENABLE ROW LEVEL SECURITY;
ALTER TABLE public.premium_subscription_events ENABLE ROW LEVEL SECURITY;
ALTER TABLE public.premium_subscription_orders ENABLE ROW LEVEL SECURITY;
ALTER TABLE public.premium_broker_profiles ENABLE ROW LEVEL SECURITY;
REVOKE ALL ON public.premium_subscriptions, public.premium_subscription_events, public.premium_subscription_orders, public.premium_broker_profiles FROM PUBLIC;
COMMIT;
