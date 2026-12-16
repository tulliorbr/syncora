// NFR-PERF-008: initial JS+CSS (entry chunk and its static imports) must stay under 300 KB gzip.
import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import { gzipSync } from 'node:zlib'

const dist = process.argv[2] ?? '../backend/src/Syncora.Api/wwwroot'
const html = readFileSync(join(dist, 'index.html'), 'utf8')
const files = [...html.matchAll(/(?:src|href)="\/(assets\/[^"]+\.(?:js|css))"/g)].map((m) => m[1])
let total = 0
for (const f of files) {
  const size = gzipSync(readFileSync(join(dist, f))).length
  total += size
  console.log(`${(size / 1024).toFixed(1).padStart(7)} KB  ${f}`)
}
const budget = 300 * 1024
console.log(`${(total / 1024).toFixed(1).padStart(7)} KB  initial total (gzip), budget 300 KB`)
if (total > budget) {
  console.error('Initial bundle exceeds the NFR-PERF-008 budget.')
  process.exit(1)
}
