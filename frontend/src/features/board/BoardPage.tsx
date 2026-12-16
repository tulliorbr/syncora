import {
  closestCorners,
  DndContext,
  DragOverlay,
  KeyboardSensor,
  PointerSensor,
  useDroppable,
  useSensor,
  useSensors,
  type DragEndEvent,
  type DragStartEvent,
  type Announcements,
} from '@dnd-kit/core'
import { SortableContext, sortableKeyboardCoordinates, useSortable, verticalListSortingStrategy } from '@dnd-kit/sortable'
import { CSS } from '@dnd-kit/utilities'
import { useQueryClient } from '@tanstack/react-query'
import clsx from 'clsx'
import { createContext, useContext, useMemo, useState, type FormEvent } from 'react'
import { useParams, useSearchParams } from 'react-router'
import { toast } from 'sonner'
import { AvatarStack, Avatar, Button, EmptyState, Input, Modal, Spinner } from '../../components/ui'
import { api, errorMessage, isApiError, newKey } from '../../lib/api'
import { rankBetween } from '../../lib/rank'
import { columnTheme, priorityStripe, projectGradient } from '../../lib/theme'
import { can, type BoardSnapshot, type Column, type Label, type Member, type Mutation, type Task } from '../../lib/types'
import { NO_USERS, useRealtime } from '../../realtime/connection'
import { boardColumns } from '../../realtime/boardReducer'
import { InviteDialog, NotFound, roleLabel } from '../orgs/OrgPages'
import { isPending, upsertTaskInSnapshot, usePendingOps, withPending } from './pendingOps'
import { TaskDrawer } from './TaskDrawer'
import { boardKey, useBoardSync } from './useBoardSync'

const priorityStyle: Record<Task['priority'], string> = {
  none: '',
  low: 'bg-slate-100 text-slate-600 dark:bg-slate-800 dark:text-slate-300',
  medium: 'bg-sky-100 text-sky-700 dark:bg-sky-900/50 dark:text-sky-300',
  high: 'bg-amber-100 text-amber-800 dark:bg-amber-900/50 dark:text-amber-300',
  urgent: 'bg-red-100 text-red-700 dark:bg-red-900/50 dark:text-red-300',
}
export const priorityLabel: Record<Task['priority'], string> = { none: 'Sem prioridade', low: 'Baixa', medium: 'Média', high: 'Alta', urgent: 'Urgente' }

export function BoardPage() {
  const { projectId = '', boardId = '' } = useParams()
  const [params, setParams] = useSearchParams()
  const qc = useQueryClient()
  const board = useBoardSync(projectId, boardId)
  const moves = usePendingOps((s) => s.moves)
  const presence = useRealtime((s) => s.presence[projectId] ?? NO_USERS)
  const boardViewers = useRealtime((s) => s.viewers[`board:${boardId}`] ?? NO_USERS)
  const [filter, setFilter] = useState('')
  const [activeId, setActiveId] = useState<string | null>(null)
  const [showMembers, setShowMembers] = useState(false)
  const openTaskId = params.get('task')

  const sensors = useSensors(
    useSensor(PointerSensor, { activationConstraint: { distance: 5 } }),
    useSensor(KeyboardSensor, { coordinateGetter: sortableKeyboardCoordinates }),
  )

  const snapshot = board.data
  const columns = useMemo(() => {
    if (!snapshot) return []
    const cols = boardColumns({ columns: snapshot.columns, tasks: withPending(snapshot.tasks, moves) })
    const f = filter.trim().toLowerCase()
    return f ? cols.map((c) => ({ ...c, tasks: c.tasks.filter((t) => t.title.toLowerCase().includes(f) || t.key.toLowerCase().includes(f)) })) : cols
  }, [snapshot, moves, filter])

  if (board.sync === 'revoked')
    return (
      <div className="mx-auto max-w-md px-4 py-24 text-center" role="alert">
        <h1 className="text-xl font-semibold">Acesso removido</h1>
        <p className="mt-2 text-sm text-slate-500">Você não tem mais acesso a este projeto.</p>
        <a href="/" className="mt-6 inline-block text-sm font-medium text-brand-600 hover:underline">Voltar ao início</a>
      </div>
    )
  if (board.isError) return isApiError(board.error) && board.error.status === 404 ? <NotFound /> : <p className="p-6 text-red-600">{errorMessage(board.error)}</p>
  if (!snapshot) return <Spinner className="m-auto mt-24 size-6" />

  const canEdit = can(snapshot.myRole, 'Editor')
  const canAdmin = can(snapshot.myRole, 'ProjectAdmin')
  const taskById = new Map(snapshot.tasks.map((t) => [t.id, t]))
  const activeTask = activeId ? taskById.get(activeId) : undefined

  const findColumnOf = (id: string) => columns.find((c) => c.column.id === id || c.tasks.some((t) => t.id === id))

  const moveTask = async (task: Task, toColumnId: string, afterTaskId: string | null, beforeTaskId: string | null) => {
    const target = columns.find((c) => c.column.id === toColumnId)!
    const before = afterTaskId ? target.tasks.find((t) => t.id === afterTaskId)?.rank ?? null : null
    const after = beforeTaskId ? target.tasks.find((t) => t.id === beforeTaskId)?.rank ?? null : null
    let rank: string
    try {
      rank = rankBetween(before, after)
    } catch {
      rank = task.rank
    }
    const opId = newKey()
    usePendingOps.getState().add({ opId, taskId: task.id, columnId: toColumnId, rank })
    try {
      const res = await api.post<Mutation<Task>>(`/api/tasks/${task.id}/move`, {
        baseVersion: task.version,
        toColumnId,
        afterTaskId,
        beforeTaskId,
      }, { idempotencyKey: opId })
      qc.setQueryData<BoardSnapshot>(boardKey(boardId), (s) => upsertTaskInSnapshot(s, res.data))
    } catch (e) {
      // The overlay is dropped below, so the card returns to the server's position: never shown as saved.
      if (isApiError(e) && e.code === 'VERSION_CONFLICT') {
        const current = e.problem.current as Task | undefined
        if (current) qc.setQueryData<BoardSnapshot>(boardKey(boardId), (s) => upsertTaskInSnapshot(s, current))
        const who = (e.problem.lastModifiedBy as { displayName?: string } | null)?.displayName
        toast.warning(`${task.key} foi movida${who ? ` por ${who}` : ''} antes. Mostrando a posição atual.`)
      } else toast.error(`Não foi possível mover ${task.key}: ${errorMessage(e)}`)
    } finally {
      usePendingOps.getState().settle(task.id, opId)
    }
  }

  const onDragStart = (e: DragStartEvent) => setActiveId(String(e.active.id))
  const onDragEnd = (e: DragEndEvent) => {
    setActiveId(null)
    if (!e.over || !canEdit) return
    const task = taskById.get(String(e.active.id))
    if (!task) return
    const overId = String(e.over.id)
    const target = findColumnOf(overId)
    if (!target) return
    const list = target.tasks.filter((t) => t.id !== task.id)
    let index = list.findIndex((t) => t.id === overId)
    if (index < 0) index = list.length // dropped on the column itself → end
    else {
      const from = target.tasks.findIndex((t) => t.id === task.id)
      const to = target.tasks.findIndex((t) => t.id === overId)
      if (from >= 0 && from < to) index += 1 // moving down within the same column
    }
    const afterTaskId = list[index - 1]?.id ?? null
    const beforeTaskId = list[index]?.id ?? null
    const source = findColumnOf(task.id)
    if (source?.column.id === target.column.id) {
      const cur = source.tasks.findIndex((t) => t.id === task.id)
      if (source.tasks[cur - 1]?.id === (afterTaskId ?? undefined) && source.tasks[cur + 1]?.id === (beforeTaskId ?? undefined)) return
    }
    void moveTask(task, target.column.id, afterTaskId, beforeTaskId)
  }

  const announcements: Announcements = {
    onDragStart: ({ active }) => `Tarefa ${taskById.get(String(active.id))?.key ?? ''} selecionada.`,
    onDragOver: ({ over }) => (over ? `Sobre ${findColumnOf(String(over.id))?.column.name ?? ''}.` : 'Fora de uma coluna.'),
    onDragEnd: ({ over }) => (over ? `Tarefa solta em ${findColumnOf(String(over.id))?.column.name ?? ''}.` : 'Movimento cancelado.'),
    onDragCancel: () => 'Movimento cancelado.',
  }

  return (
    <div className="flex h-full flex-col">
      <div className="flex flex-wrap items-center gap-3 border-b border-white/60 bg-white/70 px-4 py-3 backdrop-blur dark:border-slate-800 dark:bg-slate-900/70">
        <span className={clsx('flex h-8 min-w-8 items-center justify-center rounded-lg bg-gradient-to-br px-2 font-mono text-xs font-bold text-white shadow-sm', projectGradient(snapshot.project.key))}>{snapshot.project.key}</span>
        <h1 className="text-lg font-semibold tracking-tight">{snapshot.project.name}</h1>
        <span className="rounded-full bg-brand-50 px-2.5 py-0.5 text-xs font-medium text-brand-700 dark:bg-brand-700/30 dark:text-brand-100">{snapshot.board.name}</span>
        {board.sync !== 'live' && (
          <span className="text-xs text-amber-600" role="status">
            {board.sync === 'catching-up' ? 'Sincronizando alterações…' : board.sync === 'resyncing' ? 'Recarregando quadro…' : 'Carregando…'}
          </span>
        )}
        <div className="ml-auto flex items-center gap-3">
          <Input aria-label="Filtrar tarefas" placeholder="🔍  Filtrar tarefas…" className="h-8 w-52 rounded-full border-brand-200 bg-white/90" value={filter} onChange={(e) => setFilter(e.target.value)} />
          <div data-testid="presence">
            <AvatarStack users={presence} label="Online no projeto" />
          </div>
          {boardViewers.length > 0 && <span className="sr-only">{boardViewers.length} pessoas vendo este quadro</span>}
          <Button variant="secondary" size="sm" onClick={() => setShowMembers(true)}>
            Membros
          </Button>
        </div>
      </div>

      {!canEdit && <p className="bg-slate-100 px-4 py-1.5 text-xs text-slate-600 dark:bg-slate-800 dark:text-slate-300">Você tem acesso somente leitura a este projeto.</p>}

      <LabelsContext.Provider value={snapshot.labels}>
      <DndContext sensors={sensors} collisionDetection={closestCorners} onDragStart={onDragStart} onDragEnd={onDragEnd} onDragCancel={() => setActiveId(null)} accessibility={{ announcements }}>
        <div className="flex min-h-0 flex-1 gap-4 overflow-x-auto p-4" role="list" aria-label="Colunas do quadro">
          {columns.map(({ column, tasks }) => (
            <BoardColumn
              key={column.id}
              column={column}
              tasks={tasks}
              members={snapshot.members}
              canEdit={canEdit}
              pending={moves}
              onOpen={(id) => setParams((p) => (p.set('task', id), p))}
              boardId={boardId}
            />
          ))}
          {canAdmin && <AddColumn boardId={boardId} />}
        </div>
        <DragOverlay>{activeTask && <TaskCard task={activeTask} members={snapshot.members} overlay />}</DragOverlay>
      </DndContext>
      </LabelsContext.Provider>

      {openTaskId && (
        <TaskDrawer
          taskId={openTaskId}
          projectId={projectId}
          boardId={boardId}
          snapshot={snapshot}
          onClose={() => setParams((p) => (p.delete('task'), p))}
        />
      )}
      <MembersDialog open={showMembers} onOpenChange={setShowMembers} snapshot={snapshot} />
    </div>
  )
}

function BoardColumn({
  column,
  tasks,
  members,
  canEdit,
  pending,
  onOpen,
  boardId,
}: {
  column: Column
  tasks: Task[]
  members: Member[]
  canEdit: boolean
  pending: ReturnType<typeof usePendingOps.getState>['moves']
  onOpen: (id: string) => void
  boardId: string
}) {
  const { setNodeRef, isOver } = useDroppable({ id: column.id })
  const over = column.wipLimit != null && tasks.length > column.wipLimit
  const theme = columnTheme[column.category] ?? columnTheme.todo
  return (
    <section
      role="listitem"
      aria-label={`Coluna ${column.name}, ${tasks.length} tarefas`}
      data-testid={`column-${column.name}`}
      className={clsx('flex w-72 shrink-0 flex-col overflow-hidden rounded-2xl shadow-sm ring-1 ring-black/5 transition-shadow dark:ring-white/10', theme.bg, isOver && 'shadow-lg ring-2 ring-brand-500')}
    >
      <div className={clsx('h-1.5 bg-gradient-to-r', theme.bar)} aria-hidden="true" />
      <header className="flex items-center justify-between px-3 py-3">
        <h2 className="flex items-center gap-2 text-sm font-semibold">
          <span aria-hidden="true">{theme.emoji}</span>
          {column.name}
          <span className={clsx('rounded-full px-2 py-0.5 text-xs font-semibold', over ? 'bg-red-100 text-red-700' : theme.count)}>
            {tasks.length}
            {column.wipLimit != null && `/${column.wipLimit}`}
          </span>
        </h2>
      </header>
      <SortableContext items={tasks.map((t) => t.id)} strategy={verticalListSortingStrategy}>
        <ul ref={setNodeRef} className="flex min-h-12 flex-1 flex-col gap-2 overflow-y-auto px-2 pb-2">
          {tasks.map((t) => (
            <SortableTask key={t.id} task={t} members={members} disabled={!canEdit} pending={isPending(pending, t.id)} onOpen={onOpen} />
          ))}
        </ul>
      </SortableContext>
      {canEdit && <NewTask columnId={column.id} boardId={boardId} addClass={theme.add} />}
    </section>
  )
}

function SortableTask({ task, members, disabled, pending, onOpen }: { task: Task; members: Member[]; disabled: boolean; pending: boolean; onOpen: (id: string) => void }) {
  const { attributes, listeners, setNodeRef, transform, transition, isDragging } = useSortable({ id: task.id, disabled })
  return (
    <li
      ref={setNodeRef}
      style={{ transform: CSS.Transform.toString(transform), transition }}
      className={clsx(isDragging && 'opacity-40')}
      {...attributes}
      {...listeners}
      aria-roledescription="tarefa arrastável"
      onKeyDown={(e) => {
        if (e.key === 'Enter') onOpen(task.id)
        listeners?.onKeyDown?.(e)
      }}
    >
      <TaskCard task={task} members={members} pending={pending} onOpen={() => onOpen(task.id)} />
    </li>
  )
}

const LabelsContext = createContext<Label[]>([])
const dueFormat = new Intl.DateTimeFormat('pt-BR', { day: 'numeric', month: 'short' })

export function TaskCard({ task, members, pending, overlay, onOpen }: { task: Task; members: Member[]; pending?: boolean; overlay?: boolean; onOpen?: () => void }) {
  const assignees = task.assigneeIds.map((id) => members.find((m) => m.userId === id)).filter(Boolean) as Member[]
  const allLabels = useContext(LabelsContext)
  const labels = task.labelIds.map((id) => allLabels.find((l) => l.id === id)).filter((l): l is Label => !!l && !l.archivedAt)
  const overdue = task.dueDate && !task.completedAt && task.dueDate < new Date().toISOString().slice(0, 10)
  return (
    <div
      onClick={onOpen}
      data-testid="task-card"
      data-task-key={task.key}
      data-pending={pending || undefined}
      className={clsx(
        'cursor-pointer rounded-xl border border-l-4 border-slate-200/80 bg-white p-3 text-sm shadow-sm transition hover:-translate-y-0.5 hover:shadow-md hover:shadow-brand-500/10 dark:border-slate-700 dark:bg-slate-800',
        priorityStripe[task.priority],
        overlay && 'rotate-2 shadow-lg',
        pending && 'opacity-70',
      )}
    >
      <div className="flex items-start justify-between gap-2">
        <span className="font-mono text-[11px] font-semibold text-brand-600/80 dark:text-brand-100/70">{task.key}</span>
        {pending && (
          <span className="text-xs text-slate-400" aria-label="Salvando">
            <Spinner className="size-3" />
          </span>
        )}
      </div>
      {labels.length > 0 && (
        <div className="mt-1.5 flex flex-wrap gap-1">
          {labels.map((l) => (
            <span key={l.id} className="inline-flex items-center gap-1 rounded-full px-2 py-0.5 text-[11px] font-medium" style={{ backgroundColor: l.color + '1f', color: `color-mix(in srgb, ${l.color} 65%, black)` }}>
              <span className="size-1.5 rounded-full" style={{ backgroundColor: l.color }} aria-hidden="true" />
              {l.name}
            </span>
          ))}
        </div>
      )}
      <p className={clsx('mt-1 break-words font-medium text-slate-800 dark:text-slate-100', task.completedAt && 'text-slate-400 line-through')}>{task.title}</p>
      <div className="mt-2 flex flex-wrap items-center gap-1.5">
        {task.priority !== 'none' && <span className={clsx('rounded px-1.5 py-0.5 text-[11px] font-medium', priorityStyle[task.priority])}>{priorityLabel[task.priority]}</span>}
        {task.dueDate && <span className={clsx('text-[11px]', overdue ? 'font-medium text-red-600' : 'text-slate-500')}>{overdue && 'Atrasada · '}{dueFormat.format(new Date(task.dueDate + 'T00:00:00')).replace('.', '')}</span>}
        {task.commentCount > 0 && <span className="text-[11px] text-slate-500" aria-label={`${task.commentCount} comentários`}>💬 {task.commentCount}</span>}
        <span className="ml-auto flex gap-0.5">
          {assignees.slice(0, 3).map((m) => (
            <Avatar key={m.userId} name={m.displayName} color={m.avatarColor} size="sm" ring />
          ))}
        </span>
      </div>
    </div>
  )
}

function NewTask({ columnId, boardId, addClass }: { columnId: string; boardId: string; addClass?: string }) {
  const qc = useQueryClient()
  const [open, setOpen] = useState(false)
  const [title, setTitle] = useState('')
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const submit = async (e: FormEvent) => {
    e.preventDefault()
    const t = title.trim()
    if (!t) return
    setBusy(true)
    setError(null)
    try {
      const res = await api.post<Mutation<Task>>(`/api/columns/${columnId}/tasks`, { title: t })
      qc.setQueryData<BoardSnapshot>(boardKey(boardId), (s) => upsertTaskInSnapshot(s, res.data))
      setTitle('') // only cleared once the server confirmed
    } catch (err) {
      setError(errorMessage(err))
    } finally {
      setBusy(false)
    }
  }
  if (!open)
    return (
      <button onClick={() => setOpen(true)} className={clsx('m-2 mt-0 rounded-lg px-2 py-2 text-left text-sm font-medium transition-colors', addClass)}>
        + Nova tarefa
      </button>
    )
  return (
    <form onSubmit={submit} className="space-y-2 p-2 pt-0">
      <Input
        autoFocus
        aria-label="Título da nova tarefa"
        placeholder="Título da tarefa"
        value={title}
        maxLength={200}
        onChange={(e) => setTitle(e.target.value)}
        onKeyDown={(e) => e.key === 'Escape' && setOpen(false)}
        invalid={!!error}
      />
      {error && <p role="alert" className="text-xs text-red-600">{error}</p>}
      <div className="flex gap-2">
        <Button type="submit" size="sm" busy={busy}>Adicionar</Button>
        <Button type="button" size="sm" variant="ghost" onClick={() => setOpen(false)}>Cancelar</Button>
      </div>
    </form>
  )
}

function AddColumn({ boardId }: { boardId: string }) {
  const [name, setName] = useState('')
  const [busy, setBusy] = useState(false)
  const submit = async (e: FormEvent) => {
    e.preventDefault()
    if (!name.trim()) return
    setBusy(true)
    try {
      await api.post(`/api/boards/${boardId}/columns`, { name: name.trim(), category: 'in_progress' })
      setName('') // the ColumnCreated event adds it to the board
    } catch (err) {
      toast.error(errorMessage(err))
    } finally {
      setBusy(false)
    }
  }
  return (
    <form onSubmit={submit} className="w-64 shrink-0 space-y-2">
      <Input aria-label="Nome da nova coluna" placeholder="+ Nova coluna" className="rounded-xl border-dashed border-brand-300 bg-white/60 text-brand-700 placeholder:text-brand-500" value={name} onChange={(e) => setName(e.target.value)} maxLength={50} />
      {name && <Button size="sm" type="submit" busy={busy}>Adicionar coluna</Button>}
    </form>
  )
}

function MembersDialog({ open, onOpenChange, snapshot }: { open: boolean; onOpenChange: (o: boolean) => void; snapshot: BoardSnapshot }) {
  const [inviting, setInviting] = useState(false)
  const online = useRealtime((s) => s.presence[snapshot.project.id] ?? NO_USERS)
  const canAdmin = can(snapshot.myRole, 'ProjectAdmin')
  return (
    <>
      <Modal open={open} onOpenChange={onOpenChange} title="Membros do projeto">
        {snapshot.members.length === 0 ? (
          <EmptyState title="Nenhum membro" />
        ) : (
          <ul className="divide-y divide-slate-200 dark:divide-slate-800">
            {snapshot.members.map((m) => (
              <li key={m.userId} className="flex items-center gap-3 py-2">
                <Avatar name={m.displayName} color={m.avatarColor} />
                <div className="min-w-0 flex-1">
                  <p className="truncate text-sm font-medium">
                    {m.displayName} {online.some((u) => u.userId === m.userId) && <span className="ml-1 text-xs font-normal text-emerald-600">online</span>}
                  </p>
                  <p className="truncate text-xs text-slate-500">{m.email}</p>
                </div>
                <span className="text-xs text-slate-500">{roleLabel(m.role)}</span>
              </li>
            ))}
          </ul>
        )}
        {canAdmin && (
          <div className="mt-4 flex justify-end">
            <Button onClick={() => setInviting(true)}>Convidar para este projeto</Button>
          </div>
        )}
      </Modal>
      {inviting && (
        <InviteDialog orgId={snapshot.project.orgId} projects={[{ id: snapshot.project.id, name: snapshot.project.name }]} open={inviting} onOpenChange={setInviting} />
      )}
    </>
  )
}
