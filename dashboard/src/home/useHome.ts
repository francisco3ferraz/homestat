import { useEffect, useReducer, useRef, useState } from 'react'
import {
  api,
  type Alert,
  type AlertRule,
  type AlertRuleRequest,
  type Device,
  type FirmwareRelease,
  type Metric,
  type MetricConflict,
  type MetricConflictResolution,
  type Notification,
  type Person,
  type PersonRequest,
  type Reading,
  type Room,
  type SystemStatus,
} from '../api/client'
import { ReadingRate } from './readingRate'
import { applyChange, emptyHome, type HomeChange } from './state'

const retryEveryMs = 5000

type Problem = { detail?: string | null; errors?: Record<string, string[]> }

const deviceEvents = ['device-discovered', 'device-changed', 'device-online', 'device-offline']

// Loads the home once, then keeps it up to date from the backend's event stream. The stream
// says "resync" when this tab may have missed events (on first connecting, or after a
// disconnect too long to replay), and the home is loaded again. Any answer saying the session has ended calls
// onLoggedOut, which must keep its identity: a new one reopens the stream.
export function useHome(onLoggedOut: () => void) {
  const [home, dispatch] = useReducer(applyChange, emptyHome)
  const [loadError, setLoadError] = useState<string>()
  const [live, setLive] = useState(false)
  const [actionError, setActionError] = useState<string>()
  const [reconnects, setReconnects] = useState(0)
  const reload = useRef(() => {})
  const [readingRate] = useState(() => new ReadingRate())

  useEffect(() => {
    // The only stream this tab opens: browsers allow few connections per server over HTTP/1.1.
    const source = new EventSource('/api/events')
    let stopped = false
    let loads = 0
    let retry: ReturnType<typeof setTimeout> | undefined
    let reconnect: ReturnType<typeof setTimeout> | undefined
    // Changes that arrive while the home loads; they may be newer than what it loads, so they go on top.
    let waiting: HomeChange[] | undefined

    async function load() {
      const current = ++loads
      waiting ??= []
      clearTimeout(retry)
      const [devices, rooms, metrics, conflicts, readings, rules, alerts, persons, notifications, status, releases] = await Promise.all([
        api.GET('/api/devices'),
        api.GET('/api/rooms'),
        api.GET('/api/metrics'),
        api.GET('/api/metric-conflicts'),
        api.GET('/api/readings/latest'),
        api.GET('/api/alert-rules'),
        api.GET('/api/alerts'),
        api.GET('/api/persons'),
        api.GET('/api/notifications'),
        api.GET('/api/status'),
        api.GET('/api/firmware-releases'),
      ]).catch(() => [])
      if (stopped || current !== loads) return
      if (
        [devices, rooms, metrics, conflicts, readings, rules, alerts, persons, notifications, status, releases].some(
          (r) => r?.response.status === 401,
        )
      )
        return onLoggedOut()
      if (
        devices?.data &&
        rooms?.data &&
        metrics?.data &&
        conflicts?.data &&
        readings?.data &&
        rules?.data &&
        alerts?.data &&
        persons?.data &&
        notifications?.data &&
        status?.data &&
        releases?.data
      ) {
        dispatch({
          type: 'loaded',
          devices: devices.data,
          rooms: rooms.data,
          metrics: metrics.data,
          conflicts: conflicts.data,
          readings: readings.data,
          rules: rules.data,
          alerts: alerts.data,
          persons: persons.data,
          notifications: notifications.data,
          status: status.data,
          releases: releases.data,
        })
        waiting.forEach(dispatch)
        waiting = undefined
        setLoadError(undefined)
      } else {
        setLoadError(devices ? "Couldn't load the home (server error)." : "Couldn't load the home (unreachable).")
        retry = setTimeout(load, retryEveryMs)
      }
    }

    function receive(change: HomeChange) {
      if (waiting) waiting.push(change)
      else dispatch(change)
    }

    source.addEventListener('resync', () => load())
    for (const type of deviceEvents) {
      source.addEventListener(type, (event) => {
        const device: Device = JSON.parse(event.data)
        receive({ type: 'device', device })
      })
    }
    for (const type of ['room-created', 'room-changed']) {
      source.addEventListener(type, (event) => {
        const room: Room = JSON.parse(event.data)
        receive({ type: 'room', room })
      })
    }
    for (const type of ['person-created', 'person-changed']) {
      source.addEventListener(type, (event) => {
        const person: Person = JSON.parse(event.data)
        receive({ type: 'person', person })
      })
    }
    source.addEventListener('person-deleted', (event) => receive({ type: 'person-deleted', id: JSON.parse(event.data).id }))
    for (const type of ['notification-queued', 'notification-changed']) {
      source.addEventListener(type, (event) => {
        const notification: Notification = JSON.parse(event.data)
        receive({ type: 'notification', notification })
      })
    }
    source.addEventListener('room-deleted', (event) => receive({ type: 'room-deleted', id: JSON.parse(event.data).id }))
    source.addEventListener('device-forgotten', (event) => receive({ type: 'forgotten', id: JSON.parse(event.data).id }))
    source.addEventListener('readings-received', (event) => {
      const readings: Reading[] = JSON.parse(event.data)
      readingRate.record(readings.length)
      receive({ type: 'readings', readings })
    })
    for (const type of ['metric-defined', 'metric-changed']) {
      source.addEventListener(type, (event) => {
        const metric: Metric = JSON.parse(event.data)
        receive({ type: 'metric', metric })
      })
    }
    source.addEventListener('metric-conflict-raised', (event) => {
      const conflict: MetricConflict = JSON.parse(event.data)
      receive({ type: 'conflict-raised', conflict })
    })
    source.addEventListener('metric-conflict-resolved', (event) => {
      const conflict: MetricConflict = JSON.parse(event.data)
      receive({ type: 'conflict-resolved', conflict })
    })
    for (const type of ['alert-pending', 'alert-fired', 'alert-resolved']) {
      source.addEventListener(type, (event) => {
        const alert: Alert = JSON.parse(event.data)
        receive({ type: 'alert', alert })
      })
    }
    source.addEventListener('alert-cancelled', (event) => {
      const alert: Alert = JSON.parse(event.data)
      receive({ type: 'alert-cancelled', alert })
    })
    for (const type of ['alert-rule-created', 'alert-rule-changed']) {
      source.addEventListener(type, (event) => {
        const rule: AlertRule = JSON.parse(event.data)
        receive({ type: 'rule', rule })
      })
    }
    source.addEventListener('system-status-changed', (event) => {
      const status: SystemStatus = JSON.parse(event.data)
      receive({ type: 'status', status })
    })
    source.addEventListener('alert-rule-deleted', (event) => receive({ type: 'rule-deleted', id: JSON.parse(event.data).id }))
    for (const type of ['firmware-release-uploaded', 'firmware-release-changed']) {
      source.addEventListener(type, (event) => {
        const release: FirmwareRelease = JSON.parse(event.data)
        receive({ type: 'release', release })
      })
    }
    source.onopen = () => {
      setLive(true)
      // Readings missed while reconnecting are replayed all at once; counting afresh lets them age out of the minute
      // before a figure is shown.
      readingRate.restart()
    }
    source.onerror = () => {
      setLive(false)
      // The browser reconnects by itself unless the server refused the stream outright, as it does once the session
      // has ended; an EventSource can't see why, so ask.
      if (source.readyState !== EventSource.CLOSED) return
      api
        .GET('/api/session')
        .then(({ response }) => response.status === 401)
        .catch(() => false)
        .then((ended) => {
          if (stopped) return
          if (ended) onLoggedOut()
          else reconnect = setTimeout(() => setReconnects((n) => n + 1), retryEveryMs)
        })
    }
    reload.current = load

    return () => {
      stopped = true
      clearTimeout(retry)
      clearTimeout(reconnect)
      source.close()
    }
  }, [reconnects, onLoggedOut, readingRate])

  // A change that succeeds arrives on the event stream. One that fails reloads the home, so the page shows what the
  // server holds.
  async function act(request: Promise<{ error?: Problem; response: Response }>, what: string) {
    const result = await request.catch(() => undefined)
    if (result?.response.status === 401) {
      onLoggedOut()
      return false
    }
    if (result?.response.ok) {
      setActionError(undefined)
      return true
    }
    reload.current()
    const problem = result?.error
    const reason = result
      ? (problem?.detail ?? Object.values(problem?.errors ?? {}).flat()[0] ?? `server error ${result.response.status}`)
      : 'the server is unreachable'
    setActionError(`Couldn't ${what}: ${reason}`)
    return false
  }

  return {
    devices: home.devices,
    rooms: home.rooms,
    metrics: home.metrics,
    conflicts: home.conflicts,
    readings: home.readings,
    rules: home.rules,
    alerts: home.alerts,
    persons: home.persons,
    notifications: home.notifications,
    status: home.status,
    releases: home.releases,
    readingRate,
    live,
    error: loadError ?? actionError,
    createRoom: (name: string) => act(api.POST('/api/rooms', { body: { name } }), 'add the Room'),
    renameRoom: (id: string, name: string) =>
      act(api.PUT('/api/rooms/{id}', { params: { path: { id } }, body: { name } }), 'rename the Room'),
    deleteRoom: (id: string) => act(api.DELETE('/api/rooms/{id}', { params: { path: { id } } }), 'delete the Room'),
    setRoomSubscribers: (id: string, personIds: string[]) =>
      act(api.PUT('/api/rooms/{id}/subscribers', { params: { path: { id } }, body: { personIds } }), 'change who hears about the Room'),
    placeDevice: (id: string, roomId: string | null) =>
      roomId === null
        ? act(api.DELETE('/api/devices/{id}/room', { params: { path: { id } } }), 'unplace the Device')
        : act(api.PUT('/api/devices/{id}/room', { params: { path: { id } }, body: { roomId } }), 'place the Device'),
    renameDevice: (id: string, name: string) =>
      act(api.PUT('/api/devices/{id}/name', { params: { path: { id } }, body: { name } }), 'rename the Device'),
    forgetDevice: (id: string) => act(api.DELETE('/api/devices/{id}', { params: { path: { id } } }), 'forget the Device'),
    renameMetric: (key: string, name: string) =>
      act(api.PUT('/api/metrics/{key}/name', { params: { path: { key } }, body: { name } }), 'rename the Metric'),
    resolveConflict: (deviceId: string, metric: string, resolution: MetricConflictResolution) =>
      act(
        api.POST('/api/metric-conflicts/{deviceId}/{metric}/resolve', {
          params: { path: { deviceId, metric } },
          body: { resolution },
        }),
        'resolve the Metric Conflict',
      ),
    createPerson: (person: PersonRequest) => act(api.POST('/api/persons', { body: person }), 'add the Person'),
    editPerson: (id: string, person: PersonRequest) =>
      act(api.PUT('/api/persons/{id}', { params: { path: { id } }, body: person }), 'save the Person'),
    deletePerson: (id: string) => act(api.DELETE('/api/persons/{id}', { params: { path: { id } } }), 'delete the Person'),
    sendTestNotification: (id: string) =>
      act(api.POST('/api/persons/{id}/test-notification', { params: { path: { id } } }), 'queue the test Notification'),
    createRule: (rule: AlertRuleRequest) => act(api.POST('/api/alert-rules', { body: rule }), 'add the Alert Rule'),
    editRule: (id: string, rule: AlertRuleRequest) =>
      act(api.PUT('/api/alert-rules/{id}', { params: { path: { id } }, body: rule }), 'save the Alert Rule'),
    deleteRule: (id: string) => act(api.DELETE('/api/alert-rules/{id}', { params: { path: { id } } }), 'delete the Alert Rule'),
    setRuleEnabled: (id: string, enabled: boolean) =>
      enabled
        ? act(api.POST('/api/alert-rules/{id}/enable', { params: { path: { id } } }), 'enable the Alert Rule')
        : act(api.POST('/api/alert-rules/{id}/disable', { params: { path: { id } } }), 'disable the Alert Rule'),
    uploadRelease: (build: File) =>
      act(
        // The build goes as its raw bytes: the generated types call a binary body a string, and the client would
        // otherwise serialize it as JSON.
        api.POST('/api/firmware-releases', {
          body: build as unknown as string,
          bodySerializer: (body) => body,
          headers: { 'Content-Type': 'application/octet-stream' },
        }),
        'upload the Firmware Release',
      ),
    startRollout: (id: string, testDeviceId: string) =>
      act(api.POST('/api/firmware-releases/{id}/rollout', { params: { path: { id } }, body: { testDeviceId } }), 'start the Rollout'),
    updateDevice: (id: string) => act(api.POST('/api/devices/{id}/update', { params: { path: { id } } }), 'update the Device'),
    updateOutdatedDevices: () => act(api.POST('/api/devices/update-outdated'), 'update the Outdated Devices'),
  }
}

export type Home = ReturnType<typeof useHome>
