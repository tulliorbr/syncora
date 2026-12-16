// HTTP client (SPEC-ARCH §5): same-origin cookie session, antiforgery header, Idempotency-Key on every mutation,
// RFC 9457 problem details surfaced as ApiError, and safe retry of transient failures with the SAME key (FR-X-004).

export interface Problem {
  type?: string
  title: string
  status: number
  code: string
  traceId?: string
  errors?: Record<string, string[]>
  [ext: string]: unknown
}

export class ApiError extends Error {
  readonly status: number
  readonly code: string
  readonly problem: Problem

  constructor(problem: Problem) {
    super(problem.title)
    this.status = problem.status
    this.code = problem.code
    this.problem = problem
  }

  /** Transient errors may be retried with the same Idempotency-Key; definitive 4xx never are. */
  get transient() {
    return this.status === 0 || this.status === 429 || this.status >= 500
  }
}

export const isApiError = (e: unknown): e is ApiError => e instanceof ApiError

function readCookie(name: string) {
  const m = document.cookie.match(new RegExp(`(?:^|; )${name}=([^;]*)`))
  return m ? decodeURIComponent(m[1]) : null
}

export const newKey = () => crypto.randomUUID()

type Method = 'GET' | 'POST' | 'PATCH' | 'PUT' | 'DELETE'

export interface RequestOptions {
  body?: unknown
  idempotencyKey?: string
  signal?: AbortSignal
  /** Retries of transient failures (network, 5xx, 429). Mutations reuse the same key. */
  retries?: number
}

const sleep = (ms: number) => new Promise((r) => setTimeout(r, ms))

async function ensureXsrf() {
  if (!readCookie('XSRF-TOKEN')) await fetch('/api/auth/antiforgery', { credentials: 'same-origin' })
}

export async function request<T>(method: Method, url: string, opts: RequestOptions = {}): Promise<T> {
  const mutation = method !== 'GET'
  const key = mutation ? (opts.idempotencyKey ?? newKey()) : undefined
  const maxRetries = opts.retries ?? (mutation ? 2 : 1)
  if (mutation) await ensureXsrf()

  for (let attempt = 0; ; attempt++) {
    let res: Response
    try {
      const headers: Record<string, string> = { Accept: 'application/json' }
      if (opts.body !== undefined) headers['Content-Type'] = 'application/json'
      if (mutation) {
        headers['X-XSRF-TOKEN'] = readCookie('XSRF-TOKEN') ?? ''
        headers['Idempotency-Key'] = key!
      }
      res = await fetch(url, {
        method,
        headers,
        credentials: 'same-origin',
        body: opts.body !== undefined ? JSON.stringify(opts.body) : undefined,
        signal: opts.signal,
      })
    } catch (e) {
      if ((e as Error).name === 'AbortError') throw e
      if (attempt < maxRetries) {
        await sleep(300 * 2 ** attempt)
        continue
      }
      throw new ApiError({ title: 'Sem conexão com o servidor.', status: 0, code: 'NETWORK_ERROR' })
    }

    if (res.ok) {
      if (res.status === 204) return undefined as T
      const text = await res.text()
      return (text ? JSON.parse(text) : undefined) as T
    }

    const problem = await parseProblem(res)
    const err = new ApiError(problem)
    if (err.transient && attempt < maxRetries) {
      const retryAfter = Number(res.headers.get('Retry-After'))
      await sleep(Number.isFinite(retryAfter) && retryAfter > 0 ? retryAfter * 1000 : 300 * 2 ** attempt)
      continue
    }
    throw err
  }
}

async function parseProblem(res: Response): Promise<Problem> {
  try {
    const p = (await res.json()) as Problem
    return { ...p, status: p.status ?? res.status, code: p.code ?? `HTTP_${res.status}`, title: p.title ?? res.statusText }
  } catch {
    return { status: res.status, code: `HTTP_${res.status}`, title: res.statusText || 'Erro inesperado.' }
  }
}

export const api = {
  get: <T>(url: string, signal?: AbortSignal) => request<T>('GET', url, { signal }),
  post: <T>(url: string, body: unknown = {}, opts: Omit<RequestOptions, 'body'> = {}) => request<T>('POST', url, { ...opts, body }),
  patch: <T>(url: string, body: unknown, opts: Omit<RequestOptions, 'body'> = {}) => request<T>('PATCH', url, { ...opts, body }),
  put: <T>(url: string, opts: RequestOptions = {}) => request<T>('PUT', url, opts),
  del: <T>(url: string, opts: RequestOptions = {}) => request<T>('DELETE', url, opts),
}

/** User-facing message for an error (never claims success; SPEC-UX). */
export function errorMessage(e: unknown): string {
  if (isApiError(e)) {
    if (e.problem.errors) return Object.values(e.problem.errors).flat()[0] ?? e.message
    return e.message
  }
  return 'Algo deu errado. Tente novamente.'
}
