import { useEffect, useId, useState } from 'react'
import { useSearchParams } from 'react-router'
import { api, type Comparison, type ComparisonOptions, type Metric } from '../../api/client'
import { paddedDomain } from '../../components/chart'
import { field } from '../../components/fields'
import PageHeading from '../../components/PageHeading'
import Panel from '../../components/Panel'
import { useHomeData } from '../../home/context'
import ComparisonChart from './ComparisonChart'
import FiguresTable from './FiguresTable'
import { fewestMonths, monthName, mostMonths, openingMonths } from './months'

/** One Metric in the home's Rooms over a few months, all of them chosen in the URL. */
export default function Compare() {
  const { metrics, error } = useHomeData()
  const [params, setParams] = useSearchParams()
  const id = useId()
  const numeric = metrics?.filter((m) => m.kind === 'numeric')
  const metric = numeric?.find((m) => m.key === params.get('metric')) ?? numeric?.[0]

  // Rooms and months already chosen stay chosen where the new Metric has them too.
  function chooseMetric(key: string) {
    setParams((current) => {
      const next = new URLSearchParams(current)
      next.set('metric', key)
      return next
    })
  }

  return (
    <>
      <PageHeading title="Compare" note="How a Metric differed from month to month in each Room. Today’s Readings don’t count yet." />
      {numeric === undefined ? (
        !error && <p className="text-sm text-muted">Loading…</p>
      ) : metric === undefined ? (
        <p className="text-sm text-muted">No Metrics to compare yet. They appear when Devices announce them.</p>
      ) : (
        <>
          <div className="mb-4 flex items-center gap-2 text-sm">
            <label htmlFor={`${id}-metric`} className="text-muted">
              Metric
            </label>
            <select id={`${id}-metric`} value={metric.key} onChange={(e) => chooseMetric(e.target.value)} className={field}>
              {numeric.map((m) => (
                <option key={m.key} value={m.key}>
                  {m.name}
                </option>
              ))}
            </select>
          </div>
          {/* Keyed, so changing the Metric never shows the last one's Rooms, months or figures. */}
          <MetricComparison key={metric.key} metric={metric} />
        </>
      )}
    </>
  )
}

function MetricComparison({ metric }: { metric: Metric }) {
  const [params, setParams] = useSearchParams()
  const [options, setOptions] = useState<ComparisonOptions>()
  const [failed, setFailed] = useState(false)

  useEffect(() => {
    let stale = false
    api
      .GET('/api/comparisons/options', { params: { query: { metric: metric.key } } })
      .then(({ data }) => {
        if (stale) return
        setOptions(data)
        setFailed(!data)
      })
      .catch(() => !stale && setFailed(true))
    return () => {
      stale = true
    }
  }, [metric.key])

  if (failed) return <LoadFailed />
  if (!options) return <p className="text-sm text-muted">Loading…</p>

  // What the URL names that isn't offered, such as a Room deleted since it was bookmarked, is left out.
  const named = { rooms: params.getAll('room'), months: params.getAll('period') }
  const chosenRooms = options.rooms.map((r) => r.id).filter((room) => named.rooms.includes(room))
  const rooms = chosenRooms.length > 0 ? chosenRooms : options.rooms.map((r) => r.id)
  const offered = options.months.map((m) => m.period)
  const chosenMonths = offered.filter((m) => named.months.includes(m)).slice(0, mostMonths)
  const months = chosenMonths.length >= fewestMonths ? chosenMonths : openingMonths(options.months)
  if (!months)
    return <p className="text-sm text-muted">{metric.name} needs Readings before today in two months before they can be compared.</p>

  const choose = (room: string[], period: string[]) => setParams({ metric: metric.key, room, period })
  const toggled = (values: string[], value: string) => (values.includes(value) ? values.filter((v) => v !== value) : [...values, value])
  const years = [...new Set(offered.map((m) => m.slice(0, 4)))]
  const selection = new URLSearchParams([...rooms.map((r) => ['room', r]), ...months.map((m) => ['period', m])]).toString()

  return (
    <>
      <div className="mb-8 grid gap-4 text-sm">
        <fieldset>
          <legend className="mb-1.5 text-muted">Rooms</legend>
          <div className="flex flex-wrap gap-x-5 gap-y-1">
            {options.rooms.map((room) => (
              <label key={room.id} className="flex items-center gap-1.5">
                <input
                  type="checkbox"
                  checked={rooms.includes(room.id)}
                  disabled={rooms.length === 1 && rooms.includes(room.id)}
                  onChange={() => choose(toggled(rooms, room.id), months)}
                />
                {room.name}
              </label>
            ))}
          </div>
        </fieldset>
        <fieldset>
          <legend className="mb-1.5 text-muted">Months, two to five</legend>
          <div className="grid gap-1">
            {years.map((year) => (
              <div key={year} className="flex flex-wrap gap-x-5 gap-y-1">
                <span className="w-10 text-muted tabular-nums">{year}</span>
                {offered
                  .filter((m) => m.startsWith(year))
                  .map((m) => (
                    <label key={m} className="flex items-center gap-1.5">
                      <input
                        type="checkbox"
                        aria-label={monthName(m)}
                        checked={months.includes(m)}
                        disabled={months.includes(m) ? months.length <= fewestMonths : months.length >= mostMonths}
                        onChange={() => choose(rooms, toggled(months, m))}
                      />
                      {monthName(m, 'short')}
                    </label>
                  ))}
              </div>
            ))}
          </div>
        </fieldset>
      </div>
      <RoomComparisons key={selection} metric={metric} selection={selection} />
    </>
  )
}

/** @param selection The Rooms and months, as they stand in a query string. */
function RoomComparisons({ metric, selection }: { metric: Metric; selection: string }) {
  const [comparison, setComparison] = useState<Comparison>()
  const [failed, setFailed] = useState(false)

  useEffect(() => {
    let stale = false
    const chosen = new URLSearchParams(selection)
    api
      .GET('/api/comparisons', { params: { query: { metric: metric.key, room: chosen.getAll('room'), period: chosen.getAll('period') } } })
      .then(({ data }) => {
        if (stale) return
        setComparison(data)
        setFailed(!data)
      })
      .catch(() => !stale && setFailed(true))
    return () => {
      stale = true
    }
  }, [metric.key, selection])

  if (failed) return <LoadFailed />
  if (!comparison) return <p className="text-sm text-muted">Loading…</p>
  const domain = paddedDomain(comparison.rooms.flatMap((r) => r.periods.flatMap((p) => p.points.map((point) => point.average))))
  const { firstDays } = comparison
  return (
    <div className="grid max-w-4xl gap-6">
      {firstDays !== null && <UnderWay month={comparison.rooms[0].periods[0].period} firstDays={firstDays} />}
      {comparison.rooms.map(({ room, periods }) => (
        <Panel key={room.id} title={room.name}>
          {periods.every((p) => p.points.length === 0) ? (
            <p className="m-5 grid h-36 place-items-center rounded-lg bg-sunk text-sm text-muted">
              No Readings {firstDays !== null && 'before today '}in these months.
            </p>
          ) : (
            <ComparisonChart periods={periods} unit={metric.unit} domain={domain} />
          )}
          {firstDays !== 0 && <FiguresTable periods={periods} unit={metric.unit} />}
        </Panel>
      ))}
    </div>
  )
}

/** Says what the month under way does to the figures of every month. */
function UnderWay({ month, firstDays }: { month: string; firstDays: number }) {
  return (
    <p className="text-sm text-muted">
      {firstDays === 0
        ? `${monthName(month)} started today, so there are no figures until its first day is over.`
        : `${monthName(month)} is still under way, so the figures cover only the first ${firstDays === 1 ? 'day' : `${firstDays} days`} of each month.`}
    </p>
  )
}

function LoadFailed() {
  return (
    <p role="alert" className="text-sm text-fire">
      Couldn’t load the comparison. Reload the page to try again.
    </p>
  )
}
