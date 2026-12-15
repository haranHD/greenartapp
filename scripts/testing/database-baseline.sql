-- Minimal pre-migration schema for isolated tests. This schema contains synthetic data only.
CREATE EXTENSION postgis;
CREATE TABLE public.users (
    id uuid PRIMARY KEY,
    email varchar(256) NOT NULL UNIQUE,
    full_name varchar(150) NOT NULL,
    phone_number varchar(25),
    google_subject_id varchar(255) NOT NULL UNIQUE,
    avatar_url varchar(1000),
    role varchar(50) NOT NULL,
    account_status varchar(50) NOT NULL,
    is_seller_verified boolean NOT NULL,
    seller_type varchar(50) NOT NULL,
    created_at_utc timestamptz NOT NULL,
    last_login_at_utc timestamptz,
    is_email_verified boolean NOT NULL DEFAULT false,
    otp_expires_at_utc timestamptz,
    otp_hash varchar(256),
    password_hash varchar(256),
    password_salt varchar(128)
);
INSERT INTO public.users (id,email,full_name,google_subject_id,role,account_status,is_seller_verified,seller_type,created_at_utc)
VALUES ('3bbcdae8-4558-4f44-ab52-8c426b4d6827','migration-baseline@example.invalid','Migration sentinel',
        'migration-baseline','Customer','Active',false,'Individual',now());

-- Existing property keys referenced by the GPS evidence migration.
CREATE TABLE marketplace_listings (id uuid PRIMARY KEY);
CREATE TABLE listing_media (id uuid PRIMARY KEY, listing_id uuid REFERENCES marketplace_listings);
CREATE TABLE seller_applications (id uuid PRIMARY KEY);
