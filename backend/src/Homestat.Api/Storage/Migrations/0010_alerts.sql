-- One row per Alert that is Pending, Firing or Resolved; a cancelled Alert is deleted, since nobody heard about it.
-- The log outlives rules, Rooms and Devices, so it keeps their IDs without foreign keys and copies the rule's
-- Metric and condition as they were when the Alert started.
create table alerts (
    id uuid primary key default gen_random_uuid(),
    rule_id uuid not null,
    device_id text not null,
    -- The Device's Room when the Alert started; null for an Unassigned Device.
    room_id uuid,
    metric text not null,
    operator text not null,
    threshold double precision,
    min double precision,
    max double precision,
    status text not null check (status in ('pending', 'firing', 'resolved')),
    -- The Reading that made it Pending, then the one that fired it.
    numeric_value double precision,
    boolean_value boolean,
    started_at timestamptz not null,
    fired_at timestamptz,
    resolved_at timestamptz,
    resolve_reason text,
    -- While Firing: since when the condition hasn't held, and when the last reminder went out.
    clear_since timestamptz,
    reminded_at timestamptz,
    check ((numeric_value is null) <> (boolean_value is null)),
    check ((status = 'resolved') = (resolved_at is not null))
);

create unique index alerts_open on alerts (rule_id, device_id) where status <> 'resolved';
create index alerts_resolved on alerts (resolved_at desc) where status = 'resolved';
