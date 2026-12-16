import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { api, ApiError } from './api'

const json = (status: number, body: unknown, headers: Record<string, string> = {}) =>
  new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json', ...headers } })

describe('api client', () => {
  const fetchMock = vi.fn<typeof fetch>()
  beforeEach(() => {
    document.cookie = 'XSRF-TOKEN=tok'
    vi.stubGlobal('fetch', fetchMock)
    vi.useFakeTimers({ shouldAdvanceTime: true })
  })
  afterEach(() => {
    fetchMock.mockReset()
    vi.unstubAllGlobals()
    vi.useRealTimers()
  })

  it('sends XSRF header and an Idempotency-Key on mutations', async () => {
    fetchMock.mockResolvedValueOnce(json(201, { ok: true }))
    await api.post('/api/x', { a: 1 })
    const headers = fetchMock.mock.calls[0][1]!.headers as Record<string, string>
    expect(headers['X-XSRF-TOKEN']).toBe('tok')
    expect(headers['Idempotency-Key']).toMatch(/.+/)
  })

  it('retries transient failures reusing the SAME Idempotency-Key (FR-X-004)', async () => {
    fetchMock.mockResolvedValueOnce(json(503, { title: 'down', status: 503, code: 'X' })).mockResolvedValueOnce(json(200, { ok: 1 }))
    await api.post('/api/x', {})
    const k1 = (fetchMock.mock.calls[0][1]!.headers as Record<string, string>)['Idempotency-Key']
    const k2 = (fetchMock.mock.calls[1][1]!.headers as Record<string, string>)['Idempotency-Key']
    expect(k1).toBe(k2)
  })

  it('never retries definitive 4xx and exposes problem details', async () => {
    fetchMock.mockResolvedValueOnce(json(409, { title: 'conflict', status: 409, code: 'VERSION_CONFLICT', conflictingFields: ['title'] }))
    const err = await api.patch('/api/t', {}).catch((e) => e)
    expect(err).toBeInstanceOf(ApiError)
    expect((err as ApiError).code).toBe('VERSION_CONFLICT')
    expect((err as ApiError).problem.conflictingFields).toEqual(['title'])
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('maps network failures to NETWORK_ERROR after retries', async () => {
    fetchMock.mockRejectedValue(new TypeError('Failed to fetch'))
    const err = await api.post('/api/x', {}, { retries: 1 }).catch((e) => e)
    expect((err as ApiError).code).toBe('NETWORK_ERROR')
    expect(fetchMock).toHaveBeenCalledTimes(2)
  })
})
