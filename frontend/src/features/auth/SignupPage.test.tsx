import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { api, ApiError } from '../../lib/api'
import { SignupPage } from './AuthPages'

vi.mock('../../lib/api', async (orig) => {
  const mod = await orig<typeof import('../../lib/api')>()
  return { ...mod, api: { ...mod.api, get: vi.fn(), post: vi.fn() } }
})

// FR-AUTH-001/003, BR-AUTH-003: confirmation + live policy feedback; the server stays the authority.
function renderSignup() {
  const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } })
  render(
    <QueryClientProvider client={qc}>
      <MemoryRouter>
        <SignupPage />
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

async function fill(password: string, confirm: string) {
  await userEvent.type(await screen.findByLabelText('Nome'), 'Ana Souza')
  await userEvent.type(screen.getByLabelText('E-mail'), 'ana@example.com')
  await userEvent.type(screen.getByLabelText('Senha'), password)
  await userEvent.type(screen.getByLabelText('Confirmar senha'), confirm)
}

describe('SignupPage', () => {
  beforeEach(() => {
    vi.mocked(api.get).mockReset().mockRejectedValue(new ApiError({ title: 'Não autenticado', status: 401, code: 'UNAUTHENTICATED' }))
    vi.mocked(api.post).mockReset()
  })

  it('blocks submission when the confirmation does not match', async () => {
    renderSignup()
    await fill('Demo@12345', 'Demo@12346')
    await userEvent.click(screen.getByRole('button', { name: 'Criar conta' }))
    expect(await screen.findByText('As senhas não coincidem.')).toBeInTheDocument()
    expect(api.post).not.toHaveBeenCalled()
  })

  it('blocks a weak password and shows which rules are missing', async () => {
    renderSignup()
    await fill('fraca', 'fraca')
    expect(screen.getByTestId('password-strength')).toHaveTextContent('Fraca')
    await userEvent.click(screen.getByRole('button', { name: 'Criar conta' }))
    expect(await screen.findByText(/A senha precisa de:.*caractere especial/)).toBeInTheDocument()
    expect(api.post).not.toHaveBeenCalled()
  })

  it('submits a strong, confirmed password without sending the confirmation field', async () => {
    vi.mocked(api.post).mockResolvedValueOnce({ id: 'u1', displayName: 'Ana Souza', email: 'ana@example.com', orgs: [] })
    renderSignup()
    await fill('Demo@12345!', 'Demo@12345!')
    expect(screen.getByText('✓ As senhas coincidem.')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Criar conta' }))
    await waitFor(() => expect(api.post).toHaveBeenCalledTimes(1))
    expect(vi.mocked(api.post).mock.calls[0][1]).toEqual({ displayName: 'Ana Souza', email: 'ana@example.com', password: 'Demo@12345!' })
  })

  it('shows the server message when the server rejects the password (never shown as accepted)', async () => {
    vi.mocked(api.post).mockRejectedValueOnce(
      new ApiError({ title: 'Dados inválidos', status: 422, code: 'VALIDATION_FAILED', errors: { password: ['Senha muito comum.'] } }),
    )
    renderSignup()
    await fill('Senha@123456', 'Senha@123456')
    await userEvent.click(screen.getByRole('button', { name: 'Criar conta' }))
    expect(await screen.findByText('Senha muito comum.')).toBeInTheDocument()
  })
})
