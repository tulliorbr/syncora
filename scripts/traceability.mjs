#!/usr/bin/env node
// Generates the FR catalog (in specs/02-functional-requirements/spec.md) and specs/traceability.md:
// FR → spec → ACs → plan tasks (specs/plan.md) → tests that reference the FR/AC/spec IDs.
// Usage: node scripts/traceability.mjs   (from the repository root; also run in CI to detect drift with `git diff --exit-code`)
import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
const specs = path.join(root, 'specs')
const rel = (p) => path.relative(root, p).replace(/\\/g, '/')

function walk(dir, filter, out = []) {
  if (!fs.existsSync(dir)) return out
  for (const e of fs.readdirSync(dir, { withFileTypes: true })) {
    const p = path.join(dir, e.name)
    if (e.isDirectory()) {
      if (!['node_modules', 'bin', 'obj', '_templates', 'test-results', 'playwright-report'].includes(e.name)) walk(p, filter, out)
    } else if (filter(e.name)) out.push(p)
  }
  return out
}

// ---- Requirements and acceptance criteria ----
const frs = new Map()
const acs = new Map()
for (const f of walk(specs, (n) => n.endsWith('.md'))) {
  // The generated catalog (inside SPEC-FR) lists every FR: skip it, or all FRs would be attributed to SPEC-FR.
  const txt = fs.readFileSync(f, 'utf8').replace(/<!-- CATALOG:START -->[\s\S]*<!-- CATALOG:END -->/, '')
  const sid = (txt.match(/^\| ID \| (SPEC-[A-Z]+) \|/m) || [])[1]
  if (!sid) continue
  for (const line of txt.split('\n')) {
    const m = line.match(/^\| (FR-[A-Z]+-\d{3}) \| (.+?) \|(?: (MVP|Pós) \|)?\s*$/)
    if (m && !frs.has(m[1])) frs.set(m[1], { id: m[1], text: m[2].trim(), prio: m[3] || 'MVP', spec: sid, file: path.relative(specs, f).replace(/\\/g, '/') })
  }
  for (const m of txt.matchAll(/\*\*(AC-([A-Z]+)-(\d{3})\.\d+):?\*\*/g)) {
    const key = `FR-${m[2]}-${m[3]}`
    if (!acs.has(key)) acs.set(key, new Set())
    acs.get(key).add(m[1])
  }
}
const order = ['X', 'AUTH', 'ORG', 'PROJ', 'BOARD', 'COL', 'TASK', 'CMT', 'ACT', 'SRCH', 'RT', 'PRES', 'NOTIF']
const sorted = [...frs.values()].sort((a, b) => order.indexOf(a.id.split('-')[1]) - order.indexOf(b.id.split('-')[1]) || a.id.localeCompare(b.id))

// ---- Plan tasks (T-NNN with spec tags and status) ----
const plan = fs.readFileSync(path.join(specs, 'plan.md'), 'utf8')
const tasks = []
for (const m of plan.matchAll(/^\| (T-\d{3}) \| (.+?) \| (.+?) \| .+? \| (✅|🟡|⏳)[^|]*\|/gm))
  tasks.push({ id: m[1], specs: m[3].split(/[,\s]+/).filter(Boolean), status: m[4] })

// ---- Tests referencing IDs (FR-*, AC-*, SPEC-*), including ranges like FR-SRCH-004..006 ----
const testFiles = [
  ...walk(path.join(root, 'backend', 'tests'), (n) => n.endsWith('.cs')),
  ...walk(path.join(root, 'frontend', 'src'), (n) => /\.test\.tsx?$/.test(n)),
  ...walk(path.join(root, 'frontend', 'e2e'), (n) => n.endsWith('.ts')),
]
const testsByFr = new Map()
const testsBySpec = new Map()
const add = (map, key, file) => (map.get(key) ?? map.set(key, new Set()).get(key)).add(file)
for (const f of testFiles) {
  const txt = fs.readFileSync(f, 'utf8')
  const file = rel(f)
  for (const m of txt.matchAll(/\b(FR|AC)-([A-Z]+)-(\d{3})(?:\.\d+)?(?:\.\.(\d{3}))?/g)) {
    const from = Number(m[3])
    const to = m[4] ? Number(m[4]) : from
    for (let n = from; n <= to; n++) add(testsByFr, `FR-${m[2]}-${String(n).padStart(3, '0')}`, file)
  }
  for (const m of txt.matchAll(/\bSPEC-([A-Z]+)\b/g)) add(testsBySpec, `SPEC-${m[1]}`, file)
}

// ---- Catalog in SPEC-FR ----
const short = (s) => (s.length > 110 ? s.slice(0, 107) + '…' : s)
const cat =
  '| ID | Requisito | Prior. | Spec |\n|---|---|---|---|\n' +
  sorted.map((r) => `| ${r.id} | ${short(r.text).replace(/\|/g, '\\|')} | ${r.prio} | [${r.spec}](../${r.file}) |`).join('\n')
const fp = path.join(specs, '02-functional-requirements', 'spec.md')
fs.writeFileSync(
  fp,
  fs.readFileSync(fp, 'utf8').replace(/<!-- CATALOG:START -->[\s\S]*<!-- CATALOG:END -->/, `<!-- CATALOG:START -->\n${cat}\n\n**Total:** ${sorted.length} FRs.\n<!-- CATALOG:END -->`),
)

// ---- Matrix ----
const statusOf = (r, ts, tested) => {
  if (r.prio === 'Pós') return 'Pós-MVP'
  const st = ts.map((t) => t.status)
  if (tested && st.length && st.every((s) => s === '✅')) return 'Implementado e testado'
  if (tested) return 'Testado (tarefa parcial)'
  if (st.length && st.every((s) => s === '✅')) return 'Implementado'
  if (st.some((s) => s !== '⏳')) return 'Parcial'
  return 'Especificado'
}
const counts = {}
let tr = `# Matriz de Rastreabilidade

> **Gerada** por \`node scripts/traceability.mjs\` — não editar à mão. FR → spec → AC → tarefas do plano (pela tag de spec) → testes que citam o FR/AC (inclusive intervalos como \`FR-SRCH-004..006\`).
> "Implementado" sem teste direto significa que a cobertura vem de testes por spec (seção abaixo) ou por fluxo E2E, sem citação explícita do ID.

| FR | Spec | Critérios de aceite | Tarefas | Testes que citam | Status |
|---|---|---|---|---|---|
`
for (const r of sorted) {
  const tag = r.spec.replace('SPEC-', '')
  const ts = tasks.filter((t) => t.specs.includes(tag))
  const tests = [...(testsByFr.get(r.id) ?? [])]
  const status = statusOf(r, ts, tests.length > 0)
  counts[status] = (counts[status] ?? 0) + 1
  tr += `| ${r.id} | ${r.spec} | ${acs.get(r.id) ? [...acs.get(r.id)].join(', ') : '—'} | ${ts.map((t) => `${t.id}${t.status}`).join(' ') || '—'} | ${tests.map((t) => `\`${path.basename(t)}\``).join(', ') || '—'} | ${status} |\n`
}
tr += `\n## Resumo\n\n${Object.entries(counts).map(([k, v]) => `- ${k}: ${v}`).join('\n')}\n`
tr += `\n## Cobertura por spec (arquivos de teste que citam a spec)\n\n| Spec | Testes |\n|---|---|\n`
for (const [spec, files] of [...testsBySpec].sort()) tr += `| ${spec} | ${[...files].map((f) => `\`${f}\``).join('<br>')} |\n`
fs.writeFileSync(path.join(specs, 'traceability.md'), tr)
console.log(`FRs: ${sorted.length}; tasks: ${tasks.length}; test files: ${testFiles.length}`)
console.log(counts)
