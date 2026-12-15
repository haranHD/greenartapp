BEGIN;
CREATE TABLE gps_evidence (
    id uuid NOT NULL PRIMARY KEY,
    listing_id uuid NOT NULL REFERENCES marketplace_listings(id),
    seller_id uuid NOT NULL REFERENCES users(id),
    media_id uuid UNIQUE REFERENCES listing_media(id) ON DELETE SET NULL,
    latitude double precision NOT NULL CHECK(latitude BETWEEN -90 AND 90),
    longitude double precision NOT NULL CHECK(longitude BETWEEN -180 AND 180),
    accuracy double precision NOT NULL CHECK(accuracy > 0),
    selected_latitude double precision NOT NULL,
    selected_longitude double precision NOT NULL,
    distance double precision NOT NULL,
    mismatch boolean NOT NULL,
    mocked boolean,
    captured_at timestamptz NOT NULL,
    reading_at timestamptz NOT NULL,
    received_at timestamptz NOT NULL,
    offset_minutes integer NOT NULL,
    hash text NOT NULL,
    quality text NOT NULL,
    address text,
    locality text,
    district text,
    state text,
    original bytea NOT NULL,
    watermarked bytea NOT NULL
);
CREATE TABLE gps_review (
    id uuid NOT NULL PRIMARY KEY,
    evidence_id uuid NOT NULL REFERENCES gps_evidence(id),
    reviewer_id uuid NOT NULL REFERENCES users(id),
    reviewed_at timestamptz NOT NULL,
    status text NOT NULL CHECK(status IN ('Accepted','Replacement','Flagged','Rejected')),
    comments text
);
CREATE UNIQUE INDEX gps_unique_photo ON gps_evidence(listing_id,hash) WHERE media_id IS NOT NULL;
CREATE INDEX gps_history ON gps_review(evidence_id,reviewed_at);
ALTER TABLE gps_evidence ENABLE ROW LEVEL SECURITY;
ALTER TABLE gps_review ENABLE ROW LEVEL SECURITY;
REVOKE ALL ON gps_evidence, gps_review FROM PUBLIC;
COMMIT;
