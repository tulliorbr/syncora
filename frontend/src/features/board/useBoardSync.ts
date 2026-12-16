import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useRef, useState } from 'react'
import { api, isApiError } from '../../lib/api'
import type { BoardSnapshot, EventEnvelope, EventsPage } from '../../lib/types'
import { joinProject, leaveProject, onAccessRevoked, onProjectEvent, onResync, viewBoard } from '../../realtime/connection'
import { applyEvent } from '../../realtime/boardReducer'
import { EventSequencer } from '../../realtime/sequencer'

export const boardKey = (boardId: string) => ['board', boardId] as const

export type SyncState = 'loading' | 'live' | 'catching-up' | 'resyncing' | 'revoked'

/**
 * Keeps the board query in sync with the project's event stream (SPEC-RT §7):
 * join group → load snapshot (with its seq) → apply live events in seq order; on a gap or reconnect,
 * catch up via GET /events?afterSeq; on 410 (outside retention) reload the snapshot.
 */
export function useBoardSync(projectId: string, boardId: string) {
  const qc = useQueryClient()
  const [sync, setSync] = useState<SyncState>('loading')
  const sequencer = useRef<EventSequencer | null>(null)
  const early = useRef<EventEnvelope[]>([])
  const catching = useRef(false)

  const query = useQuery({
    queryKey: boardKey(boardId),
    queryFn: ({ signal }) => api.get<BoardSnapshot>(`/api/boards/${boardId}`, signal),
    staleTime: Infinity, // kept fresh by events, not by refetching
    refetchOnWindowFocus: false,
  })

  useEffect(() => {
    let disposed = false
    sequencer.current = null
    early.current = []

    const apply = (events: EventEnvelope[]) => {
      if (events.length === 0) return
      qc.setQueryData<BoardSnapshot>(boardKey(boardId), (s) => (s ? events.reduce(applyEvent, s) : s))
    }

    const reloadSnapshot = async () => {
      setSync('resyncing')
      const snap = await qc.fetchQuery({
        queryKey: boardKey(boardId),
        queryFn: () => api.get<BoardSnapshot>(`/api/boards/${boardId}`),
        staleTime: 0,
      })
      if (disposed) return
      const seq = sequencer.current
      if (seq) apply(seq.reset(snap.seq).ready)
      else sequencer.current = new EventSequencer(snap.seq)
    }

    const catchUp = async () => {
      const seq = sequencer.current
      if (!seq || catching.current) return
      catching.current = true
      setSync('catching-up')
      try {
        for (let guard = 0; guard < 50; guard++) {
          const page = await api.get<EventsPage>(`/api/projects/${projectId}/events?afterSeq=${seq.lastApplied}`)
          if (disposed) return
          apply(seq.pushMany(page.events).ready)
          if (!page.hasMore) break
        }
      } catch (e) {
        if (isApiError(e) && e.status === 410) await reloadSnapshot()
        else throw e
      } finally {
        catching.current = false
        if (!disposed) setSync('live')
      }
    }

    const onEvent = (evt: EventEnvelope) => {
      const seq = sequencer.current
      if (!seq) return void early.current.push(evt) // snapshot not loaded yet
      const { ready, gap } = seq.push(evt)
      apply(ready)
      if (gap) void catchUp().catch(() => undefined)
    }

    const offEvent = onProjectEvent(projectId, onEvent)
    const offResync = onResync(() => void catchUp().catch(() => undefined))
    // FR-RT-012: access removed while viewing → stop syncing and drop the cached board (no stale data kept).
    const offRevoked = onAccessRevoked((pid) => {
      if (pid !== projectId) return
      disposed = true
      qc.removeQueries({ queryKey: boardKey(boardId) })
      setSync('revoked')
    })

    void (async () => {
      try {
        await joinProject(projectId) // join first so nothing between snapshot and join is lost
        await viewBoard(boardId)
      } catch {
        /* offline: the snapshot still loads; resync will rejoin and catch up */
      }
      const snap = query.data ?? (await qc.ensureQueryData({ queryKey: boardKey(boardId), queryFn: () => api.get<BoardSnapshot>(`/api/boards/${boardId}`) }))
      if (disposed || !snap) return
      sequencer.current = new EventSequencer(snap.seq)
      const { ready, gap } = sequencer.current.pushMany(early.current)
      early.current = []
      apply(ready)
      setSync('live')
      // Always catch up once after joining: the cached snapshot may be older than the join.
      if (gap || query.data) void catchUp().catch(() => undefined)
    })().catch(() => setSync('live'))

    return () => {
      disposed = true
      offEvent()
      offResync()
      offRevoked()
      void viewBoard(null)
      void leaveProject(projectId)
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [projectId, boardId, qc])

  return { ...query, sync }
}
