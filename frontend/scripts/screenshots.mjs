// Captures the README screenshots from a running instance seeded by scripts/seed-demo.mjs.
//   cd frontend && node scripts/screenshots.mjs [baseUrl] [outDir]
import { chromium } from '@playwright/test'
import fs from 'node:fs'
import path from 'node:path'

const BASE = process.argv[2] ?? 'http://localhost:8080'
const OUT = path.resolve(process.argv[3] ?? '../docs/screenshots')
const PASSWORD = process.env.DEMO_PASSWORD ?? 'Demo@12345'
fs.mkdirSync(OUT, { recursive: true })
const shot = (page, name, opts = {}) => page.screenshot({ path: path.join(OUT, `${name}.png`), ...opts })
const pause = (ms) => new Promise((r) => setTimeout(r, ms))

const browser = await chromium.launch()
async function actor(email, viewport = { width: 1440, height: 900 }) {
  const ctx = await browser.newContext({ viewport, deviceScaleFactor: 1.5, locale: 'pt-BR' })
  const page = await ctx.newPage()
  await page.goto(`${BASE}/login`)
  await page.getByLabel('E-mail').fill(email)
  await page.getByLabel('Senha', { exact: true }).fill(PASSWORD)
  await page.getByRole('button', { name: 'Entrar' }).click()
  await page.waitForURL((u) => !u.pathname.startsWith('/login'))
  await pause(800)
  return page
}
const openBoard = async (page, project) => {
  await page.goto(`${BASE}/`)
  await page.getByText(project).first().click()
  await page.locator('[data-testid="connection-status"][data-status="connected"]').waitFor()
  await pause(1200)
}

// 1–2. Auth screens (anonymous)
{
  const ctx = await browser.newContext({ viewport: { width: 1440, height: 900 }, deviceScaleFactor: 1.5 })
  const page = await ctx.newPage()
  await page.goto(`${BASE}/login`)
  await pause(600)
  await shot(page, '01-login')
  await page.goto(`${BASE}/signup`)
  await page.getByLabel('Nome').fill('Fernanda Alves')
  await page.getByLabel('E-mail').fill('fernanda@empresa.com')
  await page.getByLabel('Senha', { exact: true }).fill('Kanban#2026')
  await page.getByLabel('Confirmar senha').fill('Kanban#2026')
  await pause(500)
  await shot(page, '02-signup')
  await ctx.close()
}

const ana = await actor('ana@syncora.dev')

// 3. Projects
await pause(800)
await shot(ana, '03-projects')

// 4. Board
await openBoard(ana, 'Lançamento App Mobile')
await shot(ana, '04-board')

// 5. Task with comments and mentions
await ana.getByText('Crash ao girar a tela').click()
await ana.getByTestId('task-drawer').getByText('Reproduzi no Pixel 8', { exact: false }).waitFor()
await pause(600)
await shot(ana, '05-task')
await ana.keyboard.press('Escape')

// 6. Notifications
await ana.getByRole('button', { name: /^Notificações/ }).click()
await pause(800)
await shot(ana, '06-notifications')
await ana.keyboard.press('Escape')

// 7. Real time: two people on the same board, side by side
const bruno = await actor('bruno@syncora.dev', { width: 960, height: 860 })
const ana2 = await actor('ana@syncora.dev', { width: 960, height: 860 })
for (const p of [ana2, bruno]) await openBoard(p, 'Plataforma de Pagamentos')
await bruno.getByText('Webhooks com assinatura HMAC').click()
await pause(1500)
await shot(ana2, 'tmp-left')
await shot(bruno, 'tmp-right')
{
  const ctx = await browser.newContext({ viewport: { width: 1940, height: 920 }, deviceScaleFactor: 1 })
  const page = await ctx.newPage()
  const img = (n) => `data:image/png;base64,${fs.readFileSync(path.join(OUT, `${n}.png`)).toString('base64')}`
  await page.setContent(`<body style="margin:0;background:linear-gradient(135deg,#4f46e5,#a855f7,#ec4899);display:flex;gap:20px;padding:30px 0 0;justify-content:center;font-family:system-ui">
    <figure style="margin:0;text-align:center;color:#fff"><img src="${img('tmp-left')}" style="width:940px;border-radius:12px;box-shadow:0 20px 50px #0005"><figcaption style="margin-top:8px;font-weight:600">Ana Souza</figcaption></figure>
    <figure style="margin:0;text-align:center;color:#fff"><img src="${img('tmp-right')}" style="width:940px;border-radius:12px;box-shadow:0 20px 50px #0005"><figcaption style="margin-top:8px;font-weight:600">Bruno Lima</figcaption></figure></body>`)
  await shot(page, '07-realtime', { fullPage: true })
  await ctx.close()
}
fs.rmSync(path.join(OUT, 'tmp-left.png'))
fs.rmSync(path.join(OUT, 'tmp-right.png'))

// 8. Edit conflict: Bruno edits a title that Ana has just saved — nothing is overwritten.
await openBoard(ana, 'Lançamento App Mobile')
await openBoard(bruno, 'Lançamento App Mobile')
const title = 'Tela de configurações de privacidade'
await ana.getByText(title).click()
await bruno.getByText(title).click()
const bTitle = bruno.getByTestId('task-drawer').getByLabel('Título')
const aTitle = ana.getByTestId('task-drawer').getByLabel('Título')
await bTitle.click()
await bTitle.fill(`${title} (v2)`)
await aTitle.fill(`${title} e LGPD`)
await aTitle.press('Enter')
await ana.getByText('Salvo').waitFor()
await bTitle.press('Enter')
await bruno.getByTestId('conflict-dialog').waitFor()
await pause(500)
await shot(bruno, '08-conflict')
await bruno.getByRole('button', { name: 'Manter a atual' }).click()

await browser.close()
console.log(`screenshots em ${OUT}`)
