-- Split Readings into chunks by the backend's receive time rather than the Device's clock. Retention drops whole
-- chunks, and the hourly aggregate can only bucket by this column: a Device with a wrong clock would otherwise have
-- its Readings dropped at once or kept forever, and late Readings would land in hours already aggregated.
alter table readings rename to readings_by_time;

create table readings (
    device_id text not null,
    metric text not null,
    time timestamptz not null,
    received_at timestamptz not null,
    numeric_value double precision,
    boolean_value boolean,
    held boolean not null default false,
    check ((numeric_value is null) <> (boolean_value is null))
);

select create_hypertable('readings', by_range('received_at', interval '1 day'));

insert into readings (device_id, metric, time, received_at, numeric_value, boolean_value, held)
select device_id, metric, time, received_at, numeric_value, boolean_value, held from readings_by_time;

drop table readings_by_time;

create index readings_latest on readings (device_id, metric, received_at desc, time desc);
create index readings_history on readings (device_id, metric, time);

-- Hourly min, avg and max of each Metric of each Device, kept after the raw Readings are dropped. A boolean Metric
-- counts yes as 1 and no as 0, so its avg is the share of Readings that were yes. Held Readings are never shown.
-- Real-time aggregation adds the hours not yet materialized from the raw Readings.
create materialized view readings_hourly
with (timescaledb.continuous, timescaledb.materialized_only = false) as
select
    device_id,
    metric,
    time_bucket(interval '1 hour', received_at) as hour,
    min(coalesce(numeric_value, boolean_value::int)) as min,
    avg(coalesce(numeric_value, boolean_value::int)) as avg,
    max(coalesce(numeric_value, boolean_value::int)) as max
from readings
where not held
group by device_id, metric, hour
with no data;
