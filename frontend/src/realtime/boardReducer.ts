import { compareRank } from '../lib/rank'
import type { BoardSnapshot, Column, EventEnvelope, Label, Member, Project, Task } from '../lib/types'

/**
 * Applies a domain event to a board snapshot (SPEC-RT §8). Events carry full DTOs, so applying is an upsert guarded by
 * entity version: a stale or duplicate event never overwrites newer local state. Pure function → unit tested.
 */
export function applyEvent(state: BoardSnapshot, evt: EventEnvelope): BoardSnapshot {
  const p = evt.payload as Record<string, unknown>
  const next = { ...state, seq: Math.max(state.seq, evt.seq) }

  switch (evt.type) {
    case 'TaskCreated':
    case 'TaskUpdated':
    case 'TaskMoved':
    case 'TaskAssigneesChanged':
    case 'TaskLabelsChanged':
    case 'TaskRestored':
      return { ...next, tasks: upsertTask(state.tasks, p.task as Task, state.board.id) }
    case 'TaskArchived': {
      const t = p.task as Task
      return { ...next, tasks: state.tasks.filter((x) => x.id !== t.id) }
    }
    case 'ColumnTasksRebalanced': {
      const ranks = new Map((p.ranks as { taskId: string; rank: string }[]).map((r) => [r.taskId, r.rank]))
      return { ...next, tasks: state.tasks.map((t) => (ranks.has(t.id) ? { ...t, rank: ranks.get(t.id)! } : t)) }
    }
    case 'ColumnCreated':
    case 'ColumnUpdated':
    case 'ColumnReordered':
    case 'ColumnRestored':
    case 'ColumnArchived': {
      const column = p.column as Column
      if (column.boardId !== state.board.id) return next
      let tasks = state.tasks
      if (evt.type === 'ColumnUpdated' && p.completedAtRecomputed) {
        const done = column.category === 'done'
        tasks = tasks.map((t) =>
          t.columnId === column.id ? { ...t, completedAt: done ? (t.completedAt ?? (p.completedAt as string | null)) : null } : t,
        )
      }
      return { ...next, columns: upsertByVersion(state.columns, column), tasks }
    }
    case 'CommentAdded':
    case 'CommentEdited':
    case 'CommentDeleted': {
      const taskId = p.taskId as string
      const count = p.commentCount as number
      return { ...next, tasks: state.tasks.map((t) => (t.id === taskId ? { ...t, commentCount: count } : t)) }
    }
    case 'LabelCreated':
    case 'LabelUpdated':
    case 'LabelArchived': {
      const label = p.label as Label
      const labels = state.labels.some((l) => l.id === label.id)
        ? state.labels.map((l) => (l.id === label.id ? label : l))
        : [...state.labels, label]
      return { ...next, labels }
    }
    case 'MemberJoinedProject':
    case 'MemberRoleChanged': {
      const member = p.member as Member
      const members = state.members.some((m) => m.userId === member.userId)
        ? state.members.map((m) => (m.userId === member.userId ? member : m))
        : [...state.members, member]
      return { ...next, members }
    }
    case 'MemberLeftProject':
      return { ...next, members: state.members.filter((m) => m.userId !== (p.userId as string)) }
    case 'BoardRenamed':
    case 'BoardArchived':
    case 'BoardRestored': {
      const board = p.board as BoardSnapshot['board']
      return board.id === state.board.id && board.version > state.board.version ? { ...next, board } : next
    }
    case 'ProjectUpdated':
    case 'ProjectArchived':
    case 'ProjectRestored': {
      const project = p.project as Project
      return project.version > state.project.version ? { ...next, project } : next
    }
    default:
      return next // unknown/other-board events still advance seq (forward compatible, SPEC-RT §6.3)
  }
}

function upsertTask(tasks: Task[], incoming: Task, boardId: string): Task[] {
  const current = tasks.find((t) => t.id === incoming.id)
  if (current && current.version >= incoming.version) return tasks
  const others = tasks.filter((t) => t.id !== incoming.id)
  if (incoming.boardId !== boardId || incoming.archivedAt) return others
  return [...others, incoming]
}

function upsertByVersion<T extends { id: string; version: number }>(items: T[], incoming: T): T[] {
  const current = items.find((x) => x.id === incoming.id)
  if (current && current.version >= incoming.version) return items
  return current ? items.map((x) => (x.id === incoming.id ? incoming : x)) : [...items, incoming]
}

/** Active columns in board order, each with its active tasks sorted by rank (ordinal, like the server). */
export function boardColumns(state: Pick<BoardSnapshot, 'columns' | 'tasks'>) {
  return state.columns
    .filter((c) => !c.archivedAt)
    .sort((a, b) => compareRank(a.rank, b.rank))
    .map((column) => ({
      column,
      tasks: state.tasks
        .filter((t) => t.columnId === column.id && !t.archivedAt)
        .sort((a, b) => compareRank(a.rank, b.rank) || compareRank(a.id, b.id)),
    }))
}
