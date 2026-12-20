import { execFileSync } from 'node:child_process'
import { test } from '@playwright/test'

// The timezone scripts/e2e.sh gives the home.
const timezone = 'Europe/Lisbon'
// E2E_AT is when scripts/e2e.sh started the backend's clock, if not now.
const today = new Date(process.env.E2E_AT || Date.now()).toLocaleDateString('en-CA', { timeZone: timezone })

/** The month this many before the one under way in the home, such as "2026-11". */
export function monthsAgo(count: number) {
  const [year, month] = today.split('-').map(Number)
  return new Date(Date.UTC(year, month - 1 - count, 1)).toISOString().slice(0, 7)
}

export function daysIn(month: string) {
  const [year, number] = month.split('-').map(Number)
  return new Date(Date.UTC(year, number, 0)).getUTCDate()
}

/** The Season this many before the one under way in the home: its name, such as "Winter 2026/27", and its three months. */
export function seasonsAgo(count: number) {
  // Seasons start in March, June, September and December, the months whose number 3 divides.
  const first = (Number(today.slice(5, 7)) % 3) + 3 * count
  const months = [monthsAgo(first), monthsAgo(first - 1), monthsAgo(first - 2)]
  const [year, month] = months[0].split('-')
  const name = {
    '03': `Spring ${year}`,
    '06': `Summer ${year}`,
    '09': `Autumn ${year}`,
    '12': `Winter ${year}/${months[2].slice(2, 4)}`,
  }[month]!
  return { name, months }
}

/** The year this many before the one under way in the home, such as "2025". */
export const yearsAgo = (count: number) => String(Number(today.slice(0, 4)) - count)

/** How many days are over since a month started: none on its first. */
export const daysSince = (month: string) => (Date.parse(today) - Date.parse(`${month}-01`)) / 86_400_000

/** One Reading a Device took in a Room, at a day and time by the home's clock. */
type PastReading = { room: string; metric: string; month: string; day: number; time: string; value: number | boolean }

type Past = {
  /** Their names, each with a Device of its own that has since left it. */
  rooms: string[]
  /** Metrics no Device announces, by key. One without a unit is yes/no, and its Readings true or false. */
  metrics: Record<string, { name: string; unit?: string }>
  readings: PastReading[]
}

const deviceIn = (rooms: string[], room: string) => `e2e-past-${rooms.indexOf(room)}`
const list = (values: string[]) => values.map((v) => `'${v}'`).join(', ')

/**
 * Fills the throwaway database with Readings from earlier days, which no simulated Device can report, and their
 * Hourly Summaries, for the tests of the file that calls it. It removes them afterwards, unless E2E_KEEP=1, and
 * before, in case an earlier run on a kept stack left them.
 */
export function seedPast({ rooms, metrics, readings }: Past) {
  const keys = Object.keys(metrics)
  const devices = rooms.map((room) => deviceIn(rooms, room))
  const oldest = readings.map((r) => r.month).sort()[0]
  // TimescaleDB refuses to refresh inside a transaction, so each statement runs on its own.
  const summarize = `call refresh_continuous_aggregate('readings_hourly',
    timestamp '${oldest}-01' at time zone '${timezone}', timestamp '${monthsAgo(-1)}-01' at time zone '${timezone}');`
  const remove = `
    delete from readings where device_id in (${list(devices)});
    ${summarize}
    delete from rooms where name in (${list(rooms)});
    delete from devices where id in (${list(devices)});
    delete from metrics where key in (${list(keys)});`

  test.beforeAll(() =>
    runSql(`
      ${remove}
      insert into metrics (key, announced_name, unit, kind) values
        ${keys
          .map((key) => {
            const { name, unit } = metrics[key]
            return `('${key}', '${name}', ${unit === undefined ? `null, 'boolean'` : `'${unit}', 'numeric'`})`
          })
          .join(', ')};
      insert into rooms (id, name) select gen_random_uuid(), unnest(array[${list(rooms)}]);
      insert into devices (id) select unnest(array[${list(devices)}]);
      insert into placements (device_id, room_id, started_at, ended_at)
        select d.id, r.id, '-infinity', 'infinity'
        from unnest(array[${list(devices)}], array[${list(rooms)}]) as d (id, room) join rooms r on r.name = d.room;
      insert into readings (device_id, metric, time, received_at, numeric_value, boolean_value)
        select device_id, metric, at at time zone '${timezone}', at at time zone '${timezone}', numeric_value, boolean_value
        from (values ${readings
          .map((r) => {
            const at = `${r.month}-${String(r.day).padStart(2, '0')} ${r.time}`
            const value = typeof r.value === 'boolean' ? `null::float8, ${r.value}` : `${r.value}, null::boolean`
            return `('${deviceIn(rooms, r.room)}', '${r.metric}', timestamp '${at}', ${value})`
          })
          .join(', ')}) as r (device_id, metric, at, numeric_value, boolean_value);
      ${summarize}`),
  )
  // A kept stack keeps them too, to look at the pages they fill.
  if (process.env.E2E_KEEP !== '1') test.afterAll(() => runSql(remove))
}

// In the database container of the Compose project scripts/e2e.sh starts, so it can never touch the home's own.
function runSql(sql: string) {
  execFileSync('docker', ['exec', '-i', 'homestat-e2e-timescaledb-1', 'psql', '-qU', 'homestat', '-v', 'ON_ERROR_STOP=1'], {
    input: `set client_min_messages = warning; ${sql}`,
    stdio: ['pipe', 'ignore', 'inherit'],
  })
}
