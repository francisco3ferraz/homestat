import type { ReactNode } from 'react'
import { Link } from 'react-router'
import PageHeading from '../../components/PageHeading'
import Panel from '../../components/Panel'
import { useHomeData } from '../../home/context'
import { lastReceivedAt } from '../../home/state'
import { formatDuration, formatTime, timeAgo, useNow } from '../../lib/time'

const tones = { ok: 'text-ok', pend: 'text-pend', fire: 'text-fire' }

/** One figure, named so it can be found by what it is. */
function Row({ label, tone, children }: { label: string; tone?: keyof typeof tones; children: ReactNode }) {
  return (
    <div role="group" aria-label={label} className="flex items-baseline justify-between gap-4 px-5 py-2.5 text-sm">
      <span className="text-muted">{label}</span>
      <span className={`text-right font-medium tabular-nums ${tone ? tones[tone] : ''}`}>{children}</span>
    </div>
  )
}

function Connection({ connected, forSeconds }: { connected: boolean; forSeconds?: number }) {
  return (
    <span className="inline-flex items-center gap-1.5">
      <span aria-hidden className={`size-1.5 rounded-full ${connected ? 'bg-ok' : 'bg-fire'}`} />
      {connected ? 'Connected' : 'Disconnected'}
      {forSeconds !== undefined && <span className="font-normal text-muted">for {formatDuration(forSeconds)}</span>}
    </span>
  )
}

// Built from a git checkout, the version ends in "+" and the commit; its first seven characters are enough to find it.
function describeVersion(version: string) {
  const [release, commit] = version.split('+')
  return commit ? `${release} · ${commit.slice(0, 7)}` : release
}

/**
 * Whether the platform itself is working: the backend's connections and Notification queue from its status, and
 * ingestion figures from what the dashboard already holds and the Readings it sees arrive.
 */
export default function SystemStatus() {
  const { status, devices, readings, readingRate, error } = useHomeData()
  const now = useNow(5_000)

  if (status === undefined || devices === undefined) {
    return (
      <>
        <PageHeading title="System status" />
        {!error && <p className="text-sm text-muted">Loading…</p>}
      </>
    )
  }

  const { broker, database, notifications, backend } = status
  const secondsSince = (time: string) => Math.max(0, (now - Date.parse(time)) / 1000)
  const lastReading = lastReceivedAt(readings)
  const perMinute = readingRate.perMinute(now)
  const online = devices.filter((d) => d.online).length

  return (
    <>
      <PageHeading title="System status" note="Whether the platform itself is working. Updated live." />
      <div className="grid gap-4 md:grid-cols-2">
        <Panel title="Connections">
          <div className="divide-y divide-line">
            <Row label="MQTT broker">
              <Connection connected={broker.connected} forSeconds={secondsSince(broker.since)} />
            </Row>
            <Row label="Database">
              <Connection connected={database.connected} />
            </Row>
          </div>
        </Panel>
        <Panel title="Notification queue">
          <div className="divide-y divide-line">
            <Row label="Queued">{notifications.queued}</Row>
            <Row label="Retrying" tone={notifications.retrying > 0 ? 'pend' : undefined}>
              {notifications.retrying}
            </Row>
            <Row label="Failed for good, last 24 h" tone={notifications.failedLast24Hours > 0 ? 'fire' : undefined}>
              {notifications.failedLast24Hours > 0 ? (
                <Link
                  to="/alerts?tab=notifications&status=failed"
                  className="underline decoration-line underline-offset-4 hover:decoration-current"
                >
                  {notifications.failedLast24Hours}
                </Link>
              ) : (
                0
              )}
            </Row>
            <Row label="Last delivered">
              {notifications.lastDeliveredAt ? (
                <time dateTime={notifications.lastDeliveredAt} title={formatTime(notifications.lastDeliveredAt)}>
                  {timeAgo(notifications.lastDeliveredAt, now)}
                </time>
              ) : (
                'Never'
              )}
            </Row>
          </div>
        </Panel>
        <Panel title="Ingestion">
          <div className="divide-y divide-line">
            <Row label="Last Reading">{lastReading ? timeAgo(lastReading, now) : 'None yet'}</Row>
            <Row label="Readings per minute">{perMinute ?? '—'}</Row>
            <Row label="Devices online">
              {online} of {devices.length}
            </Row>
          </div>
        </Panel>
        <Panel title="Backend">
          <div className="divide-y divide-line">
            <Row label="Version">{describeVersion(backend.version)}</Row>
            <Row label="Up for">{formatDuration(secondsSince(backend.startedAt))}</Row>
          </div>
        </Panel>
      </div>
    </>
  )
}
