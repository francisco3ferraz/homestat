-- A Rollout of a Firmware Release on its Test Device, started when the update command was sent. on_release_since is
-- when the Test Device last came online running the Release, null while it isn't: the Rollout passes once that has
-- lasted long enough, so a drop offline starts the wait again.
create table rollouts (
    id bigint generated always as identity primary key,
    release_id uuid not null references firmware_releases (id),
    test_device_id text not null references devices (id),
    started_at timestamptz not null,
    on_release_since timestamptz,
    passed_at timestamptz
);

-- Only one Rollout runs at a time.
create unique index rollouts_one_in_progress on rollouts ((true)) where passed_at is null;

-- The one-time token in an update command's URL: one download of one Release, by one Device, before it expires.
create table download_tokens (
    token text primary key,
    device_id text not null,
    release_id uuid not null references firmware_releases (id),
    expires_at timestamptz not null
);
