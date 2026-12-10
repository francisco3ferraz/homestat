import { useEffect, useState } from 'react'
import { api, type Device } from './api/client'

const refreshEveryMs = 5000

export function useDevices() {
  const [devices, setDevices] = useState<Device[]>()
  const [error, setError] = useState<string>()

  useEffect(() => {
    let cancelled = false
    async function load() {
      const { data, error } = await api.GET('/api/devices').catch(() => ({ data: undefined, error: 'unreachable' }))
      if (cancelled) return
      if (data) {
        setDevices(data)
        setError(undefined)
      } else {
        setError(`Couldn't load Devices (${typeof error === 'string' ? error : 'server error'}).`)
      }
    }
    load()
    const timer = setInterval(load, refreshEveryMs)
    return () => {
      cancelled = true
      clearInterval(timer)
    }
  }, [])

  return { devices, error }
}
