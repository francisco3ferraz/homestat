create extension if not exists timescaledb;

-- One row per Reading: a numeric Metric fills value, a boolean one fills flag.
-- time is the Device's clock, received_at the backend's.
create table readings (
    device_id text not null,
    metric text not null,
    time timestamptz not null,
    received_at timestamptz not null,
    value double precision,
    flag boolean,
    check ((value is null) <> (flag is null))
);

select create_hypertable('readings', by_range('time'));

create index readings_latest on readings (device_id, metric, received_at desc, time desc);
