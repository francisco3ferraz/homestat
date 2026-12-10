-- A Device row exists from the first message seen from it; it is discovered
-- (and listed) only once it has announced.
create table devices (
    id text primary key,
    name text,
    discovered_at timestamptz,
    online boolean not null default false,
    last_seen_at timestamptz
);

create table sensors (
    device_id text not null references devices (id) on delete cascade,
    key text not null,
    position integer not null,
    primary key (device_id, key)
);

create table sensor_metrics (
    device_id text not null,
    sensor_key text not null,
    key text not null,
    position integer not null,
    name text not null,
    unit text,
    kind text not null check (kind in ('numeric', 'boolean')),
    interval_seconds integer not null,
    primary key (device_id, key),
    foreign key (device_id, sensor_key) references sensors (device_id, key) on delete cascade
);
