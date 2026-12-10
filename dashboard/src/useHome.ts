import { useEffect, useReducer, useRef, useState } from 'react'
import { api, type Device, type Reading } from './api/client'
import { applyChange, emptyHome, type HomeChange } from './homeState'

const retryEveryMs = 5000

type Problem = { detail?: string | null; errors?: Record<string, string[]> }

const deviceEvents = ['device-discovered', 'device-changed', 'device-online', 'device-offline']

// Loads the home once, then keeps it up to date from the backend's event stream. The stream
// says "resync" when this tab may have missed events (on first connecting, or after a
// disconnect too long to replay), and the home is loaded again.
export function useHome() {
  const [home, dispatch] = useReducer(applyChange, emptyHome)
  const [loadError, setLoadError] = useState<string>()
  const [live, setLive] = useState(false)
  const [actionError, setActionError] = useState<string>()
  const [connection, setConnection] = useState(0)
  const reload = useRef(() => {})
  const roomIds = useRef(new Set<string>())

  useEffect(() => {
    roomIds.current = new Set(home.rooms?.map((r) => r.id))
  }, [home.rooms])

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
      const [devices, rooms, readings] = await Promise.all([
        api.GET('/api/devices'),
        api.GET('/api/rooms'),
        api.GET('/api/readings/latest'),
      ]).catch(() => [])
      if (stopped || current !== loads) return
      if (devices?.data && rooms?.data && readings?.data) {
        dispatch({ type: 'loaded', devices: devices.data, rooms: rooms.data, readings: readings.data })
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
        // A Room made in another tab isn't known here yet.
        if (device.roomId !== null && !roomIds.current.has(device.roomId)) load()
      })
    }
    source.addEventListener('device-forgotten', (event) => receive({ type: 'forgotten', id: JSON.parse(event.data).id }))
    source.addEventListener('readings-received', (event) => {
      const readings: Reading[] = JSON.parse(event.data)
      receive({ type: 'readings', readings })
    })
    source.onopen = () => setLive(true)
    source.onerror = () => {
      setLive(false)
      // The browser reconnects by itself unless the server refused the stream outright.
      if (source.readyState === EventSource.CLOSED) reconnect = setTimeout(() => setConnection((n) => n + 1), retryEveryMs)
    }
    reload.current = load

    return () => {
      stopped = true
      clearTimeout(retry)
      clearTimeout(reconnect)
      source.close()
    }
  }, [connection])

  // A failed change reloads too, so the page shows what the server holds.
  async function act(request: Promise<{ error?: Problem; response: Response }>, what: string) {
    const result = await request.catch(() => undefined)
    reload.current()
    if (result?.response.ok) {
      setActionError(undefined)
      return true
    }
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
    readings: home.readings,
    live,
    error: loadError ?? actionError,
    createRoom: (name: string) => act(api.POST('/api/rooms', { body: { name } }), 'add the Room'),
    renameRoom: (id: string, name: string) =>
      act(api.PUT('/api/rooms/{id}', { params: { path: { id } }, body: { name } }), 'rename the Room'),
    deleteRoom: (id: string) => act(api.DELETE('/api/rooms/{id}', { params: { path: { id } } }), 'delete the Room'),
    placeDevice: (id: string, roomId: string | null) =>
      roomId === null
        ? act(api.DELETE('/api/devices/{id}/room', { params: { path: { id } } }), 'unplace the Device')
        : act(api.PUT('/api/devices/{id}/room', { params: { path: { id } }, body: { roomId } }), 'place the Device'),
    renameDevice: (id: string, name: string) =>
      act(api.PUT('/api/devices/{id}/name', { params: { path: { id } }, body: { name } }), 'rename the Device'),
    forgetDevice: (id: string) => act(api.DELETE('/api/devices/{id}', { params: { path: { id } } }), 'forget the Device'),
  }
}

export type Home = ReturnType<typeof useHome>
