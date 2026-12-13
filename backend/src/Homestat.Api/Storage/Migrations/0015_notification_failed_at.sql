-- When a Notification failed for good, so the System status can count the recent failures. Failures from before this
-- column are dated by when they were queued, usually minutes before they failed.
alter table notifications add column failed_at timestamptz;
update notifications set failed_at = queued_at where status = 'failed';
