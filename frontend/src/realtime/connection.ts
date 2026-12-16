import * as signalR from '@microsoft/signalr'
import { create } from 'zustand'
import type { EventEnvelope, Notification, PresenceUser } from '../lib/types'

/**
 * Single SignalR connection per tab (SPEC-RT §3). Zustand is used here because connection status and presence are
 * global, push-driven client state shared by unrelated components (header indicator, board, task drawer).
 */
export type ConnectionStatus = 'connecting' | 'connected' | 'reconnecting' | 'offline'

interface RealtimeState {
  status: ConnectionStatus
  presence: Record<string, PresenceUser[]>
  viewers: Record<string, PresenceUser[]>
}

/** Stable empty list for selectors: returning a fresh [] from a selector would re-render forever (zustand v5). */
export const NO_USERS: PresenceUser[] = []

export const useRealtime = create<RealtimeState>(() => ({ status: 'offline', presence: {}, viewers: {} }))

type EventListener = (evt: EventEnvelope) => void
type Listener<T> = (value: T) => void

const eventListeners = new Map<string, Set<EventListener>>()
const resyncListeners = new Set<Listener<void>>()
const notificationListeners = new Set<Listener<Notification>>()
const notificationsReadListeners = new Set<Listener<unknown>>()
const revokedListeners = new Set<Listener<string>>()
const joined = new Map<string, number>() // projectId → refcount
let connection: signalR.HubConnection | null = null
let starting: Promise<void> | null = null
let heartbeat: ReturnType<typeof setInterval> | null = null
let currentView: { board: string | null; task: string | null } = { board: null, task: null }

const set = useRealtime.setState

function build() {
  const conn = new signalR.HubConnectionBuilder()
    .withUrl('/hubs/collab', { withCredentials: true })
    // Backoff with jitter; after the schedule is exhausted we keep retrying every 30 s (FR-RT-008).
    .withAutomaticReconnect({
      nextRetryDelayInMilliseconds: (ctx) => {
        const base = [0, 1000, 2000, 5000, 10000, 20000][ctx.previousRetryCount] ?? 30000
        return base + Math.floor(Math.random() * 500)
      },
    })
    .configureLogging(signalR.LogLevel.Warning)
    .build()

  conn.on('event', (evt: EventEnvelope) => eventListeners.get(evt.projectId)?.forEach((l) => l(evt)))
  conn.on('presence', (msg: { projectId: string; users: PresenceUser[] }) =>
    set((s) => ({ presence: { ...s.presence, [msg.projectId]: msg.users } })),
  )
  conn.on('viewers', (msg: { scope: string; id: string; users: PresenceUser[] }) =>
    set((s) => ({ viewers: { ...s.viewers, [`${msg.scope}:${msg.id}`]: msg.users } })),
  )
  conn.on('notification', (n: Notification) => notificationListeners.forEach((l) => l(n)))
  conn.on('notificationsRead', (m: unknown) => notificationsReadListeners.forEach((l) => l(m)))
  conn.on('accessRevoked', (m: { projectId: string }) => {
    joined.delete(m.projectId)
    revokedListeners.forEach((l) => l(m.projectId))
  })

  conn.onreconnecting(() => set({ status: navigator.onLine ? 'reconnecting' : 'offline' }))
  conn.onreconnected(async () => {
    set({ status: 'connected' })
    await rejoinAll()
    resyncListeners.forEach((l) => l())
  })
  conn.onclose(() => {
    set({ status: 'offline' })
    // Automatic reconnect gave up (or the server closed us): retry from scratch.
    setTimeout(() => void ensureStarted().catch(() => undefined), 5000)
  })
  return conn
}

async function rejoinAll() {
  for (const projectId of joined.keys()) {
    try {
      const res = await connection!.invoke<{ presence: PresenceUser[] }>('JoinProject', projectId)
      set((s) => ({ presence: { ...s.presence, [projectId]: res.presence } }))
    } catch {
      joined.delete(projectId)
      revokedListeners.forEach((l) => l(projectId))
    }
  }
  if (currentView.board) await connection!.invoke('ViewBoard', currentView.board).catch(() => undefined)
  if (currentView.task) await connection!.invoke('ViewTask', currentView.task).catch(() => undefined)
}

// The browser knows about network loss long before SignalR's keep-alive timeout (~30 s): reflect it immediately so the
// user never believes changes are syncing while offline, and resync as soon as the network is back (FR-RT-008/009).
if (typeof window !== 'undefined') {
  window.addEventListener('offline', () => set({ status: 'offline' }))
  window.addEventListener('online', () => {
    if (connection?.state === signalR.HubConnectionState.Connected) {
      set({ status: 'connected' })
      resyncListeners.forEach((l) => l()) // catch-up is idempotent: events applied twice are dropped by seq
    } else if (connection) void ensureStarted().catch(() => undefined)
  })
}

export async function ensureStarted() {
  if (!connection) connection = build()
  if (connection.state === signalR.HubConnectionState.Connected) return
  if (starting) return starting
  set({ status: 'connecting' })
  starting = connection
    .start()
    .then(async () => {
      set({ status: 'connected' })
      await rejoinAll()
      resyncListeners.forEach((l) => l())
      heartbeat ??= setInterval(() => {
        if (connection?.state === signalR.HubConnectionState.Connected)
          void connection.invoke('Heartbeat').catch(() => undefined)
      }, 20000)
    })
    .catch((e) => {
      set({ status: 'offline' })
      setTimeout(() => void ensureStarted().catch(() => undefined), 3000)
      throw e
    })
    .finally(() => {
      starting = null
    })
  return starting
}

export async function stopConnection() {
  joined.clear()
  if (heartbeat) clearInterval(heartbeat)
  heartbeat = null
  const c = connection
  connection = null
  await c?.stop()
  set({ status: 'offline', presence: {}, viewers: {} })
}

/** Joins the project group (server re-checks access) and returns the server's current seq. */
export async function joinProject(projectId: string): Promise<number> {
  await ensureStarted()
  const res = await connection!.invoke<{ currentSeq: number; presence: PresenceUser[] }>('JoinProject', projectId)
  joined.set(projectId, (joined.get(projectId) ?? 0) + 1)
  set((s) => ({ presence: { ...s.presence, [projectId]: res.presence } }))
  return res.currentSeq
}

export async function leaveProject(projectId: string) {
  const n = (joined.get(projectId) ?? 0) - 1
  if (n > 0) return void joined.set(projectId, n)
  joined.delete(projectId)
  if (connection?.state === signalR.HubConnectionState.Connected)
    await connection.invoke('LeaveProject', projectId).catch(() => undefined)
}

export async function viewBoard(boardId: string | null) {
  currentView = { ...currentView, board: boardId }
  if (connection?.state === signalR.HubConnectionState.Connected)
    await connection.invoke('ViewBoard', boardId).catch(() => undefined)
}

export async function viewTask(taskId: string | null) {
  currentView = { ...currentView, task: taskId }
  if (connection?.state === signalR.HubConnectionState.Connected)
    await connection.invoke('ViewTask', taskId).catch(() => undefined)
}

function subscribe<T>(set: Set<Listener<T>>, l: Listener<T>) {
  set.add(l)
  return () => void set.delete(l)
}

export function onProjectEvent(projectId: string, l: EventListener) {
  let s = eventListeners.get(projectId)
  if (!s) eventListeners.set(projectId, (s = new Set()))
  s.add(l)
  return () => void s.delete(l)
}
export const onResync = (l: Listener<void>) => subscribe(resyncListeners, l)
export const onNotification = (l: Listener<Notification>) => subscribe(notificationListeners, l)
export const onNotificationsRead = (l: Listener<unknown>) => subscribe(notificationsReadListeners, l)
export const onAccessRevoked = (l: Listener<string>) => subscribe(revokedListeners, l)
