import { useQuery } from '@tanstack/react-query'
import { Link, useNavigate, useParams } from 'react-router'
import { Button, Spinner } from '../../components/ui'
import { api, errorMessage } from '../../lib/api'
import { useMe } from '../auth/auth'
import { useAcceptInvite } from '../orgs/OrgPages'

interface Preview {
  orgName: string
  invitedBy: string
  emailMasked: string
}

/** UF-03: public invitation preview; accepting requires a session (login/signup then come back here). */
export function InvitePage() {
  const { token = '' } = useParams()
  const me = useMe()
  const navigate = useNavigate()
  const accept = useAcceptInvite()
  const preview = useQuery({ queryKey: ['invite', token], queryFn: () => api.get<Preview>(`/api/invitations/${token}`), retry: false })
  const next = encodeURIComponent(`/invite/${token}`)

  if (preview.isLoading || me.isLoading) return <Spinner className="m-auto mt-24 size-6" />
  if (preview.isError)
    return (
      <div className="mx-auto max-w-md px-4 py-24 text-center">
        <h1 className="text-xl font-semibold">Convite indisponível</h1>
        <p className="mt-2 text-sm text-slate-500">{errorMessage(preview.error)}</p>
        <Link to="/" className="mt-6 inline-block text-sm font-medium text-brand-600 hover:underline">
          Ir para o início
        </Link>
      </div>
    )

  const p = preview.data!
  return (
    <div className="mx-auto max-w-md px-4 py-24">
      <div className="rounded-xl border border-slate-200 bg-white p-6 shadow-sm dark:border-slate-800 dark:bg-slate-900">
        <h1 className="text-lg font-semibold">Convite para {p.orgName}</h1>
        <p className="mt-2 text-sm text-slate-500">
          {p.invitedBy} convidou {p.emailMasked} para colaborar no Syncora.
        </p>
        {me.data ? (
          <div className="mt-6 space-y-3">
            {accept.isError && (
              <p role="alert" className="text-sm text-red-600">
                {errorMessage(accept.error)}
              </p>
            )}
            <Button
              busy={accept.isPending}
              onClick={() =>
                accept.mutate(token, {
                  onSuccess: (r) => navigate(r.projectIds.length === 1 ? `/p/${r.projectIds[0]}` : `/o/${r.orgId}`, { replace: true }),
                })
              }
            >
              Aceitar convite como {me.data.displayName}
            </Button>
          </div>
        ) : (
          <div className="mt-6 flex gap-2">
            <Button onClick={() => navigate(`/signup?next=${next}`)}>Criar conta</Button>
            <Button variant="secondary" onClick={() => navigate(`/login?next=${next}`)}>
              Já tenho conta
            </Button>
          </div>
        )}
      </div>
    </div>
  )
}
