import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { api, ApiError } from '../../lib/api'
import type { Member } from '../../lib/types'
import { CommentComposer, renderBody } from './TaskDrawer'

vi.mock('../../lib/api', async (orig) => {
  const mod = await orig<typeof import('../../lib/api')>()
  return { ...mod, api: { ...mod.api, post: vi.fn() } }
})


const members: Member[] = [{ userId: '11111111-1111-1111-1111-111111111111', displayName: 'Bob Silva', email: '', avatarColor: '#123456', role: 'Editor', via: 'project' }]

describe('CommentComposer', () => {
  beforeEach(() => vi.mocked(api.post).mockReset())

  it('inserts a mention token through autocomplete', async () => {
    render(<CommentComposer taskId="t1" members={members} onPosted={() => {}} />)
    const box = screen.getByLabelText('Novo comentário')
    await userEvent.type(box, 'oi @bo')
    await userEvent.click(screen.getByRole('option', { name: /Bob Silva/ }))
    expect(box).toHaveValue('oi @[Bob Silva](11111111-1111-1111-1111-111111111111) ')
  })

  it('keeps the text and shows the error when the server rejects it (never shown as saved)', async () => {
    vi.mocked(api.post).mockRejectedValueOnce(new ApiError({ title: 'A tarefa foi arquivada.', status: 409, code: 'TASK_ARCHIVED' }))
    const onPosted = vi.fn()
    render(<CommentComposer taskId="t1" members={members} onPosted={onPosted} />)
    await userEvent.type(screen.getByLabelText('Novo comentário'), 'meu comentário')
    await userEvent.click(screen.getByRole('button', { name: 'Comentar' }))
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('A tarefa foi arquivada.'))
    expect(screen.getByLabelText('Novo comentário')).toHaveValue('meu comentário')
    expect(onPosted).not.toHaveBeenCalled()
  })

  it('clears only after the server accepted it', async () => {
    vi.mocked(api.post).mockResolvedValueOnce({})
    const onPosted = vi.fn()
    render(<CommentComposer taskId="t1" members={members} onPosted={onPosted} />)
    await userEvent.type(screen.getByLabelText('Novo comentário'), 'ok')
    await userEvent.click(screen.getByRole('button', { name: 'Comentar' }))
    await waitFor(() => expect(onPosted).toHaveBeenCalled())
    expect(screen.getByLabelText('Novo comentário')).toHaveValue('')
  })
})

describe('renderBody', () => {
  it('renders mention tokens as @Name', () => {
    render(<p>{renderBody('olá @[Bob Silva](11111111-1111-1111-1111-111111111111)!')}</p>)
    expect(screen.getByText('@Bob Silva')).toBeInTheDocument()
  })
})
