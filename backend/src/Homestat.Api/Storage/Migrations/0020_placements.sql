-- Which Room each Device was in and when, so a Reading counts for the Room its Device was in when it was received.
-- ended_at is null while the Device is still there. Times are the backend's, like a Reading's received_at.
create table placements (
    device_id text not null references devices (id),
    room_id uuid not null references rooms (id) on delete cascade,
    started_at timestamptz not null,
    ended_at timestamptz
);

create unique index placements_one_open_per_device on placements (device_id) where ended_at is null;
create index placements_by_room on placements (room_id);

-- Where a Device was before now isn't known, so the Readings it already has count for the Room it is in.
insert into placements (device_id, room_id, started_at)
select id, room_id, '-infinity' from devices where room_id is not null;
