import { describe, expect, it } from 'vitest'
import { evt } from '../test/fixtures'
import { EventSequencer } from './sequencer'

const e = (seq: number) => evt(seq, 'TaskUpdated', {})

describe('EventSequencer (FR-RT-005..007)', () => {
  it('applies contiguous events in order', () => {
    const s = new EventSequencer(10)
    expect(s.push(e(11)).ready.map((x) => x.seq)).toEqual([11])
    expect(s.push(e(12)).ready.map((x) => x.seq)).toEqual([12])
    expect(s.lastApplied).toBe(12)
  })

  it('drops duplicates and already-applied events', () => {
    const s = new EventSequencer(10)
    s.push(e(11))
    expect(s.push(e(11)).ready).toEqual([])
    expect(s.push(e(5)).ready).toEqual([])
  })

  it('buffers out-of-order events, reports the gap, and drains once it is filled', () => {
    const s = new EventSequencer(10)
    const r = s.push(e(13))
    expect(r.ready).toEqual([])
    expect(r.gap).toBe(true)
    expect(s.missingFrom).toBe(11)
    s.push(e(12))
    const filled = s.pushMany([e(11), e(12)])
    expect(filled.ready.map((x) => x.seq)).toEqual([11, 12, 13])
    expect(filled.gap).toBe(false)
  })

  it('reset after a snapshot reload discards buffered events the snapshot already contains', () => {
    const s = new EventSequencer(10)
    s.push(e(14))
    s.push(e(16))
    const r = s.reset(15)
    expect(r.ready.map((x) => x.seq)).toEqual([16])
    expect(s.lastApplied).toBe(16)
  })
})
