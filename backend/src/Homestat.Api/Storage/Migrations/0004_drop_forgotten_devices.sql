-- Forgetting a Device deletes its retained announce from the broker, so there is
-- no replay to ignore and no need to remember which Devices were forgotten.
drop table forgotten_devices;
