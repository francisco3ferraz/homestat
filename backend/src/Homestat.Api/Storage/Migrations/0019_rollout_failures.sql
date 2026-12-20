-- A Rollout fails when its Test Device comes back on another version (went_back_to), or when it hasn't passed the fail
-- duration after fail_wait_since (went_back_to null). fail_wait_since is when the update command was sent, or when the
-- backend last started if later: it heard nothing while it was down, so that time doesn't count.
alter table rollouts
    add column failed_at timestamptz,
    add column went_back_to text,
    add column fail_wait_since timestamptz;
update rollouts set fail_wait_since = started_at;
alter table rollouts alter column fail_wait_since set not null;

drop index rollouts_one_in_progress;
create unique index rollouts_one_in_progress on rollouts ((true)) where passed_at is null and failed_at is null;
