import { useQuery, useQueryClient } from '@tanstack/react-query'
import { api, isApiError } from '../../lib/api'
import type { Me } from '../../lib/types'
import { stopConnection } from '../../realtime/connection'

export const meKey = ['me'] as const

export function useMe() {
  return useQuery({
    queryKey: meKey,
    queryFn: async ({ signal }) => {
      try {
        return await api.get<Me>('/api/me', signal)
      } catch (e) {
        if (isApiError(e) && e.status === 401) return null
        throw e
      }
    },
    staleTime: 60_000,
  })
}

export function useLogout() {
  const qc = useQueryClient()
  return async () => {
    await api.post('/api/auth/logout').catch(() => undefined)
    await stopConnection()
    qc.clear()
    qc.setQueryData(meKey, null)
  }
}

export const homeFor = (me: Me) => {
  if (me.orgs.length === 0) return '/onboarding'
  const org = me.orgs.find((o) => o.id === me.lastOrgId) ?? me.orgs[0]
  return `/o/${org.id}`
}
