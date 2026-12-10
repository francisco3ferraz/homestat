# Coding standards

Judgement calls for review. Formatting, builds, lint and tests are enforced by `scripts/check.sh`, so they aren't repeated here.

## Comments

A comment says what the code can't: a non-obvious reason, a gotcha, a constraint from outside the code. Write it as a plain sentence a human reader understands without opening anything else.

Flag any comment that:

- restates what the code beside it already says
- points at an ADR, spec, ticket or other doc instead of saying the reason itself
- describes planned or future work rather than the code as it is

## Domain names

Code, tests, API fields and UI text use the terms in `GLOSSARY.md` (Device, Sensor, Metric, Reading, Unassigned Device…). Flag the terms it lists under _Avoid_.

## Backend tests

The backend is tested as a black box, through `backend/tests/Homestat.Api.Tests/Harness`:

- **In:** MQTT messages published by fake Devices, and REST calls.
- **Out:** REST responses (later also the SSE stream and recorded Notifications).
- **Swapped:** only the clock (`FakeTimeProvider`) and, later, a recording fake Notifier. The one approved exception is the log recorder: a test may wait for the backend's "Dropped invalid …" log line to know a message was dropped, because logging the drop is required behaviour.

Flag tests that read database rows, call internal types directly, or swap other services. Expected values come from an independent source (a literal, a golden contract example), never recomputed the way the code computes them.

Fake Devices behave like real firmware: the shared `device` credential, the Device ID as client ID, and the retain flags and QoS that `contract/README.md` gives each topic.

## Commits

Each commit is one cohesive piece of related logic: a feature together with its tests, schema and wiring, small enough to review in one sitting. Flag both extremes: a whole ticket in one commit, and a stream of tiny commits (a one-line config tweak or a single review fix on its own) that belong with the logic they change.
