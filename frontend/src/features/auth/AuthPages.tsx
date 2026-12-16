import { zodResolver } from '@hookform/resolvers/zod'
import { useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { Link, Navigate, useNavigate, useSearchParams } from 'react-router'
import { z } from 'zod'
import { Button, Field, Input, Spinner } from '../../components/ui'
import { api, errorMessage, isApiError } from '../../lib/api'
import type { Me } from '../../lib/types'
import { homeFor, meKey, useMe } from './auth'

const loginSchema = z.object({
  email: z.string().trim().min(1, 'Informe o e-mail.').email('E-mail inválido.'),
  password: z.string().min(1, 'Informe a senha.'),
  rememberMe: z.boolean(),
})

const signupSchema = z.object({
  displayName: z.string().trim().min(1, 'Informe seu nome.').max(80, 'Máximo de 80 caracteres.'),
  email: z.string().trim().min(1, 'Informe o e-mail.').email('E-mail inválido.'),
  password: z.string().min(10, 'Mínimo de 10 caracteres.').max(128, 'Máximo de 128 caracteres.'),
})

function AuthShell({ title, children, footer }: { title: string; children: React.ReactNode; footer: React.ReactNode }) {
  return (
    <main className="flex min-h-full items-center justify-center px-4 py-12">
      <div className="w-full max-w-sm">
        <div className="mb-8 flex items-center justify-center gap-2">
          <img src="/favicon.svg" alt="" className="size-8" />
          <span className="text-xl font-semibold">Syncora</span>
        </div>
        <div className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm dark:border-slate-800 dark:bg-slate-900">
          <h1 className="mb-5 text-lg font-semibold">{title}</h1>
          {children}
        </div>
        <p className="mt-4 text-center text-sm text-slate-500">{footer}</p>
      </div>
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
      title="Entrar"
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
          <Input id="password" type="password" autoComplete="current-password" invalid={!!formState.errors.password} {...register('password')} />
        </Field>
        <label className="flex items-center gap-2 text-sm">
          <input type="checkbox" className="size-4 rounded border-slate-300" {...register('rememberMe')} /> Manter conectado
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
  const { register, handleSubmit, formState, setError } = useForm({
    resolver: zodResolver(signupSchema),
    defaultValues: { displayName: '', email: params.get('email') ?? '', password: '' },
  })

  if (me.isLoading) return <Spinner className="m-auto mt-24 size-6" />
  if (me.data) return <Navigate to={safeNext(params) ?? homeFor(me.data)} replace />

  const onSubmit = handleSubmit(async (values) => {
    setFormError(null)
    try {
      done(await api.post<Me>('/api/auth/signup', values, { retries: 0 }))
    } catch (e) {
      if (isApiError(e) && e.problem.errors) {
        for (const [field, msgs] of Object.entries(e.problem.errors))
          if (field === 'displayName' || field === 'email' || field === 'password') setError(field, { message: msgs[0] })
      } else if (isApiError(e) && e.code === 'EMAIL_TAKEN') setError('email', { message: e.message })
      else setFormError(errorMessage(e))
    }
  })

  return (
    <AuthShell
      title="Criar conta"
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
        <Field label="Senha" htmlFor="password" error={formState.errors.password?.message} hint="Pelo menos 10 caracteres.">
          <Input id="password" type="password" autoComplete="new-password" invalid={!!formState.errors.password} {...register('password')} />
        </Field>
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
