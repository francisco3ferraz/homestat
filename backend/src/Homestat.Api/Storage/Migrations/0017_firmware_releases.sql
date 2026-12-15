-- A Firmware Release the Admin uploaded, its image kept whole so Devices can download it. One version is one Release.
create table firmware_releases (
    id uuid primary key default gen_random_uuid(),
    version text not null unique,
    sha256 text not null,
    image bytea not null,
    uploaded_at timestamptz not null
);
