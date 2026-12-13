-- Each device subscribes to one pending application version at a time.
CREATE TABLE IF NOT EXISTS public.seller_push (
    token varchar(256) PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES public.users(id) ON DELETE CASCADE,
    application_id uuid NOT NULL REFERENCES public.seller_applications(id) ON DELETE CASCADE,
    version integer NOT NULL,
    expires_at timestamptz NOT NULL DEFAULT now() + interval '90 days',
    next_attempt timestamptz NOT NULL DEFAULT now(),
    attempts integer NOT NULL DEFAULT 0,
    ticket text,
    lease uuid
);
CREATE INDEX IF NOT EXISTS seller_push_due ON public.seller_push(next_attempt, application_id);
ALTER TABLE public.seller_push ENABLE ROW LEVEL SECURITY;
