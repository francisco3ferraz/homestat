-- When a Device went offline, so the Admins are told once it has stayed offline long enough, and whether they were:
-- only then are they told it came back.
alter table devices
    add column offline_since timestamptz,
    add column offline_notified boolean not null default false;

-- A Device already offline counts from now, so the Admins hear about it if it stays that way.
update devices set offline_since = now() where not online;

-- The Device a Notification is about, for one telling the Admins that it went offline or came back.
-- A Device's row is never deleted, even when it is forgotten.
alter table notifications add column device_id text references devices (id);

create index notifications_by_device on notifications (device_id, queued_at desc) where device_id is not null;
