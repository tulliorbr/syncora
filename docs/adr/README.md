# Architecture Decision Records

Formato: contexto → decisão → consequências → alternativas. Status: `Proposto` · `Aceito` · `Substituído por ADR-NNN`.

| ADR | Título | Status |
|---|---|---|
| [001](ADR-001-modular-monolith.md) | Monólito modular em ASP.NET Core .NET 10 | Aceito |
| [002](ADR-002-http-commands-signalr-events.md) | Comandos via HTTP, eventos via SignalR | Aceito |
| [003](ADR-003-cookie-auth-identity.md) | ASP.NET Core Identity + cookie same-origin | Aceito |
| [004](ADR-004-postgres-efcore-versioning.md) | PostgreSQL + EF Core + versão explícita | Aceito |
| [005](ADR-005-optimistic-concurrency.md) | Concorrência otimista por grupo de campos | Aceito |
| [006](ADR-006-fractional-ranking.md) | Ordenação por rank fracionário | Aceito |
| [007](ADR-007-no-redis-mvp.md) | Sem Redis no MVP | Aceito |
| [008](ADR-008-transactional-outbox.md) | Transactional outbox + seq por projeto | Aceito |
| [009](ADR-009-idempotency-keys.md) | Idempotency-Key por comando | Aceito |
| [010](ADR-010-frontend-state.md) | TanStack Query como cache e eventos como patches | Aceito |
| [011](ADR-011-observability.md) | OpenTelemetry + Aspire Dashboard | Aceito |
| [012](ADR-012-testing.md) | Estratégia de testes | Aceito |
| [013](ADR-013-deployment.md) | Deploy em host com WebSocket persistente | Proposto |
| [014](ADR-014-spa-served-by-api.md) | SPA servida pela API (mesma origem) | Aceito |
| [015](ADR-015-project-write-serialization.md) | Serialização de escrita por projeto (lock de linha) | Aceito |
