# Iterating on one spec

`scripts/e2e.sh` rebuilds the stack on every run. To iterate on a spec against a dashboard that reloads as you edit:

1. Keep a stack up: `E2E_KEEP=1 scripts/e2e.sh login`. The argument picks which specs run; `login` is the quickest.
2. In `dashboard/`, serve the dashboard against it: `API_URL=http://localhost:18080 npx vite --port 5297`. A server already answering on 5297 serves the live source too, so reuse it.
3. Run the spec: `HOMESTAT_URL=http://localhost:5297 SIMULATOR_URL=http://localhost:18081 HOMESTAT_ADMIN_PASSWORD=e2e-admin npx playwright test <spec>`.

A failed test leaves a trace of the page, its requests and its console in `test-results/`: `npx playwright show-trace <trace.zip>`.
The next run deletes it, so copy `test-results/` elsewhere before rerunning a failure you can't yet explain.

`compare.spec.ts` takes other branches on the first of a month, Season or year. After changing it or `past.ts`, run it on those days too:
`E2E_AT=2027-03-01T12:00Z scripts/e2e.sh compare`, with a date still to come.

To look at a page of the kept stack, screenshot it with the session the specs saved:
`npx playwright screenshot --load-storage=e2e/.auth/admin.json --wait-for-timeout=1500 --full-page http://localhost:18080/<page> <file>.png`.
For a broken home, such as a lost broker, break the stack first (`docker stop homestat-e2e-mosquitto-1`). For a page filled by
`seedPast`, such as Compare, put `E2E_KEEP=1` before `npx playwright test` in step 3 too, so the spec leaves its Readings there.

A spec run alone gets a fresh stack whose simulated Devices first report up to 30 seconds after it starts, so a spec
that needs a Reading waits up to 60 seconds for its first one. A spec that passes in the full run can still fail alone.

`attention.spec.ts` stops and restarts the broker and the database itself, by their container names in the
`homestat-e2e` project, so it needs the `docker` command and breaks a kept stack for a few seconds. `seedPast` (`past.ts`) needs it
too, to write Readings from earlier days straight into that project's database, as no simulated Device can report them.

Specs leave the home changed (a resolved Metric Conflict stays resolved), so a rerun on a kept stack can fail falsely. Finish with a full `scripts/e2e.sh`.

Specs share the simulated home and run in file-name order, so before a spec changes a simulated Device, grep `e2e/` for its ID and name. Other specs rely on the Living room's Release, the Kitchen's gas and the Hallway reporting no Release, `firmware-rollout-fails.spec.ts` has Parents' bedroom roll back an update (it reconnects on its old Release), `firmware-rollout.spec.ts` moves Parents' bedroom to a new Release, and `firmware-update-outdated.spec.ts` then moves every simulated Device that reports a Release to another (`device-firmware.spec.ts`, which needs the Living room on its first one, has run by then).

A spec that creates Rooms or Persons names them with its own prefix and calls `removeLeftovers` (`leftovers.ts`), which removes them before and after each test, even one that timed out. `seedPast` is the exception: it removes the Rooms it creates itself, before the file's tests and, unless `E2E_KEEP=1`, after them.
