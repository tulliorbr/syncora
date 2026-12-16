import { create } from 'zustand'
import type { BoardSnapshot, Task } from '../../lib/types'

/**
 * Optimistic overlay for in-flight task moves (SPEC-UX: "não apresentar como salva uma alteração que o servidor
 * rejeitou"). Server state (the query cache, fed by events and responses) is never mutated optimistically: the overlay
 * is drawn on top and simply removed on failure, so a rejected move snaps back without any manual rollback.
 */
export interface PendingMove {
  opId: string
  taskId: string
  columnId: string
  rank: string
}

interface PendingState {
  moves: Record<string, PendingMove> // by taskId (latest wins)
  add: (m: PendingMove) => void
  settle: (taskId: string, opId: string) => void
}

export const usePendingOps = create<PendingState>((set) => ({
  moves: {},
  add: (m) => set((s) => ({ moves: { ...s.moves, [m.taskId]: m } })),
  settle: (taskId, opId) =>
    set((s) => {
      if (s.moves[taskId]?.opId !== opId) return s // a newer move of the same task is still pending
      const { [taskId]: _removed, ...rest } = s.moves
      return { moves: rest }
    }),
}))

/** Server tasks with pending moves overlaid. */
export function withPending(tasks: Task[], moves: Record<string, PendingMove>): Task[] {
  if (Object.keys(moves).length === 0) return tasks
  return tasks.map((t) => {
    const m = moves[t.id]
    return m ? { ...t, columnId: m.columnId, rank: m.rank } : t
  })
}

export const isPending = (moves: Record<string, PendingMove>, taskId: string) => taskId in moves

export function upsertTaskInSnapshot(s: BoardSnapshot | undefined, task: Task): BoardSnapshot | undefined {
  if (!s) return s
  const current = s.tasks.find((t) => t.id === task.id)
  if (current && current.version >= task.version) return s
  const others = s.tasks.filter((t) => t.id !== task.id)
  return { ...s, tasks: task.archivedAt || task.boardId !== s.board.id ? others : [...others, task] }
}
