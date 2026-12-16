import * as Dropdown from '@radix-ui/react-dropdown-menu'
import clsx from 'clsx'
import { useEffect } from 'react'
import { Link, Navigate, Outlet, useLocation, useNavigate } from 'react-router'
import { Avatar, Spinner } from '../components/ui'
import { useLogout, useMe } from '../features/auth/auth'
import { NotificationsBell } from '../features/notifications/NotificationsBell'
import { ensureStarted, useRealtime, type ConnectionStatus } from '../realtime/connection'

const statusText: Record<ConnectionStatus, string> = {
  connected: 'Conectado — alterações em tempo real',
  connecting: 'Conectando…',
  reconnecting: 'Reconectando… suas alterações serão sincronizadas',
  offline: 'Sem conexão em tempo real',
}

export function ConnectionIndicator() {
  const status = useRealtime((s) => s.status)
  return (
    <div className="flex items-center gap-2 rounded-full bg-white/15 px-2.5 py-1 text-xs text-white" role="status" aria-live="polite" data-testid="connection-status" data-status={status}>
      <span
        className={clsx(
          'size-2 rounded-full',
          status === 'connected' && 'bg-emerald-500',
          (status === 'connecting' || status === 'reconnecting') && 'animate-pulse bg-amber-500',
          status === 'offline' && 'bg-red-500',
        )}
        aria-hidden="true"
      />
      <span className="hidden sm:inline" aria-hidden="true">{status === 'connected' ? 'Ao vivo' : null}</span>
      <span className={status === 'connected' ? 'sr-only' : undefined}>{statusText[status]}</span>
    </div>
  )
}

/** Authenticated shell: guards the route, starts realtime, renders the header. */
export function AppLayout() {
  const me = useMe()
  const location = useLocation()
  const navigate = useNavigate()
  const logout = useLogout()

  useEffect(() => {
    if (me.data) void ensureStarted().catch(() => undefined)
  }, [me.data])

  if (me.isLoading) return <Spinner className="m-auto mt-24 size-6" />
  if (!me.data) return <Navigate to={`/login?next=${encodeURIComponent(location.pathname + location.search)}`} replace />

  const user = me.data
  return (
    <div className="flex h-full flex-col">
      <a href="#main" className="sr-only focus:not-sr-only focus:absolute focus:left-2 focus:top-2 focus:z-50 focus:rounded focus:bg-white focus:px-3 focus:py-2">
        Pular para o conteúdo
      </a>
      <header className="flex h-14 shrink-0 items-center gap-4 bg-gradient-to-r from-brand-700 via-violet-600 to-fuchsia-600 px-4 text-white shadow-md shadow-violet-900/10">
        <Link to="/" className="flex items-center gap-2 font-semibold tracking-tight">
          <span className="flex size-8 items-center justify-center rounded-lg bg-white shadow-sm">
            <img src="/favicon.svg" alt="" className="size-5" />
          </span>
          Syncora
        </Link>
        {user.orgs.length > 1 && (
          <select
            aria-label="Organização"
            className="h-8 rounded-md border border-white/30 bg-white/15 px-2 text-sm text-white [&>option]:text-slate-900"
            value={location.pathname.startsWith('/o/') ? location.pathname.split('/')[2] : ''}
            onChange={(e) => navigate(`/o/${e.target.value}`)}
          >
            <option value="" disabled>
              Organizações
            </option>
            {user.orgs.map((o) => (
              <option key={o.id} value={o.id}>
                {o.name}
              </option>
            ))}
          </select>
        )}
        <div className="ml-auto flex items-center gap-3">
          <ConnectionIndicator />
          <NotificationsBell />
          <Dropdown.Root>
            <Dropdown.Trigger className="rounded-full ring-2 ring-white/60" aria-label={`Menu do usuário ${user.displayName}`}>
              <Avatar name={user.displayName} color={user.avatarColor} />
            </Dropdown.Trigger>
            <Dropdown.Portal>
              <Dropdown.Content align="end" sideOffset={6} className="z-50 min-w-48 rounded-lg border border-slate-200 bg-white p-1 shadow-lg dark:border-slate-800 dark:bg-slate-900">
                <div className="px-2 py-1.5 text-xs text-slate-500">{user.email}</div>
                <Dropdown.Item
                  className="cursor-pointer rounded px-2 py-1.5 text-sm outline-none data-highlighted:bg-slate-100 dark:data-highlighted:bg-slate-800"
                  onSelect={async () => {
                    await logout()
                    navigate('/login')
                  }}
                >
                  Sair
                </Dropdown.Item>
              </Dropdown.Content>
            </Dropdown.Portal>
          </Dropdown.Root>
        </div>
      </header>
      <main id="main" className="min-h-0 flex-1">
        <Outlet />
      </main>
    </div>
  )
}
