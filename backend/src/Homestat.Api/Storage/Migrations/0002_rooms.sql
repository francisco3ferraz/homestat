create table rooms (
    id uuid primary key default gen_random_uuid(),
    name text not null
);

-- Room names are compared the way a person reads them, so "Kitchen" and "kitchen" are one Room.
create unique index rooms_name_key on rooms (lower(name));

-- Deleting a Room turns its Devices back into Unassigned Devices rather than losing them.
alter table devices add column room_id uuid references rooms (id) on delete set null;

-- A Device announces its own name; it may also be given a friendly name on the dashboard, which later announces leave alone.
alter table devices rename column name to announced_name;
alter table devices add column friendly_name text;
