import type { EventEnvelope } from '../lib/types'

/**
 * Per-project in-order delivery (SPEC-RT §7, FR-RT-005..007).
 * - seq <= lastApplied  → duplicate, dropped (idempotent re-delivery after reconnect/catch-up).
 * - seq == lastApplied+1 → applied, then any contiguous buffered events are drained.
 * - seq >  lastApplied+1 → buffered; a gap is reported so the caller runs catch-up via GET /events.
 */
export class EventSequencer {
  private buffer = new Map<number, EventEnvelope>()
  private _lastApplied: number

  constructor(lastApplied: number) {
    this._lastApplied = lastApplied
  }

  get lastApplied() {
    return this._lastApplied
  }

  get hasGap() {
    return this.buffer.size > 0
  }

  /** Lowest missing seq when there is a gap (for catch-up), else null. */
  get missingFrom(): number | null {
    return this.buffer.size > 0 ? this._lastApplied + 1 : null
  }

  push(evt: EventEnvelope): { ready: EventEnvelope[]; gap: boolean } {
    if (evt.seq <= this._lastApplied || this.buffer.has(evt.seq)) return { ready: [], gap: this.hasGap }
    this.buffer.set(evt.seq, evt)
    const ready = this.drain()
    return { ready, gap: this.hasGap }
  }

  /** Feed events obtained via catch-up (any order, may overlap with live ones). */
  pushMany(events: EventEnvelope[]) {
    for (const e of events) if (e.seq > this._lastApplied) this.buffer.set(e.seq, e)
    return { ready: this.drain(), gap: this.hasGap }
  }

  /** After a full snapshot reload (e.g. 410), restart from the snapshot's seq and keep only newer buffered events. */
  reset(seq: number) {
    this._lastApplied = seq
    for (const k of [...this.buffer.keys()]) if (k <= seq) this.buffer.delete(k)
    return { ready: this.drain(), gap: this.hasGap }
  }

  private drain() {
    const ready: EventEnvelope[] = []
    let next = this.buffer.get(this._lastApplied + 1)
    while (next) {
      this.buffer.delete(next.seq)
      ready.push(next)
      this._lastApplied = next.seq
      next = this.buffer.get(this._lastApplied + 1)
    }
    return ready
  }
}
