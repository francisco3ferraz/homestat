-- The version of the Firmware Release a Device said it runs in its latest announce; null when it didn't say.
alter table devices add column firmware text;
