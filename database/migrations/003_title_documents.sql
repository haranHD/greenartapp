BEGIN;

CREATE TABLE IF NOT EXISTS public.title_vault_documents (
    id uuid PRIMARY KEY,
    user_id uuid NOT NULL REFERENCES public.users (id),
    file_name varchar(180) NOT NULL,
    document_type varchar(40) NOT NULL,
    content bytea NOT NULL CHECK (octet_length(content) BETWEEN 1 AND 8388608),
    file_size_bytes integer NOT NULL CHECK (file_size_bytes = octet_length(content)),
    file_checksum_sha256 char(64) NOT NULL,
    status varchar(16) NOT NULL CHECK (status IN ('Pending', 'Verified', 'Rejected')),
    survey_number varchar(100),
    locality varchar(150),
    district varchar(100),
    review_notes varchar(1000),
    reviewed_by_id uuid REFERENCES public.users (id),
    submitted_at timestamptz NOT NULL,
    reviewed_at timestamptz,
    CONSTRAINT title_vault_document_review CHECK (
        (status = 'Pending' AND reviewed_by_id IS NULL AND reviewed_at IS NULL)
        OR (status <> 'Pending' AND reviewed_by_id IS NOT NULL AND reviewed_at IS NOT NULL)
    )
);

CREATE INDEX IF NOT EXISTS ix_title_vault_documents_user_submitted
    ON public.title_vault_documents (user_id, submitted_at DESC);
CREATE INDEX IF NOT EXISTS ix_title_vault_documents_review_queue
    ON public.title_vault_documents (status, submitted_at DESC);

REVOKE ALL ON TABLE public.title_vault_documents FROM PUBLIC;

COMMIT;
