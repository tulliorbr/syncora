import { expect, type Browser, type Page } from '@playwright/test'

export const uid = () => Math.random().toString(36).slice(2, 8)

export interface Actor {
  page: Page
  name: string
  email: string
}

/** Each actor gets its own browser context: separate cookies, storage and SignalR connection. */
export async function newActor(browser: Browser, name: string): Promise<Actor> {
  const context = await browser.newContext()
  const page = await context.newPage()
  return { page, name, email: `${name.toLowerCase()}-${uid()}@e2e.dev` }
}

/** Meets BR-AUTH-003 (length, upper/lower case, 2 digits, special character). */
export const E2E_PASSWORD = 'Correct horse 42!'

export async function signup(a: Actor, path = '/signup') {
  await a.page.goto(path)
  await a.page.getByLabel('Nome').fill(a.name)
  await a.page.getByLabel('E-mail').fill(a.email)
  await a.page.getByLabel('Senha', { exact: true }).fill(E2E_PASSWORD)
  await a.page.getByLabel('Confirmar senha').fill(E2E_PASSWORD)
  await a.page.getByRole('button', { name: 'Criar conta' }).click()
}

/** Ana creates org + project and invites Bob as Editor; Bob joins through the invitation link. Both end on the board. */
export async function setupTeam(browser: Browser) {
  const ana = await newActor(browser, 'Ana')
  const bob = await newActor(browser, 'Bob')

  await signup(ana)
  await ana.page.getByLabel('Nome da organização').fill(`Acme ${uid()}`)
  await ana.page.getByRole('button', { name: 'Criar organização' }).click()
  await ana.page.getByRole('button', { name: 'Novo projeto' }).click()
  await ana.page.getByLabel('Nome', { exact: true }).fill('Lançamento')
  await ana.page.getByRole('button', { name: 'Criar projeto' }).click()
  await expect(ana.page.getByTestId('column-A fazer')).toBeVisible()
  const boardUrl = ana.page.url()

  await ana.page.getByRole('button', { name: 'Membros' }).click()
  await ana.page.getByRole('button', { name: 'Convidar para este projeto' }).click()
  await ana.page.getByLabel('E-mail').fill(bob.email)
  await ana.page.getByRole('button', { name: 'Gerar convite' }).click()
  const link = await ana.page.getByTestId('invite-link').inputValue()
  await ana.page.getByRole('button', { name: 'Concluir' }).click()
  await ana.page.keyboard.press('Escape')

  await bob.page.goto(new URL(link).pathname)
  await bob.page.getByRole('button', { name: 'Criar conta' }).click()
  await bob.page.getByLabel('Nome').fill(bob.name)
  await bob.page.getByLabel('E-mail').fill(bob.email)
  await bob.page.getByLabel('Senha', { exact: true }).fill(E2E_PASSWORD)
  await bob.page.getByLabel('Confirmar senha').fill(E2E_PASSWORD)
  await bob.page.getByRole('button', { name: 'Criar conta' }).click()
  await bob.page.getByRole('button', { name: /Aceitar convite/ }).click()
  await expect(bob.page.getByTestId('column-A fazer')).toBeVisible()
  await expect(bob.page).toHaveURL(new RegExp(new URL(boardUrl).pathname))

  for (const a of [ana, bob]) await expect(a.page.getByTestId('connection-status')).toHaveAttribute('data-status', 'connected')
  return { ana, bob }
}

export async function createTask(a: Actor, column: string, title: string) {
  const col = a.page.getByTestId(`column-${column}`)
  await col.getByRole('button', { name: '+ Nova tarefa' }).click()
  await col.getByLabel('Título da nova tarefa').fill(title)
  await col.getByRole('button', { name: 'Adicionar' }).click()
  await expect(col.getByTestId('task-card').filter({ hasText: title })).toBeVisible()
  await col.getByRole('button', { name: 'Cancelar' }).click()
}

export const card = (a: Actor, column: string, title: string) => a.page.getByTestId(`column-${column}`).getByTestId('task-card').filter({ hasText: title })

/** Pointer drag with intermediate moves (dnd-kit needs movement past its activation distance). */
export async function drag(a: Actor, title: string, from: string, to: string) {
  const source = card(a, from, title)
  const target = a.page.getByTestId(`column-${to}`)
  const s = (await source.boundingBox())!
  const t = (await target.boundingBox())!
  await a.page.mouse.move(s.x + s.width / 2, s.y + s.height / 2)
  await a.page.mouse.down()
  await a.page.mouse.move(s.x + s.width / 2 + 10, s.y + s.height / 2, { steps: 5 })
  await a.page.mouse.move(t.x + t.width / 2, t.y + 80, { steps: 15 })
  await a.page.mouse.up()
}
