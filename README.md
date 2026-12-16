# Syncora

Plataforma colaborativa em tempo real (organizações, projetos, quadros Kanban, tarefas, comentários, presença e notificações), construída com **Spec-Driven Development**: requisito → spec → tarefa → código → teste.

**Stack:** React 19 + TypeScript + Vite · TanStack Query · Zustand (só para conexão, presença e operações pendentes) · React Hook Form + Zod · Radix UI · dnd-kit · ASP.NET Core (.NET 10 LTS) + SignalR · EF Core 10 + PostgreSQL 17 · OpenTelemetry · Docker · GitHub Actions.

## Rodando

**Tudo em containers** (API servindo a SPA + Postgres + Aspire Dashboard):

```bash
docker compose up --build
# app: http://localhost:8080 · traces/métricas/logs: http://localhost:18888
```

Portas configuráveis: `API_PORT`, `POSTGRES_PORT` (5544), `DASHBOARD_PORT`.

**Desenvolvimento** (hot reload):

```bash
docker compose up -d postgres                       # ou qualquer Postgres 17 em localhost:5544
cd backend && dotnet run --project src/Syncora.Api  # API em http://localhost:5080 (migrations no startup)
cd frontend && npm ci && npm run dev                # SPA em http://localhost:5173 (proxy de /api e /hubs)
```

Convites: sem servidor de e-mail no MVP. Quem convida recebe o link para copiar. Em Development o link também aparece no log.

## Testes

| Camada | Comando | O que cobre |
|---|---|---|
| Domínio | `cd backend && dotnet test tests/Syncora.Domain.Tests` | Rank fracionário (com golden compartilhado com o frontend), papéis, detecção de conflito por campo, menções, regras de notificação |
| API + hub | `cd backend && dotnet test tests/Syncora.Api.Tests` | Postgres real via Testcontainers (requer Docker): matriz de permissões, isolamento, conflitos, corridas de idempotência, seq sem lacunas, outbox (retry/ordem/dead-letter/replay), catch-up e 410, presença, revogação, busca FTS, contrato JSON dos eventos, segurança de borda, regras de arquitetura |
| Frontend | `cd frontend && npm test` | Sequenciador de eventos, reducer do quadro, camada otimista, cliente HTTP (retry com a mesma Idempotency-Key), componentes |
| E2E multiusuário | `cd frontend && npm run build && npx playwright test` | Dois contextos de navegador independentes contra API + Postgres reais: propagação ao vivo, presença, conflito de edição, merge de campos, offline e catch-up, menções, revogação de acesso |

Contra a imagem de produção: `RATE_LIMITING=false docker compose up -d --build` e `E2E_BASE_URL=http://localhost:8080 npx playwright test`.

## Documentação

- [`specs/README.md`](specs/README.md): método, convenções e mapa das specs.
- [`specs/plan.md`](specs/plan.md): tarefas e status (✅ / 🟡 com o que falta).
- [`specs/traceability.md`](specs/traceability.md): matriz gerada por `node scripts/traceability.mjs`.
- [`docs/adr/`](docs/adr/): decisões de arquitetura.
- [`specs/17-deployment/spec.md`](specs/17-deployment/spec.md): como implantar, opções de custo zero e o efeito da suspensão. Nenhum deploy real foi feito.

## Estado

| Fase | Descrição | Status |
|---|---|---|
| A–E | Discovery, specs, arquitetura, concorrência, plano | ✅ |
| F–G | Fundação e implementação | ✅ backend completo · 🟡 algumas telas de gestão (ver `plan.md`) |
| H | Testes multiusuário e E2E | ✅ |
| I | Observabilidade, CI, containers, spec de deploy | ✅ (sem deploy real) |
