-- An Alert Rule is a Device Rule when device_id is set, otherwise a Room Rule covering every Room
-- (all_rooms) or the Rooms listed in alert_rule_rooms.
create table alert_rules (
    id uuid primary key default gen_random_uuid(),
    metric text not null references metrics (key),
    device_id text references devices (id),
    all_rooms boolean not null default false,
    operator text not null check (operator in ('greater-than', 'at-least', 'less-than', 'at-most', 'outside', 'is-yes', 'is-no')),
    threshold double precision,
    min double precision,
    max double precision,
    sustain_seconds integer not null check (sustain_seconds >= 0),
    reminder_seconds integer check (reminder_seconds > 0),
    enabled boolean not null default true,
    created_at timestamptz not null default now(),
    check (device_id is null or not all_rooms)
);

-- Deleting a Room takes it out of the rules that cover it; a rule left with no Rooms covers nothing.
create table alert_rule_rooms (
    rule_id uuid not null references alert_rules (id) on delete cascade,
    room_id uuid not null references rooms (id) on delete cascade,
    primary key (rule_id, room_id)
);
