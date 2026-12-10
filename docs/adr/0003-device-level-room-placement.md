# Rooms hold whole Devices; Device Rules replace Room Rules

A whole Device is placed in a Room, not each of its Sensors: one board sits in one place, which keeps assignment to a single dashboard action. An Unassigned Device never notifies anyone. Alert Rules are normally Room Rules, scoped to Metrics in a set of Rooms. A Device Rule on the same Metric *replaces* the Room Rule for that Device instead of adding to it, so an unusual spot (e.g. a warm greenhouse) can have its own threshold without firing twice.

## Consequences

- One board can't cover two Rooms. A long-wired sensor in another room needs its own Device.
- Moving a Device to another Room force-resolves its Firing Alerts. Alert recipients are fixed when the Alert fires.
