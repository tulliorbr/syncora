import * as Dialog from '@radix-ui/react-dialog'
import * as Popover from '@radix-ui/react-popover'
import { useInfiniteQuery, useQueryClient } from '@tanstack/react-query'
import clsx from 'clsx'
import { Fragment, useEffect, useRef, useState, type ReactNode } from 'react'
import { toast } from 'sonner'
import { Avatar, AvatarStack, Button, Input, Modal, Textarea } from '../../components/ui'
import { api, errorMessage, isApiError } from '../../lib/api'
import { can, type BoardSnapshot, type Comment, type Member, type Mutation, type Page, type Priority, type Task, type TaskField } from '../../lib/types'
import { NO_USERS, onProjectEvent, useRealtime, viewTask } from '../../realtime/connection'
import { useMe } from '../auth/auth'
import { priorityLabel } from './BoardPage'
import { upsertTaskInSnapshot } from './pendingOps'
import { boardKey } from './useBoardSync'

type EditableField = Exclude<TaskField, 'position'>
type FieldValue = string | null

interface Conflict {
  field: EditableField
  mine: FieldValue
  theirs: FieldValue
  by: string | null
  current: Task
}

const fieldLabel: Record<EditableField, string> = { title: 'Título', description: 'Descrição', priority: 'Prioridade', dueDate: 'Prazo' }
const read = (t: Task, f: EditableField): FieldValue => (f === 'title' ? t.title : f === 'description' ? t.description : f === 'priority' ? t.priority : t.dueDate)

/**
 * Task detail (UF-07/08). Each field saves independently with the version the edit started from (B-02):
 * the server only rejects when *that* field changed meanwhile, and then the user picks which value wins.
 * While a field is being edited, live updates to it are held back (no clobbering), but surfaced as a notice.
 */
export function TaskDrawer({ taskId, projectId, boardId, snapshot, onClose }: { taskId: string; projectId: string; boardId: string; snapshot: BoardSnapshot; onClose: () => void }) {
  const qc = useQueryClient()
  const task = snapshot.tasks.find((t) => t.id === taskId)
  const [fallback, setFallback] = useState<Task | null>(null)
  const [missing, setMissing] = useState(false)
  const [conflict, setConflict] = useState<Conflict | null>(null)
  const viewers = useRealtime((s) => s.viewers[`task:${taskId}`] ?? NO_USERS)
  const me = useMe()
  const canEdit = can(snapshot.myRole, 'Editor')
  const current = task ?? fallback

  useEffect(() => {
    void viewTask(taskId)
    return () => void viewTask(null)
  }, [taskId])

  // Archived/other-board tasks are not in the snapshot: load directly.
  useEffect(() => {
    if (task) return
    let cancel = false
    api
      .get<Task>(`/api/tasks/${taskId}`)
      .then((t) => !cancel && setFallback(t))
      .catch(() => !cancel && setMissing(true))
    return () => {
      cancel = true
    }
  }, [task, taskId])

  const applyTask = (t: Task) => {
    qc.setQueryData<BoardSnapshot>(boardKey(boardId), (s) => upsertTaskInSnapshot(s, t))
    if (!task) setFallback(t)
  }

  /** Returns true when the server confirmed the value. */
  const save = async (field: EditableField, value: FieldValue, baseVersion: number): Promise<boolean> => {
    try {
      const res = await api.patch<Mutation<Task>>(`/api/tasks/${taskId}`, { baseVersion, [field]: value })
      applyTask(res.data)
      return true
    } catch (e) {
      if (isApiError(e) && e.code === 'VERSION_CONFLICT') {
        const cur = e.problem.current as Task
        applyTask(cur)
        setConflict({ field, mine: value, theirs: read(cur, field), by: (e.problem.lastModifiedBy as { displayName?: string } | null)?.displayName ?? null, current: cur })
      } else if (isApiError(e) && e.code === 'TASK_ARCHIVED') {
        toast.error('A tarefa foi arquivada por outra pessoa; a alteração não foi salva.')
        if (e.problem.current) applyTask(e.problem.current as Task)
      } else toast.error(`${fieldLabel[field]} não foi salvo: ${errorMessage(e)}`)
      return false
    }
  }

  const resolve = async (keepMine: boolean) => {
    const c = conflict!
    setConflict(null)
    if (keepMine && (await save(c.field, c.mine, c.current.version))) toast.success(`${fieldLabel[c.field]} atualizado com a sua versão.`)
  }

  const run = async (label: string, fn: () => Promise<Mutation<Task>>) => {
    try {
      applyTask((await fn()).data)
    } catch (e) {
      toast.error(`${label}: ${errorMessage(e)}`)
    }
  }

  const otherViewers = viewers.filter((v) => v.userId !== me.data?.id)

  return (
    <Dialog.Root open onOpenChange={(o) => !o && onClose()}>
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-30 bg-slate-950/30" />
        <Dialog.Content
          className="fixed inset-y-0 right-0 z-40 flex w-full max-w-xl flex-col bg-white shadow-2xl dark:bg-slate-900"
          aria-describedby={undefined}
          data-testid="task-drawer"
        >
          {missing ? (
            <div className="p-6">
              <Dialog.Title className="font-semibold">Tarefa indisponível</Dialog.Title>
              <p className="mt-2 text-sm text-slate-500">Ela não existe ou você não tem acesso.</p>
              <Button className="mt-4" variant="secondary" onClick={onClose}>Fechar</Button>
            </div>
          ) : !current ? (
            <Dialog.Title className="p-6 text-sm text-slate-500">Carregando…</Dialog.Title>
          ) : (
            <>
              <div className="h-1.5 shrink-0 bg-gradient-to-r from-brand-500 via-violet-500 to-fuchsia-500" aria-hidden="true" />
              <div className="flex items-center gap-3 border-b border-slate-200 bg-gradient-to-r from-brand-50 to-fuchsia-50 px-5 py-3 dark:border-slate-800 dark:from-slate-900 dark:to-slate-900">
                <span className="rounded-md bg-white px-2 py-0.5 font-mono text-xs font-semibold text-brand-700 shadow-xs ring-1 ring-brand-100">{current.key}</span>
                {current.archivedAt && <span className="rounded bg-slate-200 px-1.5 text-xs dark:bg-slate-700">Arquivada</span>}
                <div className="ml-auto flex items-center gap-2">
                  {otherViewers.length > 0 && (
                    <span className="flex items-center gap-1.5 text-xs text-slate-500" data-testid="task-viewers">
                      <AvatarStack users={otherViewers} label="Também vendo esta tarefa" /> vendo
                    </span>
                  )}
                  {canEdit && (
                    <Button size="sm" variant="ghost" onClick={() => void run(current.archivedAt ? 'Restaurar' : 'Arquivar', () => api.post(`/api/tasks/${taskId}/${current.archivedAt ? 'restore' : 'archive'}`))}>
                      {current.archivedAt ? 'Restaurar' : 'Arquivar'}
                    </Button>
                  )}
                  <Dialog.Close className="rounded p-1 text-slate-500 hover:bg-slate-100 dark:hover:bg-slate-800" aria-label="Fechar">
                    ✕
                  </Dialog.Close>
                </div>
              </div>

              <div className="flex-1 space-y-6 overflow-y-auto px-5 py-4">
                <EditableText
                  key={`title-${taskId}`}
                  field="title"
                  task={current}
                  readOnly={!canEdit || !!current.archivedAt}
                  onSave={save}
                  render={(value, props) => (
                    <Dialog.Title asChild>
                      <Input {...props} value={value} aria-label="Título" maxLength={200} className="h-auto border-transparent px-1 py-1 text-lg font-semibold shadow-none hover:border-slate-300" />
                    </Dialog.Title>
                  )}
                />

                <dl className="grid grid-cols-[7rem_1fr] items-center gap-x-3 gap-y-3 text-sm">
                  <dt className="text-slate-500">Prioridade</dt>
                  <dd>
                    <select
                      aria-label="Prioridade"
                      disabled={!canEdit || !!current.archivedAt}
                      value={current.priority}
                      onChange={(e) => void save('priority', e.target.value as Priority, current.version)}
                      className="h-8 rounded-md border border-slate-300 bg-white px-2 dark:border-slate-700 dark:bg-slate-900"
                    >
                      {(Object.keys(priorityLabel) as Priority[]).map((p) => (
                        <option key={p} value={p}>{priorityLabel[p]}</option>
                      ))}
                    </select>
                  </dd>
                  <dt className="text-slate-500">Prazo</dt>
                  <dd>
                    <input
                      type="date"
                      aria-label="Prazo"
                      disabled={!canEdit || !!current.archivedAt}
                      value={current.dueDate ?? ''}
                      onChange={(e) => void save('dueDate', e.target.value || null, current.version)}
                      className="h-8 rounded-md border border-slate-300 bg-white px-2 dark:border-slate-700 dark:bg-slate-900"
                    />
                  </dd>
                  <dt className="text-slate-500">Responsáveis</dt>
                  <dd>
                    <PeoplePicker task={current} members={snapshot.members} disabled={!canEdit || !!current.archivedAt} onToggle={(userId, on) =>
                      void run(on ? 'Atribuir' : 'Remover responsável', () => (on ? api.put(`/api/tasks/${taskId}/assignees/${userId}`) : api.del(`/api/tasks/${taskId}/assignees/${userId}`)))
                    } />
                  </dd>
                  <dt className="text-slate-500">Etiquetas</dt>
                  <dd className="flex flex-wrap gap-1.5">
                    {snapshot.labels.filter((l) => !l.archivedAt).map((l) => {
                      const on = current.labelIds.includes(l.id)
                      return (
                        <button
                          key={l.id}
                          disabled={!canEdit || !!current.archivedAt}
                          aria-pressed={on}
                          onClick={() => void run('Etiqueta', () => (on ? api.del(`/api/tasks/${taskId}/labels/${l.id}`) : api.put(`/api/tasks/${taskId}/labels/${l.id}`)))}
                          className={clsx('rounded-full border px-2 py-0.5 text-xs', on ? 'border-transparent text-white' : 'border-slate-300 text-slate-600 dark:border-slate-700 dark:text-slate-300')}
                          style={on ? { backgroundColor: l.color } : undefined}
                        >
                          {l.name}
                        </button>
                      )
                    })}
                    {snapshot.labels.length === 0 && <span className="text-xs text-slate-400">Nenhuma etiqueta no projeto</span>}
                  </dd>
                </dl>

                <section>
                  <h3 className="mb-1.5 text-sm font-medium">Descrição</h3>
                  <EditableText
                    key={`desc-${taskId}`}
                    field="description"
                    task={current}
                    multiline
                    readOnly={!canEdit || !!current.archivedAt}
                    onSave={save}
                    render={(value, props) => <Textarea {...props} value={value} rows={6} aria-label="Descrição" placeholder="Adicione uma descrição…" maxLength={20000} />}
                  />
                </section>

                <Comments taskId={taskId} projectId={projectId} members={snapshot.members} canWrite={canEdit && !current.archivedAt} isAdmin={can(snapshot.myRole, 'ProjectAdmin')} />
              </div>
            </>
          )}
        </Dialog.Content>
      </Dialog.Portal>

      {conflict && (
        <Modal open onOpenChange={(o) => !o && setConflict(null)} title="Conflito de edição" description={`${conflict.by ?? 'Outra pessoa'} alterou "${fieldLabel[conflict.field]}" enquanto você editava. Nada foi sobrescrito.`}>
          <div className="space-y-3 text-sm" data-testid="conflict-dialog">
            <div>
              <p className="text-xs font-medium uppercase text-slate-500">Versão atual (salva)</p>
              <p className="mt-1 whitespace-pre-wrap rounded bg-slate-100 p-2 dark:bg-slate-800">{conflict.theirs || '—'}</p>
            </div>
            <div>
              <p className="text-xs font-medium uppercase text-slate-500">Sua versão (não salva)</p>
              <p className="mt-1 whitespace-pre-wrap rounded bg-amber-50 p-2 dark:bg-amber-950">{conflict.mine || '—'}</p>
            </div>
            <div className="flex justify-end gap-2 pt-2">
              <Button variant="secondary" onClick={() => void resolve(false)}>Manter a atual</Button>
              <Button onClick={() => void resolve(true)}>Sobrescrever com a minha</Button>
            </div>
          </div>
        </Modal>
      )}
    </Dialog.Root>
  )
}

type InputProps = {
  id?: string
  readOnly: boolean
  onFocus: () => void
  onChange: (e: { target: { value: string } }) => void
  onBlur: () => void
  onKeyDown: (e: React.KeyboardEvent) => void
}

function EditableText({
  field,
  task,
  readOnly,
  multiline,
  onSave,
  render,
}: {
  field: 'title' | 'description'
  task: Task
  readOnly: boolean
  multiline?: boolean
  onSave: (f: EditableField, v: FieldValue, base: number) => Promise<boolean>
  render: (value: string, props: InputProps) => ReactNode
}) {
  const server = read(task, field) ?? ''
  const [draft, setDraft] = useState<string | null>(null) // null = not editing → show live server value
  const [base, setBase] = useState(task.version) // version the current edit started from
  const [status, setStatus] = useState<'idle' | 'saving' | 'saved' | 'error'>('idle')
  const value = draft ?? server
  const changedRemotely = draft !== null && task.fieldVersions[field] > base

  const commit = async () => {
    if (draft === null) return
    const v = field === 'title' ? draft.trim() : draft
    if (field === 'title' && !v) {
      setDraft(null)
      return
    }
    if (v === server && !changedRemotely) {
      setDraft(null)
      return
    }
    setStatus('saving')
    const ok = await onSave(field, field === 'description' && !v.trim() ? null : v, base)
    // On failure the draft stays visible and marked unsaved (or the conflict dialog takes over).
    setStatus(ok ? 'saved' : 'error')
    if (ok) setDraft(null)
  }

  return (
    <div>
      {render(value, {
        readOnly,
        onFocus: () => {
          if (draft === null) {
            setBase(task.version)
            setDraft(server)
          }
        },
        onChange: (e) => setDraft(e.target.value),
        onBlur: () => void commit(),
        onKeyDown: (e) => {
          if (e.key === 'Escape') {
            setDraft(null)
            setStatus('idle')
          }
          if (e.key === 'Enter' && (!multiline || e.ctrlKey || e.metaKey)) {
            e.preventDefault()
            ;(e.target as HTMLElement).blur()
          }
        },
      })}
      <p className="mt-1 h-4 text-xs" aria-live="polite">
        {changedRemotely && <span className="text-amber-600">Alterado por outra pessoa enquanto você editava. </span>}
        {status === 'saving' && <span className="text-slate-500">Salvando…</span>}
        {status === 'saved' && draft === null && <span className="text-emerald-600">Salvo</span>}
        {status === 'error' && draft !== null && <span className="text-red-600">Não salvo</span>}
      </p>
    </div>
  )
}

function PeoplePicker({ task, members, disabled, onToggle }: { task: Task; members: Member[]; disabled: boolean; onToggle: (userId: string, on: boolean) => void }) {
  const assigned = members.filter((m) => task.assigneeIds.includes(m.userId))
  return (
    <Popover.Root>
      <Popover.Trigger asChild disabled={disabled}>
        <button className="flex min-h-8 items-center gap-1.5 rounded-md px-1 text-left hover:bg-slate-100 disabled:hover:bg-transparent dark:hover:bg-slate-800" aria-label="Editar responsáveis">
          {assigned.length === 0 ? <span className="text-slate-400">Ninguém</span> : assigned.map((m) => (
            <span key={m.userId} className="flex items-center gap-1">
              <Avatar name={m.displayName} color={m.avatarColor} size="sm" />
              <span className="text-xs">{m.displayName}</span>
            </span>
          ))}
        </button>
      </Popover.Trigger>
      <Popover.Portal>
        <Popover.Content align="start" sideOffset={4} className="z-50 w-64 rounded-lg border border-slate-200 bg-white p-1 shadow-lg dark:border-slate-800 dark:bg-slate-900">
          {members.filter((m) => m.role !== 'Viewer').map((m) => {
            const on = task.assigneeIds.includes(m.userId)
            return (
              <label key={m.userId} className="flex cursor-pointer items-center gap-2 rounded px-2 py-1.5 text-sm hover:bg-slate-100 dark:hover:bg-slate-800">
                <input type="checkbox" className="size-4" checked={on} onChange={() => onToggle(m.userId, !on)} />
                <Avatar name={m.displayName} color={m.avatarColor} size="sm" />
                {m.displayName}
              </label>
            )
          })}
        </Popover.Content>
      </Popover.Portal>
    </Popover.Root>
  )
}

const MENTION = /@\[([^\]]+)\]\(([0-9a-fA-F-]{36})\)/g

export function renderBody(body: string) {
  const parts: ReactNode[] = []
  let last = 0
  for (const m of body.matchAll(MENTION)) {
    parts.push(body.slice(last, m.index))
    parts.push(<span key={m.index} className="rounded bg-brand-50 px-1 font-medium text-brand-700 dark:bg-brand-700/30 dark:text-brand-100">@{m[1]}</span>)
    last = m.index! + m[0].length
  }
  parts.push(body.slice(last))
  return parts.map((p, i) => <Fragment key={i}>{p}</Fragment>)
}

function Comments({ taskId, projectId, members, canWrite, isAdmin }: { taskId: string; projectId: string; members: Member[]; canWrite: boolean; isAdmin: boolean }) {
  const qc = useQueryClient()
  const me = useMe()
  const key = ['comments', taskId]
  const q = useInfiniteQuery({
    queryKey: key,
    queryFn: ({ pageParam }) => api.get<Page<Comment>>(`/api/tasks/${taskId}/comments${pageParam ? `?cursor=${encodeURIComponent(pageParam)}` : ''}`),
    initialPageParam: '' as string,
    getNextPageParam: (p) => p.nextCursor ?? undefined,
  })

  useEffect(
    () =>
      onProjectEvent(projectId, (evt) => {
        if (evt.type.startsWith('Comment') && (evt.payload as { taskId?: string }).taskId === taskId) void qc.invalidateQueries({ queryKey: key })
      }),
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [projectId, taskId, qc],
  )

  // Pages arrive newest-first; each page is chronological.
  const comments = [...(q.data?.pages ?? [])].reverse().flatMap((p) => p.items)

  return (
    <section aria-label="Comentários">
      <h3 className="mb-2 text-sm font-medium">Comentários</h3>
      {q.hasNextPage && (
        <Button variant="ghost" size="sm" onClick={() => void q.fetchNextPage()} busy={q.isFetchingNextPage}>
          Carregar anteriores
        </Button>
      )}
      <ul className="space-y-3">
        {comments.map((c) => (
          <li key={c.id} className="flex gap-2.5" data-testid="comment">
            <Avatar name={c.authorName} color={members.find((m) => m.userId === c.authorId)?.avatarColor ?? '#64748b'} size="sm" />
            <div className="min-w-0 flex-1">
              <p className="text-xs text-slate-500">
                <span className="font-medium text-slate-800 dark:text-slate-200">{c.authorName}</span> · {new Date(c.createdAt).toLocaleString('pt-BR', { dateStyle: 'short', timeStyle: 'short' })}
                {c.editedAt && !c.deletedAt && ' · editado'}
              </p>
              {c.deletedAt ? (
                <p className="text-sm italic text-slate-400">Comentário removido</p>
              ) : (
                <p className="whitespace-pre-wrap break-words text-sm">{renderBody(c.body ?? '')}</p>
              )}
              {!c.deletedAt && (c.authorId === me.data?.id || isAdmin) && canWrite && (
                <button
                  className="mt-0.5 text-xs text-slate-500 hover:text-red-600"
                  onClick={() => void api.del(`/api/comments/${c.id}`).then(() => qc.invalidateQueries({ queryKey: key })).catch((e) => toast.error(errorMessage(e)))}
                >
                  Remover
                </button>
              )}
            </div>
          </li>
        ))}
        {comments.length === 0 && !q.isLoading && <li className="text-sm text-slate-400">Nenhum comentário.</li>}
      </ul>
      {canWrite && <CommentComposer taskId={taskId} members={members} onPosted={() => qc.invalidateQueries({ queryKey: key })} />}
    </section>
  )
}

/** Composer with @-mention autocomplete; mentions are serialized as @[Name](userId) tokens (FR-CMT-003). */
export function CommentComposer({ taskId, members, onPosted }: { taskId: string; members: Member[]; onPosted: () => void }) {
  const [text, setText] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [query, setQuery] = useState<string | null>(null)
  const ref = useRef<HTMLTextAreaElement>(null)

  const candidates = query === null ? [] : members.filter((m) => m.displayName.toLowerCase().includes(query.toLowerCase())).slice(0, 6)

  const onChange = (value: string) => {
    setText(value)
    const caret = ref.current?.selectionStart ?? value.length
    const m = /(^|\s)@([^\s@[\]]{0,30})$/.exec(value.slice(0, caret))
    setQuery(m ? m[2] : null)
  }

  const pick = (m: Member) => {
    const caret = ref.current?.selectionStart ?? text.length
    const before = text.slice(0, caret).replace(/@([^\s@[\]]{0,30})$/, `@[${m.displayName}](${m.userId}) `)
    const next = before + text.slice(caret)
    setText(next)
    setQuery(null)
    requestAnimationFrame(() => {
      ref.current?.focus()
      ref.current?.setSelectionRange(before.length, before.length)
    })
  }

  const submit = async () => {
    if (!text.trim()) return
    setBusy(true)
    setError(null)
    try {
      await api.post(`/api/tasks/${taskId}/comments`, { body: text })
      setText('') // cleared only after the server accepted it
      onPosted()
    } catch (e) {
      setError(errorMessage(e))
    } finally {
      setBusy(false)
    }
  }

  return (
    <div className="relative mt-4 space-y-2">
      <Textarea
        ref={ref}
        rows={3}
        aria-label="Novo comentário"
        placeholder="Escreva um comentário… use @ para mencionar"
        value={text}
        maxLength={5000}
        onChange={(e) => onChange(e.target.value)}
        onKeyDown={(e) => {
          if (candidates.length > 0 && (e.key === 'Enter' || e.key === 'Tab')) {
            e.preventDefault()
            pick(candidates[0])
          } else if (e.key === 'Escape') setQuery(null)
          else if (e.key === 'Enter' && (e.ctrlKey || e.metaKey)) void submit()
        }}
      />
      {candidates.length > 0 && (
        <ul role="listbox" aria-label="Mencionar" className="absolute z-10 w-64 rounded-lg border border-slate-200 bg-white p-1 shadow-lg dark:border-slate-700 dark:bg-slate-900">
          {candidates.map((m, i) => (
            <li
              key={m.userId}
              role="option"
              aria-selected={i === 0}
              onMouseDown={(e) => (e.preventDefault(), pick(m))}
              className={clsx('flex cursor-pointer items-center gap-2 rounded px-2 py-1.5 text-sm hover:bg-slate-100 dark:hover:bg-slate-800', i === 0 && 'bg-slate-50 dark:bg-slate-800')}
            >
              <Avatar name={m.displayName} color={m.avatarColor} size="sm" /> {m.displayName}
            </li>
          ))}
        </ul>
      )}
      {error && <p role="alert" className="text-xs text-red-600">{error}</p>}
      <div className="flex justify-end">
        <Button size="sm" onClick={() => void submit()} busy={busy} disabled={!text.trim()}>
          Comentar
        </Button>
      </div>
    </div>
  )
}
