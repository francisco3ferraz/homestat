# Dashboard

The Admin's web app: React, React Router, Tailwind, built by Vite and served by the backend.

Its tests are the Playwright specs in `e2e/`, run against the whole stack; it has no unit tests, so test-first work on the dashboard starts with a spec.

## Where code goes

`src/` is organised by feature: each domain area has one folder, and shared code sits beneath them.

| Folder             | Holds                                                                                                                                                                                                                                       |
| ------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `app/`             | The routes (`App.tsx`), the login page and the shell around every view (sidebar, header, theme switch).                                                                                                                                     |
| `features/<area>/` | Everything about one domain area: its views, the components only it owns, and its helpers. `devices/`, `alerts/`, `overview/`, `rooms/`, `persons/`, `metrics/`, `compare/`, `status/` (System status) and `firmware/` (Firmware Releases). |
| `home/`            | The loaded home every view reads: `useHome` (loading and the event stream), its reducer and `useHomeData`.                                                                                                                                  |
| `components/`      | UI with no domain in it: the selection `Highlight`, `Panel`, `HistoryChart`, buttons.                                                                                                                                                       |
| `lib/`             | Plain helpers with no domain in them: motion, time, units.                                                                                                                                                                                  |
| `api/`             | The typed client. `schema.d.ts` is generated from the backend's OpenAPI document; never edit it.                                                                                                                                            |

A piece belongs to the domain object it describes, not to the page that shows it. `AlertStatus`, `CoveringRules` and
`AlertHistory` are about Alerts, so they live in `features/alerts/` even though Device detail shows them. A feature
may use another feature's pieces.

Imports only point down: `app/` → `features/` → `home/`, `components/`, `lib/`, `api/`. Lint enforces it
(`.oxlintrc.json`), so when shared code needs something from a feature, move that thing down rather than importing up.
