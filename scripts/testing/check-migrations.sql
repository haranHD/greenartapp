DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM public.users WHERE email='migration-baseline@example.invalid' AND recovery_attempts=0) THEN
        RAISE EXCEPTION 'Existing account was not preserved';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM public.valuation_usage_settings WHERE id=1 AND free_allowance=3
          AND premium_additional_allowance=5 AND NOT enabled AND NOT premium_enabled AND NOT premium_checkout_enabled AND NOT broker_cards_enabled) THEN
        RAISE EXCEPTION 'Unsafe initial monetization settings';
    END IF;
    IF (SELECT count(*) FROM pg_class WHERE oid IN ('public.premium_subscriptions'::regclass,
        'public.premium_subscription_events'::regclass, 'public.premium_subscription_orders'::regclass, 'public.premium_broker_profiles'::regclass) AND relrowsecurity) <> 4 THEN
        RAISE EXCEPTION 'Premium tables must have row-level security';
    END IF;
END $$;
