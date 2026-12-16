# SYNCORA — Fase A: Discovery, Arquitetura Inicial e Índice de Specs

| Campo | Valor |
|---|---|
| ID | SPEC-00-DISCOVERY |
| Status | **Aprovado** em 2026-12-15 (padrões de Q1–Q4 adotados, ver §11) |
| Data | 2026-12-15 |
| Fase | A (Discovery) |
| Próxima fase | B (Specs funcionais e não funcionais), após aprovação |

---

## 1. Estado do repositório (inspeção)

| Item | Resultado |
|---|---|
| Conteúdo do diretório | Vazio, sem nenhum arquivo preexistente |
| Git | **Não inicializado** (`git init` proposto para a Fase F, ou antes se você preferir versionar as specs) |
| .NET SDKs instalados | 8.0.421, 9.0.314, **10.0.401** |
| Node.js | v24.16.0 (LTS) |
| Docker | 29.6.2 |

Conclusão: projeto greenfield. Nenhuma decisão foi herdada. O toolchain local já suporta a stack proposta (.NET 10 LTS + Node 24 LTS + Docker).

---

## 2. Entendimento do produto

Plataforma colaborativa para equipes, com **Organização → Projeto → Quadro → Coluna → Tarefa**, comentários, menções, histórico, presença e notificações, todos atualizados em tempo real.

O valor técnico a demonstrar (critério de sucesso do portfólio):

1. Push bidirecional via SignalR com **isolamento de tenant**.
2. **Nenhum evento perdido de forma silenciosa**: reconexão + recuperação por sequência.
3. **Consistência sob concorrência**: versionamento otimista e conflitos explícitos.
4. **UI honesta**: estado otimista com rollback, sem exibir como "salvo" algo que o servidor rejeitou.
5. **Provas automatizadas**: testes de integração reais (Postgres em container), testes de hub com N clientes e E2E com dois browsers independentes.

### 2.1 Atores

| Ator | Descrição |
|---|---|
| Visitante | Não autenticado. Pode se cadastrar, fazer login e aceitar um convite. |
| Membro da organização | Usuário que pertence a uma organização. |
| Owner / Admin da organização | Gerencia membros, papéis e projetos da organização. |
| Membro do projeto (Editor) | Lê e altera quadros, tarefas e comentários. |
| Observador do projeto (Viewer) | Somente leitura, mas aparece na presença. |
| Admin do projeto | Gerencia membros do projeto, colunas e arquivamento. |
| Sistema | Dispatcher do outbox, expiração de presença, notificações. |

### 2.2 Papéis propostos (RBAC simples, em dois níveis)

- **Organização:** `Owner`, `Admin`, `Member`.
- **Projeto:** `ProjectAdmin`, `Editor`, `Viewer`.
- Regra: Owner/Admin da organização têm `ProjectAdmin` implícito em todos os projetos da organização.
- A autorização é sempre resolvida no servidor a partir do `userId` autenticado e do recurso carregado do banco. `projectId`/`orgId` enviados pelo cliente servem apenas para *localizar*, nunca para *autorizar*.

---

## 3. Premissas

| # | Premissa | Impacto se falsa |
|---|---|---|
| P1 | Times pequenos e médios: até cerca de 50 usuários simultâneos por projeto e cerca de 5k tarefas por quadro. | Paginação e virtualização do quadro mais agressivas. |
| P2 | Não há edição colaborativa caractere a caractere. Descrição e título são campos editados "em bloco". | Reavaliar CRDT (ex.: Yjs) apenas para a descrição. |
| P3 | Uma única instância do backend no MVP. A evolução para N instâncias fica documentada. | Redis backplane passa a ser obrigatório (ADR-007). |
| P4 | Autenticação própria (ASP.NET Core Identity), sem IdP externo no MVP. | Trocar por OIDC (Keycloak/Entra), com impacto restrito ao módulo Identity. |
| P5 | Sem envio real de e-mail no MVP. Convites geram um link copiável, devolvido a quem convidou. *(Revisado na Fase G: sem Mailpit; o link só é escrito em log em Development, pois é um segredo bearer.)* | Adicionar um provedor SMTP. |
| P6 | Documentação em pt-BR. Código, identificadores, eventos e commits em inglês. | — |
| P7 | Arquivamento (soft delete) em vez de exclusão física para projetos, colunas e tarefas. | Exclusão física exige tombstone events. |
| P8 | Frontend servido na mesma origem da API (proxy do Vite em dev, reverse proxy/static hosting em prod). | Se for cross-origin, a autenticação por cookie precisa de CORS com credenciais e cuidados de SameSite. |
| P9 | Anexos ficam como **opcionais / fase posterior** (ver Q2). | — |

### 3.1 Fora de escopo no MVP

Edição colaborativa por caractere (CRDT/OT), app mobile nativo, e-mail transacional real, SSO/SAML, billing, automações e workflows, campos customizados, swimlanes, modo offline completo (fila persistente de comandos offline), microserviços.

---

## 4. Decisões arquiteturais propostas (com trade-offs)

> Cada item vira um ADR em `docs/adr/` na Fase C. **Todas estão pendentes da sua aprovação.**

### ADR-001: Monólito modular em ASP.NET Core (.NET 10 LTS)

- **Decisão:** um único deployable (`Syncora.Api`) com módulos por bounded context (`Identity`, `Organizations`, `Projects`, `Boards`, `Tasks`, `Collaboration` (comentários e atividade), `Realtime`, `Notifications`). Cada módulo tem uma fronteira explícita (namespaces e projetos `.csproj` próprios; regras de dependência verificadas por teste de arquitetura, ex.: NetArchTest).
- **Por quê:** a consistência transacional entre domínio e outbox fica trivial (um banco, uma transação). O deploy é simples e não há custo de rede ou de consistência distribuída.
- **Trade-off:** a escala é feita por instância inteira. Aceitável dada a P1.
- **.NET 10** é a LTS vigente (suporte até nov/2028). O SDK já está instalado.

### ADR-002: Comandos via HTTP, eventos via SignalR (CQRS leve)

- **Decisão:** **todas as mutações** passam por endpoints REST (`POST/PATCH`). O hub SignalR é usado **apenas** para (a) entrar e sair de grupos de projeto ou quadro, (b) heartbeat e presença, (c) receber eventos (server → client).
- **Por quê:** HTTP oferece status codes semânticos (`409`, `412`, `422`, `403`), `Idempotency-Key`, rate limiting nativo, OpenAPI, cache e testes simples. Mutações via hub exigiriam reinventar tudo isso.
- **Trade-off:** um round-trip HTTP extra em relação a invocar o hub. É irrelevante para a UX com atualização otimista.

### ADR-003: Autenticação com ASP.NET Core Identity + cookie HttpOnly (same-origin)

- **Decisão:** Identity (hash de senha, lockout, security stamp) com **cookie de autenticação HttpOnly, Secure, SameSite=Lax/Strict** e antiforgery para mutações.
- **Por quê:** o cookie é enviado automaticamente no handshake do WebSocket. Com JWT, o SignalR exige o token em **query string** (`access_token`), o que aumenta o risco de vazamento em logs de proxy. O cookie também evita guardar token em `localStorage` (XSS).
- **Trade-off:** exige same-origin (P8) e proteção CSRF. Não serve diretamente para clientes de terceiros (fora do escopo).
- **Revogação:** o `SecurityStampValidator` invalida sessões. Conexões SignalR ativas de usuários removidos de um projeto são encerradas ou removidas do grupo ativamente (ver §6.4).

### ADR-004: PostgreSQL + EF Core (Npgsql), com versão explícita por entidade

- **Decisão:** uma coluna `version bigint` em cada agregado mutável (`Task`, `Column`, `Board`, `Project`), configurada como concurrency token no EF Core e incrementada a cada escrita.
- **Por quê usar `version` e não `xmin`:** a versão é exposta ao cliente (ETag / `expectedVersion`), é estável, portável e legível nos eventos. `xmin` muda com operações internas e não é semanticamente "versão do recurso".
- **Trade-off:** é preciso incrementar explicitamente, o que fica centralizado num interceptor do EF Core.

### ADR-005: Concorrência otimista com resolução explícita (sem CRDT/OT)

Avaliação: o domínio Kanban **não exige** edição simultânea por caractere. As operações são discretas (mover, renomear, atribuir, comentar). Concorrência otimista resolve o problema com uma fração da complexidade. O CRDT fica registrado como evolução possível *apenas* para a descrição longa.

**Política por tipo de operação (proposta):**

| Operação | Pré-condição | Em conflito | Justificativa |
|---|---|---|---|
| Editar campos da tarefa (título, descrição, prioridade, prazo) | `If-Match: <version>` | `409` com o estado atual. A UI mostra diff "sua versão × atual" e oferece *manter a minha* (reenvia com a nova versão) ou *descartar*. | Evita lost update silencioso em texto. |
| **Mover tarefa** (coluna e/ou posição) | `expectedVersion` | `409`. A UI faz rollback para a posição real (já recebida via evento) e mostra um aviso: "Fulano moveu esta tarefa". | A tarefa existe em **uma única linha** (`tasks.column_id`), então duplicação é *estruturalmente impossível*. A versão impede o "estado impossível" de mover a partir de uma posição obsoleta. |
| Adicionar ou remover responsável / etiqueta | Nenhuma (operação comutativa, de conjunto) | Idempotente: adicionar algo já presente não tem efeito. | Operações de conjunto não conflitam. |
| Comentar | Nenhuma (append-only) | — | Append não conflita. |
| Editar o próprio comentário | `If-Match` | `409` | Raro, mas consistente. |
| Arquivar tarefa | Nenhuma (idempotente) | Editar uma tarefa arquivada retorna `409`/`410` com o motivo `archived`. | Arquivar vence edições concorrentes. |
| Reordenar ou renomear coluna | `expectedVersion` da coluna | `409` | Igual à movimentação de tarefa. |

**Movimentação: garantias de invariantes**

1. Uma tarefa tem exatamente um `column_id` (FK `NOT NULL`). Não existe tabela de junção, então não há como a tarefa "aparecer em duas colunas".
2. `UPDATE tasks SET column_id=@c, rank=@r, version=version+1 WHERE id=@id AND version=@expected AND archived_at IS NULL`. Se 0 linhas forem afetadas, a resposta é 409.
3. A coluna destino precisa pertencer ao **mesmo quadro**, não estar arquivada e o usuário precisa ter permissão. Tudo é validado na mesma transação.
4. Dois usuários movendo a mesma tarefa: o primeiro commit vence. O segundo recebe 409 e, ao receber o `TaskMoved` do primeiro, a UI converge.

### ADR-006: Ordenação com *fractional indexing* (rank lexicográfico)

- **Decisão:** `rank text` com chaves fracionárias (ex.: algoritmo de *fractional indexing* base-62). Mover uma tarefa **altera só a linha dela**: o novo rank fica entre os vizinhos.
- **Por quê:** com posição inteira, um move reescreve N linhas, o que amplia a superfície de conflito e gera eventos grandes.
- **Trade-off:** as chaves crescem com inserções repetidas no mesmo ponto. Um *rebalance* ocasional por coluna resolve, publicado como `ColumnTasksRebalanced`. Colisão de rank concorrente (dois inserts no mesmo gap) é resolvida por desempate determinístico `(rank, id)` e o servidor gera o rank final, nunca confiando cegamente no do cliente.

### ADR-007: Sem Redis no MVP (instância única), com evolução documentada

- **MVP:** grupos SignalR em memória e presença em memória (`ConcurrentDictionary` + TTL por heartbeat). O outbox usa o próprio PostgreSQL.
- **N instâncias:** (1) Redis backplane do SignalR (`AddStackExchangeRedis`) **ou** Azure SignalR Service; (2) presença em Redis (chaves com TTL + sets por projeto); (3) sticky sessions só se houver fallback para long polling (com WebSockets puro e `SkipNegotiation` não é necessário); (4) dispatcher do outbox com *leader election* via `pg_try_advisory_lock` para manter a ordem por projeto.
- **Por quê:** menos uma peça de infraestrutura para rodar localmente e no deploy gratuito. A interface `IPresenceStore` permite trocar a implementação sem tocar o domínio.
- O Docker Compose terá um *profile* opcional `scale` (2 instâncias da API + Redis + nginx) para demonstrar e testar o cenário multi-instância.

### ADR-008: Transactional Outbox + log de eventos por projeto com sequência monotônica

- **Decisão:** a escrita no domínio e o `INSERT` em `project_events` acontecem **na mesma transação**. Cada evento recebe um `seq` **monotônico e sem lacunas por projeto**, via `UPDATE projects SET event_seq = event_seq + 1 WHERE id=@p RETURNING event_seq`.
- **Dispatcher** (`BackgroundService`): é acordado por `LISTEN/NOTIFY` (com polling de fallback a cada 1s), lê eventos pendentes em ordem de `(project_id, seq)` e publica no grupo SignalR. Em caso de falha, aplica retry com backoff exponencial e jitter (`attempts`, `next_attempt_at`). Depois de N tentativas (ex.: 10), o evento fica com `status = dead_letter`, gera métrica e alerta, e há um endpoint admin de *replay*.
- **Por quê usar seq por projeto:** permite ao cliente **detectar lacunas** e recuperar exatamente o que perdeu. Um `bigserial` global tem lacunas por rollback e não serve para isso.
- **Trade-off:** o contador serializa as escritas *dentro do mesmo projeto* (lock de linha curto). É aceitável para a P1 e documentado como limite. Também é isso que garante a ordem total por projeto.
- O mesmo log serve à **recuperação** (`GET /projects/{id}/events?afterSeq=`) e ao **histórico de atividades** (projeção).
- **Retenção do log para catch-up:** 30 dias (configurável). Antes disso, o cliente faz snapshot completo.

**Semântica de entrega fim a fim:** o SignalR é *at-most-once* por conexão. Com seq + catch-up + aplicação idempotente no cliente, o resultado efetivo é **at-least-once com efeito exactly-once** na UI.

### ADR-009: Idempotência de comandos

- O cliente envia `Idempotency-Key: <uuid v7>` em toda mutação. A tabela `idempotency_keys (user_id, key)` é única e guarda o hash da requisição, o status e o corpo da resposta, com TTL de 24h.
- Mesma chave e mesmo payload: a resposta original é reenviada. Mesma chave com payload diferente: `422`.
- Isso cobre o caso "perdi a conexão durante a alteração e não sei se aplicou": o cliente repete com a mesma chave em segurança.

### ADR-010: Frontend: TanStack Query como fonte de estado remoto e eventos como patches do cache

- **Snapshot** do quadro via HTTP, que retorna `{ board, columns, tasks, seq }`. O `seq` é lido **na mesma transação** (REPEATABLE READ), então o snapshot e o ponto de retomada são consistentes.
- Eventos fazem `queryClient.setQueryData` com uma regra de aplicação: **descartar se `event.seq <= lastAppliedSeq`** (duplicata) e **aplicar a entidade só se `event.version > cached.version`**.
- Lacuna detectada (`seq > last + 1`): o cliente bufferiza por até cerca de 2s e, se a lacuna persistir, chama o catch-up. Se receber `410 Gone` (fora da retenção), refaz o snapshot.
- **Mutações otimistas** via `useMutation` (`onMutate` aplica o patch e guarda o rollback; `onError` reverte; `onSettled` reconcilia). Cada item tem um estado visual: `pending`, `synced`, `failed` (retry) ou `conflict` (resolver).
- **Zustand** apenas para: estado da conexão (`connecting/connected/reconnecting/disconnected`), presença do projeto atual e a fila de operações pendentes ou falhas exibida na UI. Isso justifica o uso: é estado compartilhado entre componentes distantes e não é remoto/cacheável.
- **Componentes:** shadcn/ui (Radix primitives, acessível) + Tailwind. **Drag and drop:** dnd-kit (tem sensor de teclado e anúncios ARIA). Formulários com React Hook Form + Zod, e schemas Zod gerados ou alinhados ao OpenAPI.

### ADR-011: Observabilidade

- OpenTelemetry .NET (traces, métricas, logs) exportando via OTLP. Localmente, o **Aspire Dashboard** (um container, UI para traces, métricas e logs) é mais simples que Jaeger + Prometheus + Grafana.
- Logs estruturados JSON (`Microsoft.Extensions.Logging` + OTel), com `correlationId` (W3C `traceparent`), `eventId` e `commandId`, e redaction de cookies e headers de autenticação.
- Métricas customizadas: `syncora.realtime.connections.active`, `...connects`, `...disconnects`, `...group_join.denied`, `syncora.outbox.lag_ms` (commit → publicação), `...publish.failures`, `...dead_letters`, `syncora.commands.conflicts` (por tipo).
- Health checks: `/health/live` (processo) e `/health/ready` (Postgres, dispatcher ativo, lag do outbox abaixo do limite).

### ADR-012: Testes

| Camada | Ferramentas |
|---|---|
| Domínio | xUnit + FluentAssertions (ou Shouldly) |
| Integração | `WebApplicationFactory` + **Testcontainers (PostgreSQL real)** + Respawn para reset |
| Hub SignalR | `Microsoft.AspNetCore.SignalR.Client` com **N HubConnections reais** contra o TestServer. Injeção de falhas no publisher (fake que falha X vezes) |
| Concorrência | Disparo paralelo real (`Task.WhenAll` + `Barrier`) de moves/edits sobre a mesma linha, com asserção de invariantes |
| Frontend | Vitest + React Testing Library + MSW. SignalR mockado por uma interface `RealtimeClient` |
| E2E | Playwright com **dois `browser.newContext()` independentes** (cookies e storage isolados) e usuários distintos. Cenário opcional com dois *browsers* diferentes (Chromium + Firefox) |
| Falhas de rede no E2E | `context.setOffline(true)` para derrubar o WebSocket de um usuário e validar reconexão + catch-up |

### ADR-013: Deploy

- Requisito: o host precisa suportar **WebSocket persistente** e **processo long-running** (dispatcher). Plataformas serverless/FaaS estão descartadas.
- Candidatos a avaliar na Fase I (preços e limites **precisam ser verificados na data do deploy**; não vou afirmar valores de memória):
  - **Azure App Service / Azure Container Apps**: suporte nativo a WebSockets, integração natural com .NET e Azure SignalR. O ACA com scale-to-zero derruba conexões.
  - **Fly.io**: VMs/containers long-running e bom suporte a WebSocket. Não tem free tier amplo para contas novas (custo baixo, pay-as-you-go).
  - **Render / Railway**: planos gratuitos costumam **suspender por inatividade**, o que derruba os WebSockets. Servem para demo, com cold start documentado.
  - **VPS (Hetzner etc.) + Docker Compose**: menor custo previsível e controle total. Exige operar TLS e backups.
- Postgres gerenciado: Neon ou Supabase (free tiers com suspensão de compute) ou o Postgres do próprio provedor. **Atenção:** o `LISTEN/NOTIFY` não funciona através de poolers em modo *transaction* (PgBouncer). Por isso o dispatcher tem fallback para polling e deve usar uma conexão direta.

---

## 5. Persistido × efêmero

| Dado | Natureza | Armazenamento | Expiração |
|---|---|---|---|
| Usuários, organizações, membros, papéis, convites | Persistido | Postgres | Convite expira em 7 dias |
| Projetos, quadros, colunas, tarefas, etiquetas, responsáveis | Persistido | Postgres | Arquivamento lógico |
| Comentários e menções | Persistido | Postgres | — |
| Eventos de domínio (`project_events`) | Persistido | Postgres | Catch-up por 30 dias. Histórico de atividade via projeção permanente (`activity_entries`) |
| Notificações | Persistido | Postgres | Lidas, por 90 dias |
| Chaves de idempotência | Persistido (temporário) | Postgres | 24h (job de limpeza) |
| **Presença** (quem está no projeto) | **Efêmero** | Memória (Redis no multi-instância) | Remove no disconnect **ou** depois de 45s sem heartbeat (heartbeat a cada 15s) |
| **"Visualizando quadro/tarefa"** | **Efêmero** | Memória | Igual à presença |
| Indicador de digitação/edição (opcional) | Efêmero | Não armazenado (só broadcast) | 5s |
| Estado de conexão | Efêmero (cliente) | Zustand | — |
| Mutações otimistas pendentes | Efêmero (cliente) | Cache do TanStack Query + Zustand | Descartadas no reload (sem offline completo) |

Eventos de presença (`PresenceChanged`) **não** entram no outbox nem no log e **não** têm `seq`. São best-effort. Ao reconectar, o cliente recebe um snapshot da presença (`JoinProject` retorna a lista atual).

---

## 6. Protocolo de tempo real (rascunho)

### 6.1 Envelope de evento (v1)

```json
{
  "eventId": "0193b7c2-...-uuidv7",
  "type": "TaskMoved",
  "version": 1,
  "orgId": "…",
  "projectId": "…",
  "seq": 1842,
  "occurredAt": "2026-12-15T18:51:00.123Z",
  "actor": { "userId": "…", "displayName": "…" },
  "resource": { "type": "Task", "id": "…", "version": 17 },
  "correlationId": "00-<traceid>-<spanid>-01",
  "commandId": "<Idempotency-Key de origem>",
  "payload": { "fromColumnId": "…", "toColumnId": "…", "rank": "a0V" }
}
```

- `commandId` permite que o **cliente originador** reconheça o eco da própria mutação e confirme o estado otimista (`pending → synced`) sem aplicá-la duas vezes.
- Os payloads são validados por schema no servidor (FluentValidation ou validação do domínio) e versionados. Mudança incompatível gera `version: 2` e o servidor publica a versão suportada pelo cliente enquanto durar a janela de transição.

### 6.2 Catálogo inicial de eventos

| Evento | Recurso | Grupo destino | Persistido no log |
|---|---|---|---|
| `ProjectCreated` / `ProjectUpdated` / `ProjectArchived` | Project | `org:{orgId}` (lista de projetos) + `project:{id}` | Sim |
| `BoardCreated` / `BoardRenamed` / `BoardArchived` | Board | `project:{id}` | Sim |
| `ColumnCreated` / `ColumnRenamed` / `ColumnReordered` / `ColumnArchived` | Column | `project:{id}` | Sim |
| `TaskCreated` / `TaskUpdated` / `TaskMoved` / `TaskArchived` / `TaskRestored` | Task | `project:{id}` | Sim |
| `TaskAssigneesChanged` / `TaskLabelsChanged` | Task | `project:{id}` | Sim |
| `ColumnTasksRebalanced` | Column | `project:{id}` | Sim |
| `CommentAdded` / `CommentEdited` / `CommentDeleted` | Comment | `project:{id}` | Sim |
| `MemberJoinedProject` / `MemberLeftProject` / `MemberRoleChanged` | ProjectMember | `project:{id}` + `user:{userId}` | Sim |
| `NotificationCreated` | Notification | `user:{userId}` (via `Clients.User`) | Tabela própria (fora do seq do projeto) |
| `PresenceChanged` / `ViewersChanged` | — | `project:{id}` / `board:{id}` | **Não** (efêmero) |
| `AccessRevoked` | — | conexões do usuário afetado | Não (comando de controle) |

A spec 10 detalhará, para cada evento, a autorização, a deduplicação e ordenação, os consumidores e os efeitos.

### 6.3 Hub `/hubs/collab`: métodos client → server

| Método | Autorização | Retorno |
|---|---|---|
| `JoinProject(projectId)` | Membro ativo do projeto (consulta ao banco, **não** a claims) | `{ currentSeq, presence[] }` ou `HubException("forbidden")` |
| `LeaveProject(projectId)` | — | — |
| `ViewBoard(boardId)` / `ViewTask(taskId)` | O recurso pertence a um projeto já "joined" pela conexão | `{ viewers[] }` |
| `Heartbeat()` | Conexão autenticada | — |

Limites: `MaximumReceiveMessageSize` = 32 KB, rate limit por conexão (hub filter) e `[Authorize]` no hub.

### 6.4 Ciclo de vida da conexão

```
connect (cookie) → OnConnectedAsync: registra connection→user, adiciona a user:{id}
  → cliente: JoinProject(p) → servidor valida a membership → Groups.Add(project:p)
  → retorna currentSeq; o cliente compara com lastAppliedSeq
      igual → ok | maior → GET /events?afterSeq=… | 410 → snapshot
  → recebe eventos ao vivo (bufferiza enquanto o catch-up não termina; descarta seq ≤ aplicado)
queda → withAutomaticReconnect (0, 2s, 5s, 10s, 30s… com jitter); UI mostra "Reconectando"
  → (opcional) Stateful Reconnect do .NET 8+ cobre quedas curtas sem perda
  → ao reconectar: novo connectionId → re-JoinProject → catch-up por seq
  → reconexão esgotada → estado "Desconectado" + botão "Tentar novamente"; mutações bloqueadas ou enfileiradas como failed
revogação → MemberLeftProject: o servidor remove todas as connections do usuário do grupo e envia AccessRevoked
  → o cliente limpa o cache do projeto e redireciona
```

### 6.5 Estratégia de grupos

- `project:{projectId}`: eventos de domínio do projeto. É o **único** canal de dados de domínio.
- `board:{boardId}`: apenas presença de "quem está vendo".
- `org:{orgId}`: lista de projetos da organização (só metadados).
- `user:{userId}`: notificações e controle (via `Clients.User`, `IUserIdProvider` = claim `sub`).
- **Isolamento:** o nome do grupo é sempre derivado de IDs **carregados do banco** depois da checagem de autorização. O dispatcher publica no grupo do `project_id` gravado no evento, nunca no que o cliente informou. Há testes explícitos de não-vazamento entre projetos e organizações.

---

## 7. Modelo de dados (esboço)

```
users (Identity) ─┬─ org_members(org_id, user_id, role) ── organizations(id, name, slug)
                  └─ project_members(project_id, user_id, role, joined_at, removed_at)
projects(id, org_id, name, description, event_seq bigint, version, archived_at, created_at)
boards(id, project_id, name, version, archived_at)
columns(id, board_id, project_id*, name, rank, wip_limit?, version, archived_at)
tasks(id, board_id, column_id, project_id*, number, title, description, priority,
      due_date, rank, version, created_by, created_at, updated_at, archived_at,
      search_vector tsvector GENERATED)
task_assignees(task_id, user_id)        labels(id, project_id, name, color)
task_labels(task_id, label_id)          comments(id, task_id, project_id*, author_id, body, version, created_at, edited_at, deleted_at)
comment_mentions(comment_id, user_id)   invitations(id, org_id, project_id?, email, role, token_hash, expires_at, accepted_at)
project_events(project_id, seq, event_id uuid UNIQUE, type, version, actor_id, resource_type,
               resource_id, payload jsonb, occurred_at, status, attempts, next_attempt_at,
               published_at, last_error)  PK(project_id, seq)
activity_entries(id, project_id, task_id?, event_id, summary, occurred_at)
notifications(id, user_id, type, payload jsonb, event_id, read_at, created_at)
idempotency_keys(user_id, key, request_hash, status_code, response jsonb, created_at) PK(user_id,key)
```
`*` `project_id` desnormalizado para filtros de tenant e índices sem join. A consistência é garantida por FK composta ou check.

**Índices principais:** `tasks(column_id, rank) WHERE archived_at IS NULL`, `tasks(board_id) WHERE archived_at IS NULL`, `tasks USING GIN(search_vector)`, `tasks(project_id, due_date)`, `task_assignees(user_id)`, `project_events(status, next_attempt_at) WHERE status='pending'`, `project_members(user_id) WHERE removed_at IS NULL`, `notifications(user_id, created_at DESC) WHERE read_at IS NULL`, `comments(task_id, created_at)`.

**Paginação:** keyset/cursor para comentários, atividades, notificações e busca. O quadro carrega colunas e tarefas não arquivadas de uma vez dentro do limite da P1, com o limite documentado.

---

## 8. Arquitetura inicial (C4)

### 8.1 Contexto (C4 nível 1)

```mermaid
C4Context
  Person(user, "Membro da equipe", "Usa o quadro em um navegador")
  System(syncora, "Syncora", "Projetos, quadros Kanban e tarefas em tempo real")
  System_Ext(mail, "Mailbox (dev)/SMTP", "Convites e notificações (futuro)")
  System_Ext(otel, "Backend de observabilidade", "Aspire Dashboard / OTLP")
  Rel(user, syncora, "HTTPS + WebSocket")
  Rel(syncora, mail, "SMTP")
  Rel(syncora, otel, "OTLP")
```

### 8.2 Containers (C4 nível 2)

```mermaid
C4Container
  Person(user, "Usuário")
  Container(spa, "SPA", "React + TS + Vite", "TanStack Query, Zustand, dnd-kit, SignalR client")
  Container(api, "Syncora.Api", "ASP.NET Core .NET 10", "REST, SignalR Hub, Identity, módulos de domínio")
  Container(disp, "Outbox Dispatcher", "BackgroundService (mesmo processo)", "Publica project_events no hub com retry e DLQ")
  ContainerDb(pg, "PostgreSQL", "Dados, project_events (outbox + log), idempotência")
  ContainerDb(redis, "Redis (opcional)", "Backplane e presença (N instâncias)")
  Rel(user, spa, "Usa")
  Rel(spa, api, "HTTP JSON (comandos/consultas)", "cookie")
  Rel(api, spa, "SignalR/WebSocket (eventos, presença)")
  Rel(api, pg, "EF Core (transação domínio + outbox)")
  Rel(disp, pg, "LISTEN/NOTIFY + SELECT pendentes")
  Rel(disp, api, "IHubContext.Group(project).Send")
  Rel(api, redis, "Backplane (somente scale-out)")
```

### 8.3 Fluxo de um comando (mover tarefa)

```mermaid
sequenceDiagram
  participant A as SPA (Usuário A)
  participant API as Syncora.Api
  participant DB as PostgreSQL
  participant D as Dispatcher
  participant B as SPA (Usuário B)
  A->>A: onMutate: move otimista (pending)
  A->>API: POST /tasks/{id}/move {toColumnId, beforeId, afterId, expectedVersion} + Idempotency-Key
  API->>API: authN (cookie) + authZ (membro Editor do projeto da tarefa, lido do DB)
  API->>DB: BEGIN; UPDATE tasks ... WHERE version=@v; UPDATE projects SET event_seq+1; INSERT project_events; INSERT idempotency_keys; COMMIT; NOTIFY
  API-->>A: 200 {task, version, seq}
  D->>DB: lê pendentes (project_id, seq)
  D->>API: Group(project:p).Send("event", envelope)
  API-->>A: TaskMoved (commandId = seu) → confirma synced, sem reaplicar
  API-->>B: TaskMoved → setQueryData (seq e version checados)
  D->>DB: status=published
  Note over A,API: Se 0 linhas: 409 {current} → rollback + aviso de conflito
```

### 8.4 Estrutura do repositório (proposta para a Fase F)

```
/backend
  /src  Syncora.Api (host) · Syncora.SharedKernel · Syncora.Modules.{Identity,Organizations,Projects,Boards,Tasks,Collaboration,Notifications,Realtime} · Syncora.Infrastructure (EF, outbox)
  /tests Syncora.UnitTests · Syncora.IntegrationTests (Testcontainers) · Syncora.RealtimeTests · Syncora.ArchitectureTests
/frontend  (Vite app; src/features/*, src/realtime/*, src/api/* gerado do OpenAPI)
/e2e       (Playwright, multiusuário)
/specs     (SDD, ver §10)
/docs/adr
/deploy    docker-compose.yml (+ profile scale), Dockerfiles, nginx.conf
/.github/workflows  ci.yml
```

---

## 9. Riscos

| # | Risco | Prob. | Impacto | Mitigação |
|---|---|---|---|---|
| R1 | Snapshot e stream de eventos fora de sincronia (eventos perdidos entre o GET e o Join) | Alta se ignorado | Alto | Snapshot retorna `seq` na mesma transação. Join antes do snapshot, com buffer e descarte por seq (§6.4). |
| R2 | Vazamento de eventos entre projetos ou orgs | Média | Crítico | Grupos derivados do DB, checagem no Join, remoção ativa na revogação, testes de não-vazamento obrigatórios. |
| R3 | Contenção no contador `event_seq` em projetos muito ativos | Baixa (P1) | Médio | Lock curto. Métrica de latência. Plano B: seq por quadro. |
| R4 | `LISTEN/NOTIFY` indisponível atrás de pooler no deploy | Média | Baixo | Fallback para polling e conexão direta para o dispatcher. |
| R5 | Plano gratuito suspende o processo: WebSockets caem e o dispatcher para | Alta | Médio (demo) | Documentar. Health check. O catch-up por seq recupera tudo após o cold start. |
| R6 | Testes de tempo real/E2E instáveis (flaky) | Alta | Médio | Esperas por condição (não por tempo), IDs determinísticos, Testcontainers por suíte, retries só no CI e com relatório. |
| R7 | UX de conflito confusa | Média | Médio | Política por operação (§4 ADR-005), mensagens que citam o ator, testes de componente para cada estado. |
| R8 | Crescimento das chaves de rank | Baixa | Baixo | Rebalance por coluna com evento próprio. |
| R9 | Escopo grande para um projeto solo (identidade, orgs, convites, anexos…) | Alta | Alto | Fatias verticais com "walking skeleton" de tempo real cedo (Fase G1). Anexos opcionais. |
| R10 | CSRF com cookie | Média | Alto | SameSite + antiforgery token em mutações + checagem de origem no handshake do hub. |
| R11 | Payloads grandes (descrição, comentários) | Média | Médio | Limites: título 200, descrição 20k, comentário 5k chars. Limite de request no Kestrel e no hub. |

---

## 10. Estrutura SDD e índice de specs

### 10.1 Método

SDD adaptado (inspirado no GitHub Spec Kit: *spec → plan → tasks → implement*), com rastreabilidade por IDs:

- **Requisito:** `FR-<área>-NNN` / `NFR-<área>-NNN` (ex.: `FR-TASK-012`, `NFR-RT-003`).
- **Critério de aceite:** `AC-<área>-NNN.n` (formato Given/When/Then, testável).
- **Tarefa:** `T-NNN` (em `specs/<nn>/tasks.md`).
- **Teste:** os nomes de teste referenciam o AC (ex.: `[Trait("AC","AC-TASK-012.2")]`, `test('AC-RT-004.1 ...')`).
- **Código:** commits e PRs citam `T-NNN`. A matriz é **gerada** por script (grep de IDs em specs, testes e commits) em `specs/traceability.md`, para não depender de atualização manual.

Cada pasta tem `spec.md` (template padrão com as seções exigidas: objetivo, escopo, atores, FR/NFR, regras, fluxos, ACs, contratos, falhas, autorização, testes, dependências e riscos), `tasks.md` e, quando aplicável, `contracts/` (OpenAPI parcial, JSON Schema de eventos).

### 10.2 Índice

| Pasta | ID | Conteúdo | Fase |
|---|---|---|---|
| `00-discovery/` | SPEC-DISC | Este documento | A |
| `00-product-overview/` | SPEC-PRD | Visão, personas, glossário, fora de escopo | B |
| `01-user-flows/` | SPEC-FLOW | Jornadas: onboarding, convite, quadro, conflito, reconexão | B |
| `02-functional-requirements/` | SPEC-FR | Catálogo consolidado de FR, convenções transversais e FRs de tempo real | B |
| `03-non-functional-requirements/` | SPEC-NFR | Latência (p95 evento < 300ms local), capacidade, disponibilidade, a11y (WCAG 2.2 AA), segurança, limites | B |
| `04-architecture/` | SPEC-ARCH | C4 (1–3), módulos, fluxos HTTP/SignalR, links para ADRs | C |
| `05-data-model/` | SPEC-DATA | ERD, tabelas, índices, migrations, retenção | C |
| `06-authentication-and-authorization/` | SPEC-AUTH | Identity, cookie, CSRF, RBAC, matriz de permissões, autorização de hub | B/C |
| `07-organizations-and-projects/` | SPEC-ORG | Orgs, membros, convites, projetos | B |
| `08-boards-and-columns/` | SPEC-BOARD | Quadros, colunas, rank | B |
| `09-tasks-and-comments/` | SPEC-TASK | Tarefas, campos, busca/filtro, comentários, menções, atividade, (anexos) | B |
| `10-realtime-protocol/` | SPEC-RT | Hub, envelope, catálogo de eventos (JSON Schema), grupos, ciclo de vida | C |
| `11-presence/` | SPEC-PRES | Presença, viewers, TTL, heartbeat | B/C |
| `12-concurrency/` | SPEC-CONC | Versionamento, política por operação, idempotência, otimismo no frontend | D |
| `13-event-delivery/` | SPEC-EVT | Outbox, dispatcher, retry, DLQ, seq, catch-up, snapshot | D |
| `14-notifications/` | SPEC-NOTIF | Tipos, gatilhos (menção, atribuição), persistência, push | B/C |
| `15-observability/` | SPEC-OBS | Logs, traces, métricas, health, redaction | C |
| `16-testing/` | SPEC-TEST | Pirâmide, cenários obrigatórios de tempo real, E2E multiusuário | D |
| `17-deployment/` | SPEC-DEPLOY | Compose, CI, ambiente-alvo, custos e suspensão | E/I |
| `docs/adr/` | ADR-001…013 | Decisões da §4 | C |
| `specs/plan.md` | — | Plano incremental com dependências (Fase E) | E |
| `specs/traceability.md` | — | Matriz gerada | contínuo |

### 10.3 Prévia do plano incremental (detalhado na Fase E)

1. **F:** fundação: git, solução .NET, app Vite, Compose (Postgres + Aspire Dashboard), CI (build, lint, testes, Testcontainers), health checks.
2. **G1 (walking skeleton de tempo real):** auth básica, 1 org/projeto/quadro seed, criar e mover tarefa via HTTP, outbox, hub, dois clientes vendo a mudança, e o **E2E multiusuário mínimo já no CI**. Valida a arquitetura de ponta a ponta antes de expandir o escopo.
3. **G2:** concorrência (versão, 409, UI de conflito), idempotência, catch-up por seq e reconexão.
4. **G3:** orgs, membros, convites, RBAC completo e revogação ao vivo.
5. **G4:** colunas completas, campos da tarefa, etiquetas, responsáveis, busca e filtros.
6. **G5:** comentários, menções, atividade, notificações.
7. **G6:** presença e viewers.
8. **G7 (opcional):** anexos.
9. **H/I:** testes de carga leve (k6 com N conexões), profile multi-instância com Redis, observabilidade completa, deploy e documentação de custos.

---

## 11. Perguntas bloqueantes

Só listo o que muda decisões estruturais. Para cada pergunta há um **default**, que adoto se você aprovar sem responder.

| # | Pergunta | Default proposto |
|---|---|---|
| Q1 | **Política de conflito na movimentação de tarefa:** rejeitar com 409 quando a versão estiver obsoleta (strict) ou aplicar last-writer-wins só para moves (menos atrito, mas um move pode "desfazer" o de outro sem aviso)? | **Strict (409)** com rollback e aviso. Para edição de campos, sempre strict. |
| Q2 | **Anexos entram no escopo?** Se sim: armazenamento local (volume) em dev e S3-compatível (MinIO local / bucket no deploy)? | **Fora do MVP** (fase G7 opcional), com a interface `IFileStorage` prevista. |
| Q3 | **Alvo de deploy e orçamento:** é aceitável um custo mensal pequeno (ex.: Fly.io / VPS) ou o requisito é custo zero, aceitando suspensão e cold start? | **Custo zero para demo** (Render/Railway + Neon), com suspensão documentada, e Fly.io/VPS como recomendação "produção". Decisão final na Fase I. |
| Q4 | **Autenticação:** pode ser própria (ASP.NET Core Identity + cookie) ou você quer demonstrar OIDC com um IdP (Keycloak no Compose / Entra ID)? | **Identity + cookie same-origin**, com OIDC como evolução documentada. |

Não-bloqueantes (decido com o default e registro em ADR, salvo objeção): shadcn/ui + Tailwind, dnd-kit, xUnit, Aspire Dashboard, PostgreSQL 17, idioma pt-BR nos docs e inglês no código, `git init` agora.

---

## 12. Status

- [x] Repositório inspecionado
- [x] Discovery, premissas, riscos, perguntas
- [x] Arquitetura inicial e protocolo (rascunho)
- [x] Índice de specs e método de rastreabilidade
- [x] **Aprovação explícita** (2026-12-15), que liberou a Fase B

### 12.1 Decisões registradas na aprovação

| Pergunta | Decisão |
|---|---|
| Q1 | Movimentação **strict (409)** com rollback e aviso. Edição de campos sempre strict. |
| Q2 | Anexos **fora do MVP** (G7 opcional), com `IFileStorage` previsto. |
| Q3 | **Custo zero para demo**, com suspensão documentada. Decisão final de host na Fase I. |
| Q4 | **ASP.NET Core Identity + cookie same-origin**. OIDC como evolução. |
| Extra | `git init` executado (branch `main`). IDs de spec por área (`SPEC-<ÁREA>`). |

### 12.2 Refinamentos introduzidos na Fase B (pendentes de revisão)

| ID | Refinamento | Onde |
|---|---|---|
| B-01 | Qualquer org `Member` pode criar projetos. | SPEC-AUTH §6.3 |
| B-02 | **Refina o ADR-005:** conflito detectado **por grupo de campos** (`title`, `description`, `priority`, `dueDate`, `position`, `archived`), não pela versão inteira da entidade. Um move não invalida uma edição de descrição concorrente, e vice-versa. A `version` da entidade continua existindo para ordenação e ETag. | SPEC-TASK §6.2 |
| B-03 | O canal `org:{orgId}` da §6.5 pode vazar nomes de projetos privados. Tendência: substituir por `Clients.Users(<quem tem acesso>)` (decisão na Fase C). | SPEC-ORG §13 |
| B-04 | Status da tarefa = categoria da coluna (`todo`/`in_progress`/`done`). Não existe campo de status independente. | SPEC-BOARD, SPEC-TASK |
| B-05 | Atividade gravada na **mesma transação** do evento (projeção síncrona), e não por um consumidor assíncrono. | SPEC-TASK BR-ACT-001 |
| B-06 | Notificações criadas na mesma transação do evento de origem, publicadas pelo outbox no canal `user:{id}` e recuperadas por refetch, sem seq. | SPEC-NOTIF |
