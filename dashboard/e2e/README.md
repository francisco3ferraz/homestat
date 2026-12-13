# Iterating on one spec

`scripts/e2e.sh` rebuilds the stack on every run. To iterate on a spec against a dashboard that reloads as you edit:

1. Keep a stack up: `E2E_KEEP=1 scripts/e2e.sh login`. The argument picks which specs run; `login` is the quickest.
2. In `dashboard/`, serve the dashboard against it: `API_URL=http://localhost:8080 npx vite --port 5297`. A server already answering on 5297 serves the live source too, so reuse it.
3. Run the spec: `HOMESTAT_URL=http://localhost:5297 HOMESTAT_ADMIN_PASSWORD=e2e-admin npx playwright test <spec>`.

Specs leave the home changed (a resolved Metric Conflict stays resolved), so a rerun on a kept stack can fail falsely. Finish with a full `scripts/e2e.sh`.

A spec that creates Rooms or Persons names them with its own prefix and calls `removeLeftovers` (`leftovers.ts`), which removes them before and after each test, even one that timed out.
