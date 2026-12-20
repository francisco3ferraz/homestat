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
import { fewestPeriods, kinds, monthName, mostPeriods, openingPeriods, periodName, type PeriodKind } from './periods'

const everyKind = Object.keys(kinds) as PeriodKind[]

/** One Metric in the home's Rooms over a few Periods of one kind, all of them chosen in the URL. */
export default function Compare() {
  const { metrics, error } = useHomeData()
  const [params, setParams] = useSearchParams()
  const id = useId()
  const numeric = metrics?.filter((m) => m.kind === 'numeric')
  const metric = numeric?.find((m) => m.key === params.get('metric')) ?? numeric?.[0]
  const kind = everyKind.find((k) => k === params.get('kind')) ?? 'months'

  // Rooms and Periods already chosen stay chosen where the new Metric has them too.
  function chooseMetric(key: string) {
    setParams((current) => {
      const next = new URLSearchParams(current)
      next.set('metric', key)
      return next
    })
  }

  function chooseKind(key: PeriodKind) {
    setParams((current) => {
      const next = new URLSearchParams(current)
      next.set('kind', key)
      next.delete('period')
      return next
    })
  }

  return (
    <>
      <PageHeading
        title="Compare"
        note="How a Metric differed between months, Seasons or years in each Room. Today’s Readings don’t count yet."
      />
      {numeric === undefined ? (
        !error && <p className="text-sm text-muted">Loading…</p>
      ) : metric === undefined ? (
        <p className="text-sm text-muted">No Metrics to compare yet. They appear when Devices announce them.</p>
      ) : (
        <>
          <div className="mb-4 flex flex-wrap items-center gap-x-8 gap-y-3 text-sm">
            <div className="flex items-center gap-2">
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
            <div role="radiogroup" aria-label="Compare by" className="flex gap-x-5">
              {everyKind.map((k) => (
                <label key={k} className="flex items-center gap-1.5">
                  <input type="radio" name={`${id}-kind`} checked={kind === k} onChange={() => chooseKind(k)} />
                  {kinds[k].heading}
                </label>
              ))}
            </div>
          </div>
          {/* Keyed, so changing the Metric never shows the last one's Rooms, Periods or figures. */}
          <MetricComparison key={metric.key} metric={metric} kind={kind} />
        </>
      )}
    </>
  )
}

function MetricComparison({ metric, kind }: { metric: Metric; kind: PeriodKind }) {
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
  const named = { rooms: params.getAll('room'), periods: params.getAll('period') }
  const chosenRooms = options.rooms.map((r) => r.id).filter((room) => named.rooms.includes(room))
  const rooms = chosenRooms.length > 0 ? chosenRooms : options.rooms.map((r) => r.id)
  const offered = options[kind].map((p) => p.period)
  const chosenPeriods = offered.filter((p) => named.periods.includes(p)).slice(0, mostPeriods)
  const periods = chosenPeriods.length >= fewestPeriods ? chosenPeriods : openingPeriods(options[kind])
  if (!periods)
    return (
      <p className="text-sm text-muted">
        {metric.name} needs Readings before today in two {kinds[kind].many} before they can be compared.
      </p>
    )

  const choose = (room: string[], period: string[]) => setParams({ metric: metric.key, kind, room, period })
  const toggled = (values: string[], value: string) => (values.includes(value) ? values.filter((v) => v !== value) : [...values, value])
  const selection = new URLSearchParams([...rooms.map((r) => ['room', r]), ...periods.map((p) => ['period', p])]).toString()
  const periodChoice = (period: string, text: string) => (
    <label key={period} className="flex items-center gap-1.5">
      <input
        type="checkbox"
        aria-label={periodName(period)}
        checked={periods.includes(period)}
        disabled={periods.includes(period) ? periods.length <= fewestPeriods : periods.length >= mostPeriods}
        onChange={() => choose(rooms, toggled(periods, period))}
      />
      {text}
    </label>
  )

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
                  onChange={() => choose(toggled(rooms, room.id), periods)}
                />
                {room.name}
              </label>
            ))}
          </div>
        </fieldset>
        <fieldset>
          <legend className="mb-1.5 text-muted">{kinds[kind].heading}, two to five</legend>
          {kind === 'months' ? (
            <div className="grid gap-1">
              {[...new Set(offered.map((m) => m.slice(0, 4)))].map((year) => (
                <div key={year} className="flex flex-wrap gap-x-5 gap-y-1">
                  <span className="w-10 text-muted tabular-nums">{year}</span>
                  {offered.filter((m) => m.startsWith(year)).map((m) => periodChoice(m, monthName(Number(m.slice(5)), 'short')))}
                </div>
              ))}
            </div>
          ) : (
            <div className="flex flex-wrap gap-x-5 gap-y-1">{offered.map((p) => periodChoice(p, periodName(p)))}</div>
          )}
        </fieldset>
      </div>
      <RoomComparisons key={selection} metric={metric} kind={kind} selection={selection} />
    </>
  )
}

/** @param selection The Rooms and Periods, as they stand in a query string. */
function RoomComparisons({ metric, kind, selection }: { metric: Metric; kind: PeriodKind; selection: string }) {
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
      {firstDays !== null && <UnderWay period={comparison.rooms[0].periods[0].period} kind={kind} firstDays={firstDays} />}
      {comparison.rooms.map(({ room, periods }) => (
        <Panel key={room.id} title={room.name}>
          {periods.every((p) => p.points.length === 0) ? (
            <p className="m-5 grid h-36 place-items-center rounded-lg bg-sunk text-sm text-muted">
              {kind === 'years' ? 'No Readings in a month that is over.' : `No Readings before today in these ${kinds[kind].many}.`}
            </p>
          ) : (
            <ComparisonChart periods={periods} kind={kind} unit={metric.unit} domain={domain} />
          )}
          {firstDays !== 0 && <FiguresTable periods={periods} kind={kind} unit={metric.unit} />}
        </Panel>
      ))}
    </div>
  )
}

/** Says what the Period under way does to the figures of every Period. */
function UnderWay({ period, kind, firstDays }: { period: string; kind: PeriodKind; firstDays: number }) {
  return (
    <p className="text-sm text-muted">
      {firstDays === 0
        ? `${periodName(period)} started today, so there are no figures until its first day is over.`
        : `${periodName(period)} is still under way, so the figures cover only the first ${firstDays === 1 ? 'day' : `${firstDays} days`} of each ${kinds[kind].one}.`}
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
