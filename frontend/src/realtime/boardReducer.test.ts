import { describe, expect, it } from 'vitest'
import { evt, snapshot, task } from '../test/fixtures'
import { applyEvent, boardColumns } from './boardReducer'

describe('applyEvent', () => {
  it('upserts a task from a newer event and advances seq', () => {
    const t = task({ title: 'old' })
    const next = applyEvent(snapshot([t]), evt(11, 'TaskUpdated', { task: { ...t, title: 'new', version: 2 } }))
    expect(next.tasks[0].title).toBe('new')
    expect(next.seq).toBe(11)
  })

  it('never lets a stale event overwrite newer local state', () => {
    const t = task({ title: 'confirmed', version: 3 })
    const next = applyEvent(snapshot([t]), evt(11, 'TaskUpdated', { task: { ...t, title: 'stale', version: 2 } }))
    expect(next.tasks[0].title).toBe('confirmed')
  })

  it('moves a task between columns and removes archived tasks', () => {
    const t = task()
    const moved = applyEvent(snapshot([t]), evt(11, 'TaskMoved', { task: { ...t, columnId: 'c2', version: 2 }, fromColumnId: 'c1' }))
    expect(moved.tasks[0].columnId).toBe('c2')
    const archived = applyEvent(moved, evt(12, 'TaskArchived', { task: { ...t, archivedAt: 'x', version: 3 } }))
    expect(archived.tasks).toHaveLength(0)
  })

  it('ignores tasks of other boards', () => {
    const t = task({ boardId: 'other' })
    expect(applyEvent(snapshot([]), evt(11, 'TaskCreated', { task: t })).tasks).toHaveLength(0)
  })

  it('applies rebalanced ranks and comment counters', () => {
    const a = task({ rank: 'V' })
    let s = applyEvent(snapshot([a]), evt(11, 'ColumnTasksRebalanced', { columnId: 'c1', ranks: [{ taskId: a.id, rank: 'X' }] }))
    expect(s.tasks[0].rank).toBe('X')
    s = applyEvent(s, evt(12, 'CommentAdded', { taskId: a.id, commentCount: 4, comment: {} }))
    expect(s.tasks[0].commentCount).toBe(4)
  })

  it('removes a member who left and keeps unknown events forward compatible', () => {
    const s = { ...snapshot(), members: [{ userId: 'u2', displayName: 'Bob', email: '', avatarColor: '#000', role: 'Editor' as const, via: 'project' }] }
    expect(applyEvent(s, evt(11, 'MemberLeftProject', { userId: 'u2' })).members).toHaveLength(0)
    expect(applyEvent(s, evt(12, 'SomethingNew', {})).seq).toBe(12)
  })
})

describe('boardColumns', () => {
  it('orders columns and tasks by rank, ordinally', () => {
    const tasks = [task({ title: 'b', rank: 'b' }), task({ title: 'Z', rank: 'Z' }), task({ title: 'in c2', columnId: 'c2' })]
    const cols = boardColumns(snapshot(tasks))
    expect(cols.map((c) => c.column.name)).toEqual(['A fazer', 'Em andamento', 'Concluído'])
    expect(cols[0].tasks.map((t) => t.title)).toEqual(['Z', 'b'])
    expect(cols[1].tasks).toHaveLength(1)
  })
})
