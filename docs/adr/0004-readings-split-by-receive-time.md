# Readings are split by the backend's receive time

The Readings hypertable is split into chunks by `received_at`, the backend's clock, not `time`, the Device's. Retention drops whole chunks, so splitting by a Device's clock would let a Device with a wrong clock have its Readings dropped at once or kept forever. And TimescaleDB buckets a continuous aggregate only by the split column, so with `time` a late or misdated Reading would land in an hour that is already summarized. `received_at` only moves forward, so neither can happen.

The backend, not TimescaleDB's job scheduler, summarizes and drops Readings, every hour on its own clock. The tests' controllable clock then drives retention like everything else.

## Consequences

- Raw history (ranges up to 24 hours) is charted by the Device's clock; hourly summaries are by the hour the backend received the Readings. For a Device with a correct clock these agree.
- A range older than 30 days is always served from hourly summaries, even a short one.
