import { beforeEach, describe, expect, it } from 'vitest'
import { snapshot, task } from '../../test/fixtures'
import { upsertTaskInSnapshot, usePendingOps, withPending } from './pendingOps'

describe('optimistic overlay (never show a rejected change as saved)', () => {
  beforeEach(() => usePendingOps.setState({ moves: {} }))

  it('draws the pending position on top of server state without mutating it', () => {
    const t = task({ columnId: 'c1', rank: 'V' })
    usePendingOps.getState().add({ opId: 'op1', taskId: t.id, columnId: 'c2', rank: 'k' })
    const shown = withPending([t], usePendingOps.getState().moves)
    expect(shown[0].columnId).toBe('c2')
    expect(t.columnId).toBe('c1')
  })

  it('settling removes the overlay so a rejected move snaps back to the server position', () => {
    const t = task({ columnId: 'c1' })
    usePendingOps.getState().add({ opId: 'op1', taskId: t.id, columnId: 'c2', rank: 'k' })
    usePendingOps.getState().settle(t.id, 'op1')
    expect(withPending([t], usePendingOps.getState().moves)[0].columnId).toBe('c1')
  })

  it('an older op settling does not remove a newer pending move of the same task', () => {
    const t = task()
    usePendingOps.getState().add({ opId: 'op1', taskId: t.id, columnId: 'c2', rank: 'k' })
    usePendingOps.getState().add({ opId: 'op2', taskId: t.id, columnId: 'c3', rank: 'k' })
    usePendingOps.getState().settle(t.id, 'op1')
    expect(usePendingOps.getState().moves[t.id]?.opId).toBe('op2')
  })

  it('confirmed server data is upserted by version', () => {
    const t = task({ version: 2 })
    const s = snapshot([t])
    expect(upsertTaskInSnapshot(s, { ...t, version: 1, title: 'old' })!.tasks[0].title).toBe(t.title)
    expect(upsertTaskInSnapshot(s, { ...t, version: 3, title: 'new' })!.tasks[0].title).toBe('new')
  })
})
