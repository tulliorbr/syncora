import { expect, test } from '@playwright/test'
import { card, createTask, drag, setupTeam, uid } from './helpers'

// Multi-user E2E (SPEC-TEST §5): two independent browser contexts against the real API + PostgreSQL.

test('a task created by one user appears for the other without reload, and moves propagate both ways', async ({ browser }) => {
  const { ana, bob } = await setupTeam(browser)
  const title = `Configurar CI ${uid()}`

  await createTask(ana, 'A fazer', title)
  await expect(card(bob, 'A fazer', title)).toBeVisible()

  await drag(bob, title, 'A fazer', 'Em andamento')
  await expect(card(bob, 'Em andamento', title)).toBeVisible()
  await expect(card(ana, 'Em andamento', title)).toBeVisible()
  await expect(card(ana, 'A fazer', title)).toHaveCount(0)
})

test('presence shows who is online in the project', async ({ browser }) => {
  const { ana, bob } = await setupTeam(browser)
  await expect(ana.page.getByTestId('presence').getByRole('group')).toHaveAttribute('aria-label', /Bob/)
  await expect(bob.page.getByTestId('presence').getByRole('group')).toHaveAttribute('aria-label', /Ana/)

  await bob.page.context().close()
  // 10 s offline grace (SPEC-PRES) before Bob disappears.
  await expect(ana.page.getByTestId('presence').getByRole('group')).not.toHaveAttribute('aria-label', /Bob/, { timeout: 25_000 })
})

test('concurrent edit of the same field: the stale edit is NOT shown as saved and the user resolves the conflict', async ({ browser }) => {
  const { ana, bob } = await setupTeam(browser)
  const title = `Revisar contrato ${uid()}`
  await createTask(ana, 'A fazer', title)

  await card(ana, 'A fazer', title).click()
  await card(bob, 'A fazer', title).click()
  const anaTitle = ana.page.getByTestId('task-drawer').getByLabel('Título')
  const bobTitle = bob.page.getByTestId('task-drawer').getByLabel('Título')

  // Bob starts editing first (his base version is captured on focus)…
  await bobTitle.click()
  await bobTitle.fill(`${title} (Bob)`)
  // …while Ana saves her change.
  await anaTitle.fill(`${title} (Ana)`)
  await anaTitle.press('Enter')
  await expect(ana.page.getByText('Salvo')).toBeVisible()

  await bobTitle.press('Enter')
  const dialog = bob.page.getByTestId('conflict-dialog')
  await expect(dialog).toBeVisible()
  await expect(dialog).toContainText(`${title} (Ana)`)
  await expect(dialog).toContainText(`${title} (Bob)`)
  await bob.page.getByRole('button', { name: 'Manter a atual' }).click()

  // Nothing of Bob's rejected edit is persisted anywhere.
  await bob.page.keyboard.press('Escape')
  await expect(card(bob, 'A fazer', `${title} (Ana)`)).toBeVisible()
  await ana.page.keyboard.press('Escape')
  await expect(card(ana, 'A fazer', `${title} (Ana)`)).toBeVisible()
  await expect(ana.page.getByText(`${title} (Bob)`)).toHaveCount(0)
})

test('edits to different fields of the same task merge without conflict', async ({ browser }) => {
  const { ana, bob } = await setupTeam(browser)
  const title = `Planejar sprint ${uid()}`
  await createTask(ana, 'A fazer', title)
  await card(ana, 'A fazer', title).click()
  await card(bob, 'A fazer', title).click()

  await ana.page.getByTestId('task-drawer').getByLabel('Prioridade').selectOption('high')
  await bob.page.getByTestId('task-drawer').getByLabel('Descrição').fill('Escopo da sprint 1')
  await bob.page.getByTestId('task-drawer').getByLabel('Título').click() // blur → save

  await expect(bob.page.getByTestId('conflict-dialog')).toHaveCount(0)
  await expect(ana.page.getByTestId('task-drawer').getByLabel('Descrição')).toHaveValue('Escopo da sprint 1')
  await expect(bob.page.getByTestId('task-drawer').getByLabel('Prioridade')).toHaveValue('high')
})

test('a user who was offline catches up on everything missed after reconnecting', async ({ browser }) => {
  const { ana, bob } = await setupTeam(browser)
  await bob.page.context().setOffline(true)
  await expect(bob.page.getByTestId('connection-status')).not.toHaveAttribute('data-status', 'connected', { timeout: 30_000 })

  const t1 = `Offline 1 ${uid()}`
  const t2 = `Offline 2 ${uid()}`
  await createTask(ana, 'A fazer', t1)
  await createTask(ana, 'A fazer', t2)
  await drag(ana, t1, 'A fazer', 'Concluído')
  await expect(card(ana, 'Concluído', t1)).toBeVisible()

  await bob.page.context().setOffline(false)
  await expect(bob.page.getByTestId('connection-status')).toHaveAttribute('data-status', 'connected', { timeout: 45_000 })
  await expect(card(bob, 'Concluído', t1)).toBeVisible()
  await expect(card(bob, 'A fazer', t2)).toBeVisible()
})

test('a mention notifies the mentioned user in real time', async ({ browser }) => {
  const { ana, bob } = await setupTeam(browser)
  const title = `Aprovar layout ${uid()}`
  await createTask(ana, 'A fazer', title)
  await card(ana, 'A fazer', title).click()

  const box = ana.page.getByLabel('Novo comentário')
  await box.click()
  await box.pressSequentially('Pode revisar @Bo')
  await ana.page.getByRole('option', { name: /Bob/ }).click()
  await ana.page.getByRole('button', { name: 'Comentar' }).click()
  await expect(ana.page.getByTestId('comment')).toContainText('@Bob')

  await expect(bob.page.getByRole('button', { name: /Notificações: 1 não lida/ })).toBeVisible()
  await expect(card(bob, 'A fazer', title)).toContainText('1')
})


test('a member removed while viewing the board loses access immediately', async ({ browser }) => {
  const { ana, bob } = await setupTeam(browser)
  await ana.page.getByRole('button', { name: 'Membros' }).click()
  const bobId = await ana.page.evaluate(async () => {
    const path = location.pathname.split('/')
    const members = await (await fetch(`/api/projects/${path[2]}/members`)).json()
    return members.find((m: { displayName: string }) => m.displayName === 'Bob').userId as string
  })
  await ana.page.evaluate(async (id) => {
    const xsrf = decodeURIComponent(document.cookie.match(/XSRF-TOKEN=([^;]+)/)![1])
    const projectId = location.pathname.split('/')[2]
    const res = await fetch(`/api/projects/${projectId}/members/${id}`, {
      method: 'DELETE',
      headers: { 'X-XSRF-TOKEN': xsrf, 'Idempotency-Key': crypto.randomUUID() },
    })
    if (!res.ok) throw new Error(`remove failed ${res.status}`)
  }, bobId)

  await expect(bob.page.getByRole('heading', { name: 'Acesso removido' })).toBeVisible()
  await expect(bob.page.getByTestId('task-card')).toHaveCount(0)
})
