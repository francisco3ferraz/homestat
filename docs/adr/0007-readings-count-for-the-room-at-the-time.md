# Readings count for the Room their Device was in at the time

A Comparison is about Rooms, sometimes over years, but Readings belong to a Device and only a Device's current Room was stored. We record when each Device is placed in and leaves a Room, and a Reading counts for the Room its Device was in when the backend received it. Using the current Room needed no new storage, but moving a Device would silently rewrite the past of both Rooms, and placements that weren't recorded can't be recovered later.

## Consequences

- Readings from before placements were recorded count for the Room their Device was in when recording started.
- Forgetting a Device ends its placement but keeps it, so a Room's past survives its hardware being replaced. The Device's own page still starts fresh when it is discovered again.
- Hourly Summaries can't be split, so an hour in which a Device moved counts for the Room it was in when that hour began.
