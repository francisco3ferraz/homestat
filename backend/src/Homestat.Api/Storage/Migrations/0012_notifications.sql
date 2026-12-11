-- The durable delivery queue and the Notification log in one: a row is queued, retried, then sent or failed.
-- It outlives its Person, so it keeps their name.
create table notifications (
    id uuid primary key default gen_random_uuid(),
    person_id uuid references persons (id) on delete set null,
    person_name text not null,
    subject text not null,
    text text not null,
    status text not null check (status in ('queued', 'retrying', 'sent', 'failed')),
    attempts integer not null default 0,
    last_error text,
    queued_at timestamptz not null,
    next_attempt_at timestamptz,
    sent_at timestamptz,
    check ((status in ('queued', 'retrying')) = (next_attempt_at is not null))
);

create index notifications_due on notifications (next_attempt_at, queued_at) where status in ('queued', 'retrying');
create index notifications_log on notifications (queued_at desc);
