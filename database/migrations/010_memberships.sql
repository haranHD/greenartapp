BEGIN;
CREATE TABLE public.membership_plans (
    tier text PRIMARY KEY CHECK (tier IN ('Free','Premium')),
    model text NOT NULL CHECK (model IN ('Standard','Undecided','Recurring','Lifetime')),
    updated_at timestamptz NOT NULL DEFAULT now()
);
INSERT INTO public.membership_plans(tier,model) VALUES ('Free','Standard'),('Premium','Undecided');

-- One current assignment per account. Store receipts remain in the existing protected ledger.
CREATE TABLE public.user_memberships (
    user_id uuid PRIMARY KEY REFERENCES public.users(id) ON DELETE CASCADE,
    tier text NOT NULL DEFAULT 'Free' REFERENCES public.membership_plans,
    status text NOT NULL DEFAULT 'Active' CHECK (status IN ('Active','Expired','Revoked')),
    activated_at timestamptz NOT NULL,
    expires_at timestamptz,
    source text NOT NULL DEFAULT 'Registration' CHECK (source IN ('Registration','Migration','Development','Provider')),
    updated_at timestamptz NOT NULL DEFAULT now(),
    CHECK (expires_at IS NULL OR expires_at >= activated_at),
    CHECK (tier = 'Free' OR source IN ('Development','Provider'))
);
CREATE INDEX membership_expiries ON public.user_memberships(tier,status,expires_at);
CREATE TABLE public.membership_history (
    id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
    user_id uuid REFERENCES public.users(id) ON DELETE CASCADE,
    actor_id uuid REFERENCES public.users(id) ON DELETE SET NULL,
    action text NOT NULL, source text NOT NULL, detail text NOT NULL,
    recorded_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX membership_events ON public.membership_history(user_id,recorded_at DESC);

-- Serialize the one-time backfill with registration.
LOCK TABLE public.users IN SHARE ROW EXCLUSIVE MODE;
INSERT INTO public.user_memberships(user_id,activated_at,source)
SELECT id, created_at_utc, 'Migration' FROM public.users;
INSERT INTO public.membership_history(user_id,action,source,detail)
SELECT id,'Free','Migration','Default Free membership' FROM public.users;
CREATE FUNCTION public.default_free_membership() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    INSERT INTO public.user_memberships(user_id,activated_at) VALUES (NEW.id,NEW.created_at_utc);
    INSERT INTO public.membership_history(user_id,action,source,detail)
        VALUES (NEW.id,'Free','Registration','Default Free membership');
    RETURN NEW;
END $$;
CREATE TRIGGER register_free_membership AFTER INSERT ON public.users
FOR EACH ROW EXECUTE FUNCTION public.default_free_membership();

-- Use the established limits and broker switch as the only permission configuration.
ALTER TABLE public.valuation_usage_settings ADD COLUMN extra_searches_enabled boolean NOT NULL DEFAULT true;
CREATE VIEW public.plan_feature_permissions WITH (security_invoker=true) AS
SELECT tier, free_allowance + CASE WHEN tier='Premium' AND extra_searches_enabled
    THEN premium_additional_allowance ELSE 0 END AS daily_limit,
    tier='Premium' AND broker_cards_enabled AS broker_card
FROM public.membership_plans CROSS JOIN public.valuation_usage_settings WHERE id=1;

ALTER TABLE public.membership_plans ENABLE ROW LEVEL SECURITY;
ALTER TABLE public.user_memberships ENABLE ROW LEVEL SECURITY;
ALTER TABLE public.membership_history ENABLE ROW LEVEL SECURITY;
REVOKE ALL ON public.membership_plans,public.user_memberships,public.membership_history,public.plan_feature_permissions FROM PUBLIC;
COMMIT;
