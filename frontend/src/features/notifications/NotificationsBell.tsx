import * as Popover from '@radix-ui/react-popover'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect } from 'react'
import { useNavigate } from 'react-router'
import { toast } from 'sonner'
import { Button } from '../../components/ui'
import { api } from '../../lib/api'
import type { Notification, Page } from '../../lib/types'
import { onNotification, onNotificationsRead, onResync } from '../../realtime/connection'

const listKey = ['notifications'] as const
const countKey = ['notifications', 'unread-count'] as const

export function describe(n: Notification) {
  const who = n.data.actorName ?? 'Alguém'
  const task = n.data.taskKey ? `${n.data.taskKey} ${n.data.taskTitle ?? ''}`.trim() : ''
  switch (n.type) {
    case 'Mentioned':
      return `${who} mencionou você em ${task}`
    case 'TaskAssigned':
      return `${who} atribuiu ${task} a você`
    case 'CommentOnAssignedTask':
      return `${who} comentou em ${task}`
    case 'AddedToProject':
      return `${who} adicionou você ao projeto ${n.data.projectName ?? n.data.projectKey ?? ''}`
    default:
      return 'Nova notificação'
  }
}

export function NotificationsBell() {
  const qc = useQueryClient()
  const navigate = useNavigate()
  const count = useQuery({ queryKey: countKey, queryFn: () => api.get<{ count: number }>('/api/notifications/unread-count') })
  const list = useQuery({ queryKey: listKey, queryFn: () => api.get<Page<Notification>>('/api/notifications?limit=20'), enabled: false })

  useEffect(() => {
    const refresh = () => {
      void qc.invalidateQueries({ queryKey: countKey })
      void qc.invalidateQueries({ queryKey: listKey })
    }
    const offN = onNotification((n) => {
      refresh()
      toast(describe(n), n.data.excerpt ? { description: n.data.excerpt } : undefined)
    })
    const offRead = onNotificationsRead(refresh)
    const offResync = onResync(refresh)
    return () => {
      offN()
      offRead()
      offResync()
    }
  }, [qc])

  const unread = count.data?.count ?? 0

  const open = async (n: Notification) => {
    if (!n.readAt) {
      await api.post(`/api/notifications/${n.id}/read`).catch(() => undefined)
      void qc.invalidateQueries({ queryKey: countKey })
      void qc.invalidateQueries({ queryKey: listKey })
    }
    if (n.data.taskId && n.data.projectId) navigate(`/p/${n.data.projectId}?task=${n.data.taskId}`)
    else if (n.data.projectId) navigate(`/p/${n.data.projectId}`)
  }

  const readAll = async () => {
    const newest = list.data?.items[0]?.createdAt
    await api.post('/api/notifications/read-all', { upTo: newest ?? new Date().toISOString() })
    void qc.invalidateQueries({ queryKey: countKey })
    void qc.invalidateQueries({ queryKey: listKey })
  }

  return (
    <Popover.Root onOpenChange={(o) => o && void list.refetch()}>
      <Popover.Trigger asChild>
        <button
          className="relative inline-flex size-9 items-center justify-center rounded-full text-white hover:bg-white/15"
          aria-label={unread > 0 ? `Notificações: ${unread} não lidas` : 'Notificações'}
        >
          <svg className="size-5" fill="none" viewBox="0 0 24 24" stroke="currentColor" strokeWidth={1.8} aria-hidden="true">
            <path strokeLinecap="round" strokeLinejoin="round" d="M14.857 17.082a23.848 23.848 0 0 0 5.454-1.31A8.967 8.967 0 0 1 18 9.75V9A6 6 0 0 0 6 9v.75a8.967 8.967 0 0 1-2.312 6.022c1.733.64 3.56 1.085 5.455 1.31m5.714 0a24.255 24.255 0 0 1-5.714 0m5.714 0a3 3 0 1 1-5.714 0" />
          </svg>
          {unread > 0 && (
            <span className="absolute -right-0.5 -top-0.5 min-w-4 rounded-full bg-red-600 px-1 text-[10px] font-semibold leading-4 text-white" aria-hidden="true">
              {unread > 99 ? '99+' : unread}
            </span>
          )}
        </button>
      </Popover.Trigger>
      <Popover.Portal>
        <Popover.Content align="end" sideOffset={6} className="z-50 w-96 rounded-xl border border-slate-200 bg-white shadow-lg dark:border-slate-800 dark:bg-slate-900">
          <div className="flex items-center justify-between border-b border-slate-200 px-4 py-2.5 dark:border-slate-800">
            <h2 className="text-sm font-semibold">Notificações</h2>
            <Button variant="ghost" size="sm" onClick={readAll} disabled={unread === 0}>
              Marcar todas como lidas
            </Button>
          </div>
          <ul className="max-h-96 overflow-y-auto" aria-label="Lista de notificações">
            {list.isLoading && <li className="p-4 text-sm text-slate-500">Carregando…</li>}
            {list.data?.items.length === 0 && <li className="p-4 text-sm text-slate-500">Nada por aqui.</li>}
            {list.data?.items.map((n) => (
              <li key={n.id}>
                <button
                  onClick={() => void open(n)}
                  className="flex w-full gap-3 px-4 py-3 text-left hover:bg-slate-50 dark:hover:bg-slate-800"
                >
                  <span className={`mt-1.5 size-2 shrink-0 rounded-full ${n.readAt ? 'bg-transparent' : 'bg-brand-500'}`} aria-hidden="true" />
                  <span className="min-w-0">
                    <span className="block text-sm">{describe(n)}</span>
                    {n.data.excerpt && <span className="mt-0.5 block truncate text-xs text-slate-500">{n.data.excerpt}</span>}
                    <span className="mt-0.5 block text-xs text-slate-400">
                      {new Date(n.createdAt).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' })} {!n.readAt && <span className="sr-only">(não lida)</span>}
                    </span>
                  </span>
                </button>
              </li>
            ))}
          </ul>
        </Popover.Content>
      </Popover.Portal>
    </Popover.Root>
  )
}
