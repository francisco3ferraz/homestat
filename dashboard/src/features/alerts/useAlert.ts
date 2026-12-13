import { useEffect, useState } from 'react'
import { api, type Alert, type Notification } from '../../api/client'
import { useHomeData } from '../../home/context'

export type AlertLookup = { state: 'loading' } | { state: 'found'; alert: Alert } | { state: 'not-found' } | { state: 'failed' }

/**
 * One Alert: from the loaded home while the Alert log holds it, so it stays live, or else from the backend, which keeps
 * every Alert ever recorded. A Pending Alert cancelled while it is open leaves the log and comes back from the backend
 * as not found.
 */
export function useAlert(id: string): AlertLookup {
  const { alerts } = useHomeData()
  const logged = alerts?.find((a) => a.id === id)
  const [fetched, setFetched] = useState<{ id: string; lookup: AlertLookup }>()
  const needed = alerts !== undefined && logged === undefined

  useEffect(() => {
    if (!needed) return
    let stale = false
    api
      .GET('/api/alerts/{id}', { params: { path: { id } } })
      .then(({ data, response }) => {
        if (stale) return
        const lookup: AlertLookup = data ? { state: 'found', alert: data } : { state: response.status === 404 ? 'not-found' : 'failed' }
        setFetched({ id, lookup })
      })
      .catch(() => !stale && setFetched({ id, lookup: { state: 'failed' } }))
    return () => {
      stale = true
    }
  }, [needed, id])

  if (logged) return { state: 'found', alert: logged }
  return fetched?.id === id && needed ? fetched.lookup : { state: 'loading' }
}

/**
 * Every Notification an Alert sent, newest first, or undefined while loading, or null if they couldn't be loaded. The
 * backend has them all, even for an Alert older than the latest Notifications the home holds; the home's live copies
 * replace them as their delivery moves on, and add those sent since.
 */
export function useAlertNotifications(alertId: string): Notification[] | null | undefined {
  const { notifications } = useHomeData()
  const [fetched, setFetched] = useState<{ alertId: string; notifications: Notification[] | null }>()

  useEffect(() => {
    let stale = false
    api
      .GET('/api/notifications', { params: { query: { alertId, limit: 1000 } } })
      .then(({ data }) => !stale && setFetched({ alertId, notifications: data ?? null }))
      .catch(() => !stale && setFetched({ alertId, notifications: null }))
    return () => {
      stale = true
    }
  }, [alertId])

  if (fetched?.alertId !== alertId) return undefined
  if (fetched.notifications === null) return null
  const live = (notifications ?? []).filter((n) => n.alertId === alertId)
  const byId = new Map(fetched.notifications.map((n) => [n.id, n]))
  for (const n of live) byId.set(n.id, n)
  return [...byId.values()].sort((a, b) => Date.parse(b.queuedAt) - Date.parse(a.queuedAt))
}
