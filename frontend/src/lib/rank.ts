// Port of Syncora.Domain.Rank.Between (ADR-006) — used only for the provisional position of an optimistic move.
// The server always assigns the authoritative rank.

export const DIGITS = '0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz'
const BASE = 62
const value = (c: string) => DIGITS.indexOf(c)

export function isValidRank(rank: string | null | undefined): rank is string {
  if (!rank || rank.endsWith('0')) return false
  for (const c of rank) if (value(c) < 0) return false
  return true
}

export function rankBetween(before: string | null, after: string | null): string {
  if (before !== null && !isValidRank(before)) throw new Error(`Invalid rank '${before}'`)
  if (after !== null && !isValidRank(after)) throw new Error(`Invalid rank '${after}'`)
  if (before !== null && after !== null && compareRank(before, after) >= 0) throw new Error(`'${before}' must be lower than '${after}'`)
  return midpoint(before ?? '', after)
}

function midpoint(a: string, b: string | null): string {
  if (b !== null) {
    let n = 0
    while (n < b.length && (n < a.length ? a[n] : '0') === b[n]) n++
    if (n > 0) return b.slice(0, n) + midpoint(n < a.length ? a.slice(n) : '', b.slice(n))
  }
  const digitA = a.length > 0 ? value(a[0]) : 0
  const digitB = b !== null ? value(b[0]) : BASE
  if (digitB - digitA > 1) return DIGITS[Math.floor((digitA + digitB + 1) / 2)]
  if (b !== null && b.length > 1) return b.slice(0, 1)
  return DIGITS[digitA] + midpoint(a.length > 0 ? a.slice(1) : '', null)
}

/** Ordinal comparison, identical to PostgreSQL collation "C" and C# string.CompareOrdinal. */
export const compareRank = (a: string, b: string) => (a < b ? -1 : a > b ? 1 : 0)
