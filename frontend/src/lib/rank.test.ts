import { describe, expect, it } from 'vitest'
import golden from '../../../specs/12-concurrency/contracts/rank-golden.json'
import { compareRank, isValidRank, rankBetween } from './rank'

describe('rankBetween (port of Syncora.Domain.Rank)', () => {
  it.each(golden.cases)('matches the shared golden case %#', ({ before, after, expected }) => {
    expect(rankBetween(before, after)).toBe(expected)
  })

  it('always yields a valid rank strictly between the bounds, even after many inserts at the same spot', () => {
    let lo = 'a'
    const hi = 'b'
    for (let i = 0; i < 300; i++) {
      const r = rankBetween(lo, hi)
      expect(isValidRank(r)).toBe(true)
      expect(compareRank(lo, r)).toBe(-1)
      expect(compareRank(r, hi)).toBe(-1)
      lo = r
    }
  })

  it('rejects inverted or invalid bounds', () => {
    expect(() => rankBetween('b', 'a')).toThrow()
    expect(() => rankBetween('a0', null)).toThrow()
  })

  it('compares ordinally like collation "C" (uppercase before lowercase)', () => {
    expect(compareRank('Z', 'a')).toBe(-1)
  })
})
