BEGIN;
ALTER TABLE public.users ADD COLUMN IF NOT EXISTS recovery_attempts integer NOT NULL DEFAULT 0
    CHECK (recovery_attempts BETWEEN 0 AND 5);
ALTER TABLE public.users ADD COLUMN IF NOT EXISTS recovery_requested_at timestamptz;
COMMIT;
