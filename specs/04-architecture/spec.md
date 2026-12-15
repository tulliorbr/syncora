# SPEC-ARCH: Arquitetura

| Campo | Valor |
|---|---|
| ID | SPEC-ARCH |
| Status | Aprovada (Fase C) |
| Depende de | ADR-001..015 |
| Última atualização | 2026-12-15 |

## 1. Visão geral
Monólito modular em ASP.NET Core (.NET 10) que serve API REST, hub SignalR e a SPA React (mesma origem), sobre PostgreSQL. Um dispatcher de outbox no mesmo processo publica os eventos persistidos.

## 2. C4: Contexto
```mermaid
C4Context
  Person(user, "Membro da equipe")
  System(syncora, "Syncora", "Projetos, quadros e tarefas em tempo real")
  System_Ext(mail, "Mailpit (dev)", "Captura e-mails de convite")
  System_Ext(otel, "Aspire Dashboard", "Traces, métricas e logs (OTLP)")
  Rel(user, syncora, "HTTPS + WebSocket")
  Rel(syncora, otel, "OTLP/gRPC")
```

## 3. C4: Containers
```mermaid
C4Container
  Person(user, "Usuário")
  System_Boundary(s, "Syncora") {
    Container(spa, "SPA", "React 19, TS, Vite", "Servida pela API (wwwroot)")
    Container(api, "Syncora.Api", ".NET 10", "Minimal APIs, SignalR Hub, Identity, Outbox Dispatcher")
    ContainerDb(pg, "PostgreSQL 17", "Domínio, project_events (outbox + log), idempotência, notificações")
  }
  Rel(user, spa, "usa")
  Rel(spa, api, "JSON/HTTP + SignalR/WS (cookie)")
  Rel(api, pg, "EF Core / Npgsql")
```

## 4. C4: Componentes (Syncora.Api)
```mermaid
flowchart LR
  subgraph HTTP
    EP[Endpoints por módulo] --> F[Filtros: Auth, Antiforgery, Idempotency, Validation]
  end
  F --> CMD[CommandRunner<br/>tx + lock do projeto + seq + outbox]
  CMD --> DOM[Syncora.Domain<br/>Rank, FieldVersions, Roles, Mentions]
  CMD --> DB[(AppDbContext)]
  CMD -- sinal --> DISP[OutboxDispatcher]
  DISP --> PUB[IEventPublisher → IHubContext]
  HUB[CollabHub] --> AUTHZ[ProjectAccess]
  HUB --> PRES[IPresenceStore]
  HUB --> REG[ConnectionRegistry]
  AUTHZ --> DB
  PUB --> HUB
```

| Componente | Responsabilidade |
|---|---|
| `Syncora.Domain` | Regras puras: `Rank`, `TaskFieldVersions`/`ConflictDetector`, `EffectiveRole`, `MentionParser`, validações de limites. |
| Módulos (`Modules/*`) | Endpoints, DTOs, handlers de comando e consulta por contexto. |
| `ProjectAccess` | Resolve o papel efetivo do usuário num projeto **a partir do recurso** (tarefa, coluna, quadro, comentário → projeto). |
| `CommandRunner` | Executa um comando de projeto: transação, `SELECT … FOR UPDATE` do projeto, handler, atribuição de seq, gravação de eventos, atividade, notificações e chave de idempotência, commit e sinal ao dispatcher. |
| `IdempotencyFilter` | Valida o header, faz o replay de respostas gravadas e rejeita reuso com payload diferente. |
| `OutboxDispatcher` | `BackgroundService` que publica eventos pendentes em ordem por projeto, com retry, backoff e dead-letter. |
| `CollabHub` | Join, leave, view e heartbeat, com autorização e presença. |
| `ConnectionRegistry` | Mapa usuário → conexões → projetos. Usado na revogação e no limite de conexões. |
| `PresenceTracker` (`IPresenceStore`) | Presença e viewers em memória com carência e TTL (`TimeProvider`). |

## 5. Fluxos
### 5.1 Comando HTTP (ex.: mover tarefa)
Ver o diagrama de sequência em SPEC-DISC §8.3. A ordem dentro da transação é: `lock projeto` → carrega a tarefa → `ConflictDetector` → aplica → `event_seq += 1` → `INSERT project_events` → `INSERT activity_entries` → `INSERT notifications` → `INSERT idempotency_keys` → `COMMIT` → `signal`.

### 5.2 Leitura do quadro
`GET /api/boards/{id}` em transação `REPEATABLE READ`: lê `projects.event_seq`, as colunas e as tarefas ativas. Responde `{ board, columns, tasks, labels, members, seq }`.

### 5.3 Conexão
Ver SPEC-RT §8.

## 6. Estrutura do repositório
```
backend/
  Syncora.sln
  src/Syncora.Domain/            regras puras
  src/Syncora.Api/               host, Modules/*, Infrastructure/*, Realtime/*, Migrations/
  tests/Syncora.Domain.Tests/
  tests/Syncora.Api.Tests/       integração (Testcontainers), hub, arquitetura
frontend/                        Vite + React + TS (src/api, src/realtime, src/features/*, src/components/ui)
e2e/                             Playwright (multiusuário)
deploy/                          docker-compose.yml, Dockerfile
specs/ · docs/adr/
.github/workflows/ci.yml
```

## 7. Segurança transversal
- Fallback policy: autenticado. Endpoints públicos marcados explicitamente (`AllowAnonymous`): signup, login, antiforgery, convite (GET) e health.
- Rate limiter nativo (`AddRateLimiter`), com políticas `auth`, `signup`, `mutations` e `search` (NFR-SEC-006).
- Cabeçalhos de segurança por middleware (CSP, nosniff, Referrer-Policy, frame-ancestors).
- `RequestSizeLimit` de 256 KB.

## 8. Escalabilidade
Instância única no MVP. O caminho para N instâncias está em ADR-007.

## 9. Histórico
| Data | Mudança |
|---|---|
| 2026-12-15 | Criação (Fase C) |
