-- One shared definition per Metric key. The first Device to announce a key sets its unit, kind and
-- default name; display_name is the Admin's override of that name.
create table metrics (
    key text primary key,
    announced_name text not null,
    display_name text,
    unit text,
    kind text not null check (kind in ('numeric', 'boolean'))
);

-- Seed the catalog from what Devices have already announced, oldest Device first.
insert into metrics (key, announced_name, unit, kind)
select distinct on (m.key) m.key, m.name, m.unit, m.kind
from sensor_metrics m
join devices d on d.id = m.device_id
order by m.key, d.discovered_at, d.id
on conflict do nothing;

-- A Device announcing a Metric with a different unit or kind than its definition. Its Readings for
-- that Metric are held until the conflict is resolved.
create table metric_conflicts (
    device_id text not null references devices (id) on delete cascade,
    metric text not null references metrics (key),
    unit text,
    kind text not null check (kind in ('numeric', 'boolean')),
    raised_at timestamptz not null,
    primary key (device_id, metric)
);

-- A Device's unit the Admin has accepted as meaning the Metric's own, so announcing it again raises no conflict.
create table accepted_units (
    device_id text not null references devices (id) on delete cascade,
    metric text not null references metrics (key),
    unit text not null,
    primary key (device_id, metric)
);

-- Held Readings are kept but never shown or evaluated.
alter table readings add column held boolean not null default false;
