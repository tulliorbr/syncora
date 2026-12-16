#!/usr/bin/env node
// Seeds a rich demo workspace through the public API — the same path the UI uses, so every change goes through
// authorization, validation, the outbox and the activity log. Safe to run against production: it paces itself on
// HTTP 429 (Retry-After) and creates exactly 5 accounts, the signup limit per IP per hour.
//
//   node scripts/seed-demo.mjs [baseUrl]          (default http://localhost:8080)
//   DEMO_PASSWORD='...' node scripts/seed-demo.mjs https://your-app.onrender.com
const BASE = (process.argv[2] ?? 'http://localhost:8080').replace(/\/$/, '')
const PASSWORD = process.env.DEMO_PASSWORD ?? 'Demo@12345'

class Session {
  jar = new Map()
  constructor(name) { this.name = name }
  async req(method, path, body, attempt = 0) {
    const headers = { 'Content-Type': 'application/json', Origin: BASE }
    if (method !== 'GET') {
      if (!this.jar.has('XSRF-TOKEN')) await this.req('GET', '/api/auth/antiforgery')
      headers['X-XSRF-TOKEN'] = decodeURIComponent(this.jar.get('XSRF-TOKEN') ?? '')
      headers['Idempotency-Key'] = crypto.randomUUID()
    }
    headers.Cookie = [...this.jar].map(([k, v]) => `${k}=${v}`).join('; ')
    const res = await fetch(BASE + path, { method, headers, body: body ? JSON.stringify(body) : undefined })
    for (const c of res.headers.getSetCookie()) {
      const [kv] = c.split(';')
      const i = kv.indexOf('=')
      this.jar.set(kv.slice(0, i), kv.slice(i + 1))
    }
    if ((res.status === 429 || res.status === 503) && attempt < 30) {
      const wait = Number(res.headers.get('Retry-After') ?? 5)
      process.stdout.write(`  … limite atingido, aguardando ${wait}s\n`)
      await new Promise((r) => setTimeout(r, wait * 1000))
      return this.req(method, path, body, attempt + 1)
    }
    const text = await res.text()
    if (!res.ok) throw new Error(`${this.name}: ${method} ${path} -> ${res.status} ${text}`)
    const json = text ? JSON.parse(text) : null
    return json?.data ?? json
  }
  get = (p) => this.req('GET', p)
  post = (p, b) => this.req('POST', p, b ?? {})
}

const day = (n) => new Date(Date.now() + n * 864e5).toISOString().slice(0, 10)
const mention = (u) => `@[${u.name}](${u.id})`

// ---------- People ----------
const people = [
  ['ana', 'Ana Souza', 'ana@syncora.dev'],
  ['bruno', 'Bruno Lima', 'bruno@syncora.dev'],
  ['carla', 'Carla Mendes', 'carla@syncora.dev'],
  ['diego', 'Diego Rocha', 'diego@syncora.dev'],
  ['elisa', 'Elisa Martins', 'elisa@syncora.dev'],
]
const U = {}
for (const [key, name, email] of people) {
  const s = new Session(name)
  const me = await s.post('/api/auth/signup', { displayName: name, email, password: PASSWORD })
  U[key] = { s, id: me.id, name, email }
  console.log(`conta: ${email}`)
}
const ana = U.ana

const org = await ana.s.post('/api/orgs', { name: 'Nebula Tech' })
for (const k of ['bruno', 'carla', 'diego', 'elisa']) {
  const inv = await ana.s.post(`/api/orgs/${org.id}/invitations`, { email: U[k].email, orgRole: k === 'bruno' ? 'Admin' : 'Member' })
  await U[k].s.post(`/api/invitations/${(inv.link ?? inv.url).split('/').pop()}/accept`)
}
console.log(`org: ${org.name}`)

// ---------- Projects ----------
// [column index, title, priority, labels, assignees, due (days from today | null), description?]
const projects = [
  {
    name: 'Lançamento App Mobile', key: 'MOB', description: 'Roadmap da versão 1.0 do app para iOS e Android.',
    members: { bruno: 'Editor', carla: 'Editor', diego: 'Editor', elisa: 'Editor' },
    review: true,
    labels: [['Frontend', '#3b82f6'], ['Backend', '#22c55e'], ['Bug', '#ef4444'], ['Design', '#a855f7'], ['Infra', '#f97316']],
    tasks: [
      [0, 'Modo offline para listas de tarefas', 'medium', ['Frontend'], ['carla'], 18],
      [0, 'Push notifications (iOS e Android)', 'low', ['Backend'], ['diego'], 25],
      [0, 'Tela de configurações de privacidade', 'medium', ['Frontend', 'Design'], [], null],
      [0, 'Suporte a tema escuro', 'low', ['Design'], ['elisa'], null],
      [0, 'Analytics de eventos do onboarding', 'medium', ['Backend'], [], 30],
      [1, 'Onboarding em 3 telas', 'high', ['Frontend', 'Design'], ['ana', 'carla'], 3],
      [1, 'Endpoint de upload de avatar', 'medium', ['Backend'], ['bruno'], 6],
      [1, 'Crash ao girar a tela no Android 14', 'urgent', ['Bug', 'Frontend'], ['bruno'], -1],
      [2, 'Login com biometria', 'high', ['Frontend'], ['carla'], 2],
      [2, 'Paginação infinita no feed', 'medium', ['Frontend', 'Backend'], ['diego'], 4],
      [3, 'Login com e-mail e senha', 'high', ['Backend', 'Frontend'], ['bruno', 'ana'], -6],
      [3, 'Pipeline de build no CI', 'medium', ['Infra'], ['diego'], -3],
      [3, 'Estrutura inicial do projeto', 'medium', ['Infra'], ['ana'], null],
      [3, 'Wireframes das telas principais', 'low', ['Design'], ['elisa'], null],
    ],
  },
  {
    name: 'Plataforma de Pagamentos', key: 'PAY', description: 'Checkout, Pix e conciliação financeira.',
    members: { bruno: 'ProjectAdmin', diego: 'Editor', carla: 'Editor' },
    review: true,
    labels: [['API', '#6366f1'], ['Segurança', '#ef4444'], ['Pix', '#14b8a6'], ['Financeiro', '#eab308']],
    tasks: [
      [0, 'Estorno parcial de pagamentos', 'medium', ['API', 'Financeiro'], [], 21],
      [0, 'Relatório de conciliação diária', 'medium', ['Financeiro'], ['carla'], 14],
      [0, 'Webhooks com assinatura HMAC', 'high', ['API', 'Segurança'], ['diego'], 10],
      [1, 'Integração com Pix (QR dinâmico)', 'urgent', ['Pix', 'API'], ['bruno', 'diego'], 1],
      [1, 'Tokenização de cartões', 'high', ['Segurança'], ['diego'], 5],
      [2, 'Idempotência nas cobranças', 'high', ['API'], ['bruno'], 2],
      [3, 'Modelo de dados de transações', 'medium', ['API'], ['bruno'], -8],
      [3, 'Ambiente sandbox do gateway', 'low', ['API'], ['diego'], -10],
      [3, 'Revisão de PCI-DSS', 'high', ['Segurança'], ['ana'], -4],
    ],
  },
  {
    name: 'Site Institucional', key: 'WEB', description: 'Novo site com blog, cases e área de clientes.',
    members: { carla: 'ProjectAdmin', elisa: 'Editor' },
    labels: [['Conteúdo', '#ec4899'], ['SEO', '#06b6d4'], ['Design', '#a855f7'], ['Dev', '#3b82f6']],
    tasks: [
      [0, 'Escrever textos da home', 'medium', ['Conteúdo'], ['elisa'], 7],
      [0, 'Página de cases de clientes', 'medium', ['Conteúdo', 'Design'], [], 15],
      [0, 'Integrar formulário de contato', 'low', ['Dev'], ['carla'], 12],
      [1, 'Layout responsivo da página de preços', 'high', ['Design', 'Dev'], ['carla'], 3],
      [1, 'Otimizar imagens (WebP/AVIF)', 'medium', ['SEO', 'Dev'], ['elisa'], 5],
      [2, 'Sitemap e meta tags', 'medium', ['SEO'], ['elisa'], -2],
      [2, 'Configurar domínio e HTTPS', 'medium', ['Dev'], ['carla'], -5],
      [2, 'Identidade visual aprovada', 'high', ['Design'], ['ana'], -12],
    ],
  },
  {
    name: 'Campanha de Marketing Q1', key: 'MKT', description: 'Lançamento da campanha de verão nas redes.',
    members: { elisa: 'ProjectAdmin', carla: 'Editor', bruno: 'Viewer' },
    labels: [['Social', '#ec4899'], ['Vídeo', '#f97316'], ['Pesquisa', '#22c55e'], ['Orçamento', '#eab308']],
    tasks: [
      [0, 'Briefing com a agência', 'high', ['Pesquisa'], ['elisa'], 2],
      [0, 'Parcerias com influenciadores', 'medium', ['Social'], [], 20],
      [0, 'Landing page da campanha', 'medium', [], ['carla'], 16],
      [1, 'Roteiro do vídeo de 30s', 'medium', ['Vídeo'], ['elisa'], 6],
      [1, 'Calendário de posts', 'low', ['Social'], ['carla'], 9],
      [2, 'Pesquisa de público-alvo', 'medium', ['Pesquisa'], ['elisa'], -9],
      [2, 'Definir orçamento', 'urgent', ['Orçamento'], ['ana'], -7],
    ],
  },
  {
    name: 'Infraestrutura Cloud', key: 'OPS', description: 'Observabilidade, custos e confiabilidade.',
    members: { diego: 'ProjectAdmin', bruno: 'Editor' },
    labels: [['Kubernetes', '#3b82f6'], ['Custos', '#eab308'], ['Monitoramento', '#22c55e'], ['Incidente', '#ef4444']],
    tasks: [
      [0, 'Migrar jobs para filas', 'medium', ['Kubernetes'], ['diego'], 20],
      [0, 'Rotação automática de segredos', 'high', [], ['bruno'], 11],
      [1, 'Dashboards de SLO', 'high', ['Monitoramento'], ['diego'], 4],
      [1, 'Reduzir custo de storage em 30%', 'medium', ['Custos'], ['bruno'], 13],
      [1, 'Latência alta no endpoint de busca', 'urgent', ['Incidente'], ['diego', 'bruno'], 0],
      [2, 'Backups com teste de restauração', 'high', [], ['diego'], -3],
      [2, 'Alertas no canal de plantão', 'medium', ['Monitoramento'], ['bruno'], -6],
    ],
  },
]

const created = {}
for (const p of projects) {
  const project = await ana.s.post(`/api/orgs/${org.id}/projects`, { name: p.name, key: p.key, description: p.description })
  for (const [k, role] of Object.entries(p.members)) await ana.s.post(`/api/projects/${project.id}/members`, { userId: U[k].id, role })
  const boards = await ana.s.get(`/api/projects/${project.id}/boards`)
  const boardId = (Array.isArray(boards) ? boards : boards.items)[0].id
  let { columns } = await ana.s.get(`/api/boards/${boardId}`)
  if (p.review) {
    // "Em revisão" between "Em andamento" and "Concluído".
    const col = await ana.s.post(`/api/boards/${boardId}/columns`, { name: 'Em revisão', category: 'in_progress', wipLimit: 4 })
    await ana.s.post(`/api/columns/${col.id}/move`, { expectedVersion: col.version, afterColumnId: columns[1].id, beforeColumnId: columns[2].id })
    ;({ columns } = await ana.s.get(`/api/boards/${boardId}`))
  }
  const labels = {}
  for (const [n, c] of p.labels) labels[n] = (await ana.s.post(`/api/projects/${project.id}/labels`, { name: n, color: c })).id
  const tasks = []
  for (const [ci, title, priority, ls, who, due] of p.tasks) {
    const col = columns[Math.min(ci, columns.length - 1)]
    tasks.push(
      await ana.s.post(`/api/columns/${col.id}/tasks`, {
        title, priority,
        labelIds: ls.map((l) => labels[l]),
        assigneeIds: who.map((k) => U[k].id),
        dueDate: due == null ? null : day(due),
        description: `## Contexto\n${title} faz parte de "${p.name}".\n\n## Critérios de aceite\n- Funciona nos navegadores suportados\n- Coberto por testes automatizados\n- Revisado por outra pessoa do time`,
      }),
    )
  }
  created[p.key] = { project, boardId, columns, tasks }
  console.log(`projeto: ${p.key} (${tasks.length} tarefas)`)
}

// ---------- Collaboration: comments with mentions (→ notifications) ----------
const find = (key, title) => created[key].tasks.find((t) => t.title.startsWith(title))
const comments = [
  ['MOB', 'Crash ao girar', 'bruno', () => `Reproduzi no Pixel 8: o estado do formulário é recriado na rotação. ${mention(ana)} consegue revisar o fix hoje?`],
  ['MOB', 'Crash ao girar', 'ana', () => `Vou olhar à tarde. ${mention(U.carla)}, isso afeta o onboarding também?`],
  ['MOB', 'Crash ao girar', 'carla', () => 'Afeta sim, mas só no passo 2. Já deixei um teste cobrindo o caso. 👍'],
  ['MOB', 'Onboarding em 3', 'carla', () => `Protótipo atualizado no Figma. ${mention(U.elisa)} pode validar os textos?`],
  ['MOB', 'Onboarding em 3', 'elisa', () => 'Textos revisados! Ficou bem mais claro o passo de permissões.'],
  ['MOB', 'Login com biometria', 'diego', () => 'Testei em iPhone 13 e Galaxy S22, tudo certo. Falta só o fallback para PIN.'],
  ['PAY', 'Integração com Pix', 'diego', () => `O QR dinâmico já funciona no sandbox. ${mention(U.bruno)}, falta o webhook de confirmação.`],
  ['PAY', 'Integração com Pix', 'bruno', () => 'Subo o webhook amanhã cedo, com idempotência pela txid.'],
  ['PAY', 'Idempotência nas cobranças', 'ana', () => `Ótimo trabalho, ${mention(U.bruno)}! Isso resolve as cobranças duplicadas do mês passado.`],
  ['PAY', 'Revisão de PCI', 'diego', () => 'Relatório anexado na pasta do time. Nenhum ponto crítico.'],
  ['WEB', 'Layout responsivo', 'elisa', () => `No iPad em modo retrato a tabela quebra. ${mention(U.carla)} consegue ajustar?`],
  ['WEB', 'Layout responsivo', 'carla', () => 'Ajustado, agora vira cards abaixo de 900px.'],
  ['MKT', 'Briefing com a agência', 'elisa', () => `Reunião marcada para quinta 10h. ${mention(ana)} você participa?`],
  ['MKT', 'Definir orçamento', 'ana', () => 'Orçamento aprovado pela diretoria. 🎉'],
  ['OPS', 'Latência alta', 'diego', () => `p95 subiu para 1,8 s depois do deploy de ontem. ${mention(U.bruno)} pode olhar os índices?`],
  ['OPS', 'Latência alta', 'bruno', () => 'Achei: faltava o índice GIN na busca. Corrigindo agora.'],
  ['OPS', 'Dashboards de SLO', 'bruno', () => 'Painel de disponibilidade pronto, falta o de latência.'],
]
for (const [key, title, who, body] of comments) await U[who].s.post(`/api/tasks/${find(key, title).id}/comments`, { body: body() })
console.log(`comentários: ${comments.length}`)

// ---------- Activity by other people: moves and edits ----------
async function move(key, title, who, toIndex) {
  const t = await U[who].s.get(`/api/tasks/${find(key, title).id}`)
  const task = t.task ?? t
  const col = created[key].columns[toIndex]
  await U[who].s.post(`/api/tasks/${task.id}/move`, { baseVersion: task.version, toColumnId: col.id, beforeTaskId: null, afterTaskId: null })
}
await move('MOB', 'Paginação infinita', 'diego', 3)
await move('PAY', 'Tokenização de cartões', 'diego', 2)
await move('WEB', 'Otimizar imagens', 'elisa', 2)
await move('OPS', 'Reduzir custo', 'bruno', 0)
console.log('movimentações registradas')

console.log(`\nPronto! Entre com ana@syncora.dev (ou bruno/carla/diego/elisa) e a senha ${process.env.DEMO_PASSWORD ? '(DEMO_PASSWORD)' : PASSWORD}`)
