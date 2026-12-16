import type { BoardSnapshot, EventEnvelope, Task } from '../lib/types'

let n = 0
export function task(over: Partial<Task> = {}): Task {
  n++
  return {
    id: `00000000-0000-0000-0000-${String(n).padStart(12, '0')}`,
    projectId: 'p1',
    boardId: 'b1',
    columnId: 'c1',
    number: n,
    key: `SYN-${n}`,
    title: `Task ${n}`,
    description: null,
    priority: 'none',
    dueDate: null,
    rank: 'V',
    assigneeIds: [],
    labelIds: [],
    commentCount: 0,
    createdBy: 'u1',
    createdAt: '2026-12-15T00:00:00.000Z',
    updatedAt: '2026-12-15T00:00:00.000Z',
    completedAt: null,
    archivedAt: null,
    version: 1,
    fieldVersions: { title: 1, description: 1, priority: 1, dueDate: 1, position: 1 },
    ...over,
  }
}

export function snapshot(tasks: Task[] = [], seq = 10): BoardSnapshot {
  return {
    board: { id: 'b1', projectId: 'p1', name: 'Quadro', archivedAt: null, version: 1 },
    columns: [
      { id: 'c1', boardId: 'b1', name: 'A fazer', category: 'todo', rank: 'F', wipLimit: null, archivedAt: null, version: 1 },
      { id: 'c2', boardId: 'b1', name: 'Em andamento', category: 'in_progress', rank: 'V', wipLimit: null, archivedAt: null, version: 1 },
      { id: 'c3', boardId: 'b1', name: 'Concluído', category: 'done', rank: 'k', wipLimit: null, archivedAt: null, version: 1 },
    ],
    tasks,
    labels: [],
    members: [],
    project: { id: 'p1', orgId: 'o1', name: 'Syncora', key: 'SYN', description: null, createdAt: '', archivedAt: null, version: 1, keyLocked: true },
    myRole: 'Editor',
    seq,
    truncated: false,
  }
}

export function evt(seq: number, type: string, payload: Record<string, unknown>): EventEnvelope {
  return {
    eventId: `e${seq}`,
    type,
    version: 1,
    projectId: 'p1',
    seq,
    occurredAt: '2026-12-15T00:00:00.000Z',
    actor: { userId: 'u2', displayName: 'Bob' },
    resource: { type: 'Task', id: 'x', version: null },
    commandId: null,
    correlationId: null,
    payload,
  }
}
