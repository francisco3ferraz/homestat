-- The names an Alert's Notifications use, taken when it fires: its Room or Device may be deleted, or renamed, before it
-- resolves, and the Resolved Notification should name what the Fired one did.
alter table alerts
    add column room_name text,
    add column device_name text,
    add column metric_name text,
    add column unit text;

-- Who an Alert notifies, fixed when it fires so the people told it started are the people told it ended, whatever
-- happens to Subscriptions in between. A deleted Person is told nothing more.
create table alert_recipients (
    alert_id uuid not null references alerts (id) on delete cascade,
    person_id uuid not null references persons (id) on delete cascade,
    primary key (alert_id, person_id)
);

-- The Alert a Notification is about; null for one that isn't, such as a test Notification.
alter table notifications add column alert_id uuid references alerts (id) on delete set null;

create index notifications_by_alert on notifications (alert_id, queued_at desc) where alert_id is not null;
