import { zodResolver } from '@hookform/resolvers/zod'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { Link, Navigate, useNavigate, useParams } from 'react-router'
import { toast } from 'sonner'
import { z } from 'zod'
import { Button, EmptyState, Field, Input, Modal, Spinner } from '../../components/ui'
import { api, errorMessage, isApiError } from '../../lib/api'
import type { InviteResult, Project, ProjectListItem, ProjectRole } from '../../lib/types'
import { homeFor, meKey, useMe } from '../auth/auth'

const orgSchema = z.object({ name: z.string().trim().min(1, 'Informe um nome.').max(80, 'Máximo de 80 caracteres.') })

export function HomeRedirect() {
  const me = useMe()
  if (me.isLoading || !me.data) return <Spinner className="m-auto mt-24 size-6" />
  return <Navigate to={homeFor(me.data)} replace />
}

export function OnboardingPage() {
  const qc = useQueryClient()
  const navigate = useNavigate()
  const { register, handleSubmit, formState, setError } = useForm({ resolver: zodResolver(orgSchema), defaultValues: { name: '' } })
  const onSubmit = handleSubmit(async ({ name }) => {
    try {
      const org = await api.post<{ id: string }>('/api/orgs', { name })
      await qc.invalidateQueries({ queryKey: meKey })
      navigate(`/o/${org.id}`, { replace: true })
    } catch (e) {
      setError('name', { message: errorMessage(e) })
    }
  })
  return (
    <div className="mx-auto max-w-md px-4 py-16">
      <h1 className="text-2xl font-semibold">Crie sua organização</h1>
      <p className="mt-2 text-sm text-slate-500">Uma organização reúne pessoas e projetos. Você poderá convidar seu time em seguida.</p>
      <form onSubmit={onSubmit} className="mt-6 space-y-4" noValidate>
        <Field label="Nome da organização" htmlFor="org-name" error={formState.errors.name?.message}>
          <Input id="org-name" autoFocus placeholder="Ex.: Acme" invalid={!!formState.errors.name} {...register('name')} />
        </Field>
        <Button type="submit" busy={formState.isSubmitting}>
          Criar organização
        </Button>
      </form>
    </div>
  )
}

const projectSchema = z.object({
  name: z.string().trim().min(1, 'Informe um nome.').max(80, 'Máximo de 80 caracteres.'),
  description: z.string().max(2000, 'Máximo de 2000 caracteres.'),
})

function CreateProjectDialog({ orgId, open, onOpenChange }: { orgId: string; open: boolean; onOpenChange: (o: boolean) => void }) {
  const qc = useQueryClient()
  const navigate = useNavigate()
  const { register, handleSubmit, formState, setError, reset } = useForm({ resolver: zodResolver(projectSchema), defaultValues: { name: '', description: '' } })
  const onSubmit = handleSubmit(async (v) => {
    try {
      const project = await api.post<Project>(`/api/orgs/${orgId}/projects`, { name: v.name, description: v.description || null })
      await qc.invalidateQueries({ queryKey: ['projects', orgId] })
      reset()
      onOpenChange(false)
      navigate(`/p/${project.id}`)
    } catch (e) {
      setError('name', { message: errorMessage(e) })
    }
  })
  return (
    <Modal open={open} onOpenChange={onOpenChange} title="Novo projeto" description="O projeto começa com um quadro padrão (A fazer, Em andamento, Concluído).">
      <form onSubmit={onSubmit} className="space-y-4" noValidate>
        <Field label="Nome" htmlFor="project-name" error={formState.errors.name?.message}>
          <Input id="project-name" autoFocus invalid={!!formState.errors.name} {...register('name')} />
        </Field>
        <Field label="Descrição (opcional)" htmlFor="project-description" error={formState.errors.description?.message}>
          <Input id="project-description" {...register('description')} />
        </Field>
        <div className="flex justify-end gap-2">
          <Button type="button" variant="secondary" onClick={() => onOpenChange(false)}>
            Cancelar
          </Button>
          <Button type="submit" busy={formState.isSubmitting}>
            Criar projeto
          </Button>
        </div>
      </form>
    </Modal>
  )
}

const inviteSchema = z.object({
  email: z.string().trim().min(1, 'Informe o e-mail.').email('E-mail inválido.'),
  role: z.enum(['Viewer', 'Editor', 'ProjectAdmin']),
})

export function InviteDialog({
  orgId,
  projects,
  open,
  onOpenChange,
}: {
  orgId: string
  projects: { id: string; name: string }[]
  open: boolean
  onOpenChange: (o: boolean) => void
}) {
  const [link, setLink] = useState<string | null>(null)
  const [selected, setSelected] = useState<string[]>(projects.map((p) => p.id))
  const { register, handleSubmit, formState, setError, reset } = useForm({ resolver: zodResolver(inviteSchema), defaultValues: { email: '', role: 'Editor' as ProjectRole } })
  const onSubmit = handleSubmit(async (v) => {
    try {
      const res = await api.post<InviteResult>(`/api/orgs/${orgId}/invitations`, {
        email: v.email,
        orgRole: 'Member',
        projects: selected.map((projectId) => ({ projectId, role: v.role })),
      })
      if (res.addedDirectly) {
        toast.success('Pessoa adicionada aos projetos.')
        reset()
        onOpenChange(false)
      } else setLink(res.link)
    } catch (e) {
      if (isApiError(e) && e.status === 403) setError('email', { message: 'Você não tem permissão para convidar para estes projetos.' })
      else setError('email', { message: errorMessage(e) })
    }
  })
  const close = (o: boolean) => {
    if (!o) {
      setLink(null)
      reset()
    }
    onOpenChange(o)
  }
  return (
    <Modal open={open} onOpenChange={close} title="Convidar pessoa" description="Sem servidor de e-mail no MVP: copie o link e envie para a pessoa.">
      {link ? (
        <div className="space-y-4">
          <Field label="Link do convite (válido por 7 dias)" htmlFor="invite-link">
            <Input id="invite-link" readOnly value={link} onFocus={(e) => e.currentTarget.select()} data-testid="invite-link" />
          </Field>
          <div className="flex justify-end gap-2">
            <Button
              variant="secondary"
              onClick={() => void navigator.clipboard?.writeText(link).then(() => toast.success('Link copiado.'))}
            >
              Copiar
            </Button>
            <Button onClick={() => close(false)}>Concluir</Button>
          </div>
        </div>
      ) : (
        <form onSubmit={onSubmit} className="space-y-4" noValidate>
          <Field label="E-mail" htmlFor="invite-email" error={formState.errors.email?.message}>
            <Input id="invite-email" type="email" autoFocus invalid={!!formState.errors.email} {...register('email')} />
          </Field>
          <Field label="Papel nos projetos" htmlFor="invite-role">
            <select id="invite-role" className="h-9 w-full rounded-md border border-slate-300 bg-white px-2 text-sm dark:border-slate-700 dark:bg-slate-900" {...register('role')}>
              <option value="Viewer">Leitor</option>
              <option value="Editor">Editor</option>
              <option value="ProjectAdmin">Administrador do projeto</option>
            </select>
          </Field>
          {projects.length > 0 && (
            <fieldset className="space-y-1.5">
              <legend className="text-sm font-medium text-slate-700 dark:text-slate-300">Projetos</legend>
              {projects.map((p) => (
                <label key={p.id} className="flex items-center gap-2 text-sm">
                  <input
                    type="checkbox"
                    className="size-4"
                    checked={selected.includes(p.id)}
                    onChange={(e) => setSelected((s) => (e.target.checked ? [...s, p.id] : s.filter((x) => x !== p.id)))}
                  />
                  {p.name}
                </label>
              ))}
            </fieldset>
          )}
          <div className="flex justify-end gap-2">
            <Button type="button" variant="secondary" onClick={() => close(false)}>
              Cancelar
            </Button>
            <Button type="submit" busy={formState.isSubmitting}>
              Gerar convite
            </Button>
          </div>
        </form>
      )}
    </Modal>
  )
}

export function DashboardPage() {
  const { orgId = '' } = useParams()
  const me = useMe()
  const [creating, setCreating] = useState(false)
  const [inviting, setInviting] = useState(false)
  const projects = useQuery({ queryKey: ['projects', orgId], queryFn: ({ signal }) => api.get<ProjectListItem[]>(`/api/orgs/${orgId}/projects`, signal) })
  const org = me.data?.orgs.find((o) => o.id === orgId)
  if (me.data && !org) return <Navigate to="/" replace />
  const isAdmin = org?.role === 'Admin' || org?.role === 'Owner'
  const adminProjects = (projects.data ?? []).filter((p) => isAdmin || p.role === 'ProjectAdmin').map((p) => ({ id: p.project.id, name: p.project.name }))

  return (
    <div className="mx-auto max-w-5xl px-4 py-8">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-2xl font-semibold">{org?.name ?? 'Projetos'}</h1>
          <p className="text-sm text-slate-500">Projetos que você pode acessar.</p>
        </div>
        <div className="flex gap-2">
          {(isAdmin || adminProjects.length > 0) && (
            <Button variant="secondary" onClick={() => setInviting(true)}>
              Convidar
            </Button>
          )}
          {isAdmin && <Button onClick={() => setCreating(true)}>Novo projeto</Button>}
        </div>
      </div>

      <div className="mt-6">
        {projects.isLoading && <Spinner />}
        {projects.isError && <p role="alert" className="text-sm text-red-600">{errorMessage(projects.error)}</p>}
        {projects.data?.length === 0 && (
          <EmptyState title="Nenhum projeto ainda">
            {isAdmin ? (
              <Button onClick={() => setCreating(true)}>Criar o primeiro projeto</Button>
            ) : (
              'Peça a um administrador para adicionar você a um projeto.'
            )}
          </EmptyState>
        )}
        <ul className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
          {projects.data?.map(({ project, openTasks, myOpenTasks, role }) => (
            <li key={project.id}>
              <Link
                to={`/p/${project.id}`}
                className="block rounded-xl border border-slate-200 bg-white p-4 shadow-xs transition hover:border-brand-500 dark:border-slate-800 dark:bg-slate-900"
              >
                <div className="flex items-center gap-2">
                  <span className="rounded bg-brand-50 px-1.5 py-0.5 font-mono text-xs font-semibold text-brand-700 dark:bg-brand-700/30 dark:text-brand-100">{project.key}</span>
                  <h2 className="truncate font-medium">{project.name}</h2>
                </div>
                {project.description && <p className="mt-2 line-clamp-2 text-sm text-slate-500">{project.description}</p>}
                <p className="mt-3 text-xs text-slate-500">
                  {openTasks} abertas · {myOpenTasks} minhas · {roleLabel(role)}
                </p>
              </Link>
            </li>
          ))}
        </ul>
      </div>

      <CreateProjectDialog orgId={orgId} open={creating} onOpenChange={setCreating} />
      {inviting && <InviteDialog orgId={orgId} projects={adminProjects} open={inviting} onOpenChange={setInviting} />}
    </div>
  )
}

export const roleLabel = (r: ProjectRole) => ({ Viewer: 'Leitor', Editor: 'Editor', ProjectAdmin: 'Admin do projeto' })[r]

export function ProjectRedirect() {
  const { projectId = '' } = useParams()
  const q = useQuery({ queryKey: ['project', projectId], queryFn: () => api.get<{ boards: { id: string; archivedAt: string | null }[] }>(`/api/projects/${projectId}`) })
  if (q.isError) return <NotFound />
  if (!q.data) return <Spinner className="m-auto mt-24 size-6" />
  const board = q.data.boards.find((b) => !b.archivedAt) ?? q.data.boards[0]
  const search = window.location.search
  return <Navigate to={`/p/${projectId}/b/${board.id}${search}`} replace />
}

export function NotFound() {
  return (
    <div className="mx-auto max-w-md px-4 py-24 text-center">
      <h1 className="text-xl font-semibold">Não encontrado</h1>
      <p className="mt-2 text-sm text-slate-500">Este conteúdo não existe ou você não tem acesso a ele.</p>
      <Link to="/" className="mt-6 inline-block text-sm font-medium text-brand-600 hover:underline">
        Voltar ao início
      </Link>
    </div>
  )
}

export function useAcceptInvite() {
  const qc = useQueryClient()
  return useMutation({
    mutationFn: (token: string) => api.post<{ orgId: string; projectIds: string[] }>(`/api/invitations/${token}/accept`),
    onSuccess: () => qc.invalidateQueries({ queryKey: meKey }),
  })
}
