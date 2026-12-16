import { zodResolver } from '@hookform/resolvers/zod'
import { useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { Link, Navigate, useNavigate, useSearchParams } from 'react-router'
import { z } from 'zod'
import { Button, Field, Input, Spinner } from '../../components/ui'
import { api, errorMessage, isApiError } from '../../lib/api'
import type { Me } from '../../lib/types'
import { passwordRules, PASSWORD } from '../../lib/passwordPolicy'
import { homeFor, meKey, useMe } from './auth'
import { PasswordInput, PasswordRequirements } from './PasswordField'

const loginSchema = z.object({
  email: z.string().trim().min(1, 'Informe o e-mail.').email('E-mail inválido.'),
  password: z.string().min(1, 'Informe a senha.'),
  rememberMe: z.boolean(),
})

const signupSchema = z
  .object({
    displayName: z.string().trim().min(1, 'Informe seu nome.').max(80, 'Máximo de 80 caracteres.'),
    email: z.string().trim().min(1, 'Informe o e-mail.').email('E-mail inválido.'),
    password: z
      .string()
      .max(PASSWORD.maxLength, `Máximo de ${PASSWORD.maxLength} caracteres.`)
      .superRefine((p, ctx) => {
        const missing = passwordRules.filter((r) => !r.met(p))
        if (missing.length) ctx.addIssue({ code: 'custom', message: `A senha precisa de: ${missing.map((r) => r.label.toLowerCase()).join(', ')}.` })
      }),
    confirmPassword: z.string().min(1, 'Confirme a senha.'),
  })
  .refine((v) => v.password === v.confirmPassword, { path: ['confirmPassword'], message: 'As senhas não coincidem.' })

const features = [
  { title: 'Tempo real de verdade', text: 'Cartões, comentários e presença aparecem para todo o time na hora, sem recarregar.' },
  { title: 'Nada se perde', text: 'Edições simultâneas são detectadas e você decide o que fica. Ficou offline? Sincroniza ao voltar.' },
  { title: 'Seguro por padrão', text: 'Sessão em cookie HttpOnly, proteção CSRF, bloqueio após tentativas e permissões por projeto.' },
]

function ShieldIcon({ className }: { className?: string }) {
  return (
    <svg viewBox="0 0 24 24" className={className} fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <path d="M12 3 4 6v6c0 4.5 3.4 8.3 8 9 4.6-.7 8-4.5 8-9V6l-8-3Z" />
      <path d="m9 12 2 2 4-4" />
    </svg>
  )
}

function AuthShell({ title, subtitle, children, footer }: { title: string; subtitle: string; children: React.ReactNode; footer: React.ReactNode }) {
  return (
    <main className="grid min-h-full lg:grid-cols-[minmax(0,5fr)_minmax(0,6fr)]">
      <aside className="relative hidden overflow-hidden bg-gradient-to-br from-brand-600 via-indigo-600 to-violet-700 p-12 text-white lg:flex lg:flex-col lg:justify-between">
        <div aria-hidden="true" className="pointer-events-none absolute -right-24 -top-24 size-96 rounded-full bg-white/10 blur-3xl" />
        <div aria-hidden="true" className="pointer-events-none absolute -bottom-32 -left-16 size-96 rounded-full bg-violet-400/20 blur-3xl" />
        <div className="relative flex items-center gap-2.5">
          <span className="flex size-9 items-center justify-center rounded-lg bg-white shadow-sm">
            <img src="/favicon.svg" alt="" className="size-6" />
          </span>
          <span className="text-xl font-semibold tracking-tight">Syncora</span>
        </div>
        <div className="relative max-w-md">
          <h2 className="text-3xl font-semibold leading-tight tracking-tight">Seu time no mesmo quadro, ao mesmo tempo.</h2>
          <p className="mt-3 text-indigo-100">Projetos, quadros Kanban e tarefas com colaboração em tempo real.</p>
          <ul className="mt-10 space-y-6">
            {features.map((f) => (
              <li key={f.title} className="flex gap-3">
                <span className="mt-0.5 flex size-6 shrink-0 items-center justify-center rounded-full bg-white/15 text-xs ring-1 ring-white/25" aria-hidden="true">
                  ✓
                </span>
                <div>
                  <p className="font-medium">{f.title}</p>
                  <p className="text-sm text-indigo-100/90">{f.text}</p>
                </div>
              </li>
            ))}
          </ul>
        </div>
        <p className="relative text-xs text-indigo-200">© {new Date().getFullYear()} Syncora · projeto de portfólio</p>
      </aside>

      <section className="flex items-center justify-center px-4 py-12 sm:px-8">
        <div className="w-full max-w-md">
          <div className="mb-8 flex items-center gap-2 lg:hidden">
            <img src="/favicon.svg" alt="" className="size-8" />
            <span className="text-xl font-semibold">Syncora</span>
          </div>
          <h1 className="text-2xl font-semibold tracking-tight">{title}</h1>
          <p className="mt-1 text-sm text-slate-500 dark:text-slate-400">{subtitle}</p>
          <div className="mt-8 rounded-2xl border border-slate-200 bg-white p-6 shadow-sm sm:p-8 dark:border-slate-800 dark:bg-slate-900">{children}</div>
          <p className="mt-6 text-center text-sm text-slate-500">{footer}</p>
          <p className="mt-6 flex items-center justify-center gap-1.5 text-xs text-slate-400">
            <ShieldIcon className="size-3.5" /> Seus dados trafegam protegidos e sua senha é armazenada com hash.
          </p>
        </div>
      </section>
    </main>
  )
}

/** Only same-origin relative paths are accepted as a post-login destination (no open redirect). */
function safeNext(params: URLSearchParams) {
  const next = params.get('next')
  return next && next.startsWith('/') && !next.startsWith('//') ? next : null
}

function useAfterAuth() {
  const qc = useQueryClient()
  const navigate = useNavigate()
  const [params] = useSearchParams()
  return (me: Me) => {
    qc.setQueryData(meKey, me)
    navigate(safeNext(params) ?? homeFor(me), { replace: true })
  }
}

export function LoginPage() {
  const me = useMe()
  const done = useAfterAuth()
  const [params] = useSearchParams()
  const [formError, setFormError] = useState<string | null>(null)
  const { register, handleSubmit, formState } = useForm({ resolver: zodResolver(loginSchema), defaultValues: { email: '', password: '', rememberMe: true } })

  if (me.isLoading) return <Spinner className="m-auto mt-24 size-6" />
  if (me.data) return <Navigate to={safeNext(params) ?? homeFor(me.data)} replace />

  const onSubmit = handleSubmit(async (values) => {
    setFormError(null)
    try {
      done(await api.post<Me>('/api/auth/login', values, { retries: 0 }))
    } catch (e) {
      setFormError(isApiError(e) && e.status === 429 ? 'Muitas tentativas. Aguarde um minuto.' : errorMessage(e))
    }
  })

  return (
    <AuthShell
      title="Bem-vindo de volta"
      subtitle="Entre para continuar de onde seu time parou."
      footer={
        <>
          Ainda não tem conta? <Link className="font-medium text-brand-600 hover:underline" to={`/signup${params.size ? `?${params}` : ''}`}>Criar conta</Link>
        </>
      }
    >
      <form onSubmit={onSubmit} className="space-y-4" noValidate>
        <Field label="E-mail" htmlFor="email" error={formState.errors.email?.message}>
          <Input id="email" type="email" autoComplete="email" autoFocus invalid={!!formState.errors.email} {...register('email')} />
        </Field>
        <Field label="Senha" htmlFor="password" error={formState.errors.password?.message}>
          <PasswordInput id="password" autoComplete="current-password" invalid={!!formState.errors.password} {...register('password')} />
        </Field>
        <label className="flex items-center gap-2 text-sm">
          <input type="checkbox" className="size-4 rounded border-slate-300 accent-brand-600" {...register('rememberMe')} /> Manter conectado
        </label>
        {formError && (
          <p role="alert" className="rounded-md bg-red-50 px-3 py-2 text-sm text-red-700 dark:bg-red-950 dark:text-red-300">
            {formError}
          </p>
        )}
        <Button type="submit" className="w-full" busy={formState.isSubmitting}>
          Entrar
        </Button>
      </form>
    </AuthShell>
  )
}

export function SignupPage() {
  const me = useMe()
  const done = useAfterAuth()
  const [params] = useSearchParams()
  const [formError, setFormError] = useState<string | null>(null)
  const { register, handleSubmit, formState, setError, watch } = useForm({
    resolver: zodResolver(signupSchema),
    defaultValues: { displayName: '', email: params.get('email') ?? '', password: '', confirmPassword: '' },
  })

  const password = watch('password')
  const confirm = watch('confirmPassword')

  if (me.isLoading) return <Spinner className="m-auto mt-24 size-6" />
  if (me.data) return <Navigate to={safeNext(params) ?? homeFor(me.data)} replace />

  const onSubmit = handleSubmit(async (values) => {
    setFormError(null)
    try {
      const { confirmPassword: _confirm, ...body } = values
      done(await api.post<Me>('/api/auth/signup', body, { retries: 0 }))
    } catch (e) {
      if (isApiError(e) && e.problem.errors) {
        for (const [field, msgs] of Object.entries(e.problem.errors))
          if (field === 'displayName' || field === 'email' || field === 'password') setError(field, { message: msgs.join(' ') })
      } else if (isApiError(e) && e.code === 'EMAIL_TAKEN') setError('email', { message: e.message })
      else setFormError(errorMessage(e))
    }
  })

  return (
    <AuthShell
      title="Crie sua conta"
      subtitle="Leva menos de um minuto. Sem cartão de crédito."
      footer={
        <>
          Já tem conta? <Link className="font-medium text-brand-600 hover:underline" to={`/login${params.size ? `?${params}` : ''}`}>Entrar</Link>
        </>
      }
    >
      <form onSubmit={onSubmit} className="space-y-4" noValidate>
        <Field label="Nome" htmlFor="displayName" error={formState.errors.displayName?.message}>
          <Input id="displayName" autoComplete="name" autoFocus invalid={!!formState.errors.displayName} {...register('displayName')} />
        </Field>
        <Field label="E-mail" htmlFor="email" error={formState.errors.email?.message}>
          <Input id="email" type="email" autoComplete="email" invalid={!!formState.errors.email} {...register('email')} />
        </Field>
        <Field label="Senha" htmlFor="password" error={formState.errors.password?.message}>
          <PasswordInput id="password" autoComplete="new-password" aria-describedby="password-rules" invalid={!!formState.errors.password} {...register('password')} />
        </Field>
        <div id="password-rules">
          <PasswordRequirements value={password} />
        </div>
        <Field label="Confirmar senha" htmlFor="confirmPassword" error={formState.errors.confirmPassword?.message}>
          <PasswordInput id="confirmPassword" autoComplete="new-password" invalid={!!formState.errors.confirmPassword} {...register('confirmPassword')} />
        </Field>
        {confirm && !formState.errors.confirmPassword && (
          <p className={password === confirm ? 'text-xs text-emerald-600' : 'text-xs text-slate-500'} aria-live="polite">
            {password === confirm ? '✓ As senhas coincidem.' : 'As senhas ainda não coincidem.'}
          </p>
        )}
        {formError && (
          <p role="alert" className="rounded-md bg-red-50 px-3 py-2 text-sm text-red-700 dark:bg-red-950 dark:text-red-300">
            {formError}
          </p>
        )}
        <Button type="submit" className="w-full" busy={formState.isSubmitting}>
          Criar conta
        </Button>
      </form>
    </AuthShell>
  )
}
