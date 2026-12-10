import { useEffect, useState } from 'react'
import { api, type Device, type Room } from './api/client'

const refreshEveryMs = 5000

type Problem = { detail?: string | null; errors?: Record<string, string[]> }

export function useHome() {
  const [devices, setDevices] = useState<Device[]>()
  const [rooms, setRooms] = useState<Room[]>()
  const [error, setError] = useState<string>()
  const [actionError, setActionError] = useState<string>()
  const [changes, setChanges] = useState(0)

  // Reloads every few seconds, and straight after each change the dashboard makes.
  useEffect(() => {
    let cancelled = false
    async function load() {
      const [devices, rooms] = await Promise.all([api.GET('/api/devices'), api.GET('/api/rooms')]).catch(() => [])
      if (cancelled) return
      if (devices?.data && rooms?.data) {
        setDevices(devices.data)
        setRooms(rooms.data)
        setError(undefined)
      } else {
        setError(devices ? "Couldn't load the home (server error)." : "Couldn't load the home (unreachable).")
      }
    }
    load()
    const timer = setInterval(load, refreshEveryMs)
    return () => {
      cancelled = true
      clearInterval(timer)
    }
  }, [changes])

  // A failed change reloads too, so the page shows what the server holds.
  async function act(request: Promise<{ error?: Problem; response: Response }>, what: string) {
    const result = await request.catch(() => undefined)
    setChanges((n) => n + 1)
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
    devices,
    rooms,
    error: error ?? actionError,
    createRoom: (name: string) => act(api.POST('/api/rooms', { body: { name } }), 'add the Room'),
    renameRoom: (id: string, name: string) =>
      act(api.PUT('/api/rooms/{id}', { params: { path: { id } }, body: { name } }), 'rename the Room'),
    deleteRoom: (id: string) => act(api.DELETE('/api/rooms/{id}', { params: { path: { id } } }), 'delete the Room'),
    placeDevice: (id: string, roomId: string | null) =>
      roomId === null
        ? act(api.DELETE('/api/devices/{id}/room', { params: { path: { id } } }), 'unplace the Device')
        : act(api.PUT('/api/devices/{id}/room', { params: { path: { id } }, body: { roomId } }), 'place the Device'),
    renameDevice: (id: string, name: string) =>
      act(api.PUT('/api/devices/{id}/name', { params: { path: { id } }, body: { name: name.trim() || null } }), 'rename the Device'),
    forgetDevice: (id: string) => act(api.DELETE('/api/devices/{id}', { params: { path: { id } } }), 'forget the Device'),
  }
}

export type Home = ReturnType<typeof useHome>
