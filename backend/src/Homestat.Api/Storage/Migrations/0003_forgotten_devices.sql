-- The broker keeps a forgotten Device's last announce and replays it whenever the
-- backend subscribes. Remembering which Devices were forgotten lets ingestion ignore
-- that replay, so only the Device announcing again brings it back.
create table forgotten_devices (
    id text primary key
);
