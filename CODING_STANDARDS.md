# Coding standards

Judgement calls for review. Formatting, builds, lint and tests are enforced by `scripts/check.sh`, so they aren't repeated here.

## Comments

A comment says what the code can't: a non-obvious reason, a gotcha, a constraint from outside the code. Write it as a plain sentence a human reader understands without opening anything else.

Flag any comment that:

- restates what the code beside it already says
- points at an ADR, spec, ticket or other doc instead of saying the reason itself
- describes planned or future work rather than the code as it is

## Domain names

Code, tests, API fields, UI text, log messages and docs use the terms in `GLOSSARY.md` (Device, Sensor, Metric, Reading, Unassigned Device…). Flag the terms it lists under _Avoid_. "Board" stays fine for the physical circuit being wired, flashed or reset; a Device is what the platform sees.

## Backend tests

The backend is tested as a black box, through `backend/tests/Homestat.Api.Tests/Harness`:

- **In:** MQTT messages published by fake Devices, and REST calls.
- **Out:** REST responses, the SSE stream and the Notifications the fake Notifier or stand-in CallMeBot received.
- **Swapped:** only the clock (`FakeTimeProvider`) and the Notifier, for a recording fake (`app.Notifier`). To test the CallMeBot adapter itself, a test instead points it by configuration at a stand-in CallMeBot (`FakeCallMeBot`), as it points the backend at a test broker. The one approved exception is the log recorder: a test may wait for a log line that announces background work REST can't show, such as "Dropped invalid …" (a message was dropped) or "Dropped raw Readings …" (retention ran). Such a line's wording is behaviour the tests depend on, so flag a change to it that leaves its tests waiting on the old wording.

Flag tests that read database rows, call internal types directly, or swap other services. Expected values come from an independent source (a literal, a golden contract example), never recomputed the way the code computes them. An expected value worked out by hand or by another tool (a hash, an encoded frame) says beside it how it was worked out, so a reviewer can tell it wasn't copied from the code's own output.

A test of a calculation uses figures for which the likeliest wrong calculation gives a different answer. Work that answer out too: hours averaging 21, 24 and 18 don't show that each hour counts equally if averaging their Readings also gives 21. Flag figures that both calculations fit.

A migration that moves or fills in data has a test in `MigrationTests`. It may write rows, but only through `HomestatApp.StartUpgradedAsync`, on the schema as it was before that migration; what the upgraded backend made of them is still read over REST. Flag such a migration without one.

The Rule Engine (`backend/src/Homestat.RuleEngine`) is the one other seam. It's pure, with no I/O and no clock of its own, so `backend/tests/Homestat.RuleEngine.Tests` calls `Engine.Evaluate` directly with table-driven cases. Exhaustive edge cases of conditions, windows, reminders, precedence and force-resolve belong there, not in the black-box suite. Those tests still go only through `Evaluate` and the types it takes and returns.

Fake Devices behave like real firmware: the shared `device` credential, the Device ID as client ID, and the retain flags and QoS that `contract/README.md` gives each topic.

The tests run at the same time on one shared broker, so every backend under test sees every test's Devices. A test of anything that publishes to all Devices, such as updating every Outdated Device, runs on a broker of its own (`infra.WithOwnBrokerAsync()`). Flag one on the shared broker: it would reach other tests' Devices and fail those tests at random.

## End-to-end tests

An e2e spec drives the path its change adds. When a view gains a second way to get its data, such as fetching an Alert the loaded home doesn't hold, the spec reaches that way too. Flag a spec that only walks the path the view already had.

A spec rewritten for a new view keeps every behaviour the old one checked, or the diff shows where each check moved. Flag an assertion that disappears.

## Live events

The SSE stream and REST agree. Whatever an event announces, the matching REST call shows, and an event fires only when what REST shows has changed. Flag events for things REST hides (such as an undiscovered Device), events for echoes that change nothing, and changes REST shows that no event announces.

## Background work

A rule that acts after time passes (the Offline Device notice, a Rollout passing) counts only time the backend was listening, as `PresenceMonitor` does. Flag one that could act on time that passed while the backend was down, and a change that a cancelled request could leave half-done.

## Replayed messages

The broker replays every retained message (each Device's `announce` and `status`) when the backend subscribes, and the backend gets it with no `seenAt`. A replay may be older than what the backend already knows, so it updates stored state at most and decides nothing: no Notification, no Rollout outcome, no Device back online. Flag code that acts on an announce or status without checking that the Device sent it now.

## Secrets and defaults

A credential that guards something reachable beyond this machine (the dashboard login, the broker, anything Tailscale exposes) comes from the environment with no working default in Compose, or the backend refuses that default outside Development. Flag a new credential that silently falls back to a value written in the repo.

## Deploy target

The platform runs on one old Linux laptop, lid closed, with no desktop or browser (`docs/deploy.md`). Flag Compose and deploy changes that don't suit it: a service or image heavy for little memory, a step that needs a browser or a logged-in user on the laptop, anything that assumes more than one machine.

## Commits

Each commit is one cohesive piece of related logic: a feature together with its tests, schema and wiring, small enough to review in one sitting. A pure module whose ticket stops short of wiring it in may land before the code that uses it. A change to the API's shape lands in one commit with the dashboard code its generated types break. Flag both extremes: a whole ticket in one commit, and a stream of tiny commits (a one-line config tweak or a single review fix on its own) that belong with the logic they change.
