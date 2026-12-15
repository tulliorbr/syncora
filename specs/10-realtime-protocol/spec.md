# SPEC-RT: Protocolo de Tempo Real

| Campo | Valor |
|---|---|
| ID | SPEC-RT |
| Status | Aprovada (Fase C) |
| Depende de | SPEC-FR §4, ADR-002, ADR-008, ADR-010 |
| Última atualização | 2026-12-15 |

## 1. Objetivo
Definir o contrato exato entre a SPA e o servidor no canal de tempo real: hub, métodos, mensagens, envelope e catálogo de eventos, grupos, ciclo de vida e recuperação.

## 2. Transporte
- Endpoint: `/hubs/collab` (SignalR, protocolo JSON, transporte **WebSockets** com fallback SSE/long polling habilitado só em dev).
- Autenticação: cookie de sessão (ADR-003). Handshake sem cookie → 401. `Origin` fora da lista permitida → 403.
- Limites: `MaximumReceiveMessageSize = 32 KB`, `KeepAliveInterval = 15 s`, `ClientTimeoutInterval = 45 s`, no máximo 10 conexões por usuário, rate limit de 30 invocações por 10 s por conexão (excedente → `HubException("rate_limited")`).
- Cliente: `withAutomaticReconnect([0, 2000, 5000, 10000, 30000, …])` com jitter de ±20%. Esgotado o período de 5 min, entra em `disconnected` com retry manual.

## 3. Grupos
| Grupo | Membros | Conteúdo |
|---|---|---|
| `project:{projectId}` | conexões que fizeram `JoinProject` autorizado | eventos de domínio (com seq) e `presence` |
| `board:{boardId}` | conexões que estão vendo o quadro | `viewers` (scope board) |
| `task:{taskId}` | conexões com a tarefa aberta | `viewers` (scope task) |
| usuário (`Clients.User(userId)`) | todas as conexões do usuário | `notification`, `notificationsRead`, `accessRevoked` |

**Sem canal de organização** (decisão B-03): o dashboard é atualizado por refetch (foco da janela, ou ao receber a notificação `AddedToProject`).

**Isolamento:** o nome do grupo é sempre derivado de IDs **carregados do banco** depois da autorização. O dispatcher publica no `project_id` gravado no evento. `ViewBoard` e `ViewTask` só são aceitos se o recurso pertencer a um projeto em que a conexão já entrou.

## 4. Métodos client → server

| Método | Parâmetros | Retorno | Erros |
|---|---|---|---|
| `JoinProject` | `projectId: uuid` | `{ projectId, currentSeq: number, presence: PresenceUser[] }` | `forbidden` (sem papel efetivo ou inexistente) |
| `LeaveProject` | `projectId` | `void` | — |
| `ViewBoard` | `boardId: uuid \| null` | `{ viewers: PresenceUser[] }` | `forbidden` |
| `ViewTask` | `taskId: uuid \| null` | `{ viewers: PresenceUser[] }` | `forbidden` |
| `Heartbeat` | — | `void` | — |

`PresenceUser = { userId, displayName, avatarColor }`

## 5. Mensagens server → client

| Método | Payload |
|---|---|
| `event` | `EventEnvelope` (§6) |
| `presence` | `{ projectId, users: PresenceUser[] }`: **lista completa** a cada mudança (é pequena e mais robusta que deltas) |
| `viewers` | `{ scope: "board" \| "task", id, users: PresenceUser[] }` |
| `notification` | `NotificationDto` (SPEC-NOTIF) |
| `notificationsRead` | `{ ids?: uuid[], upTo?: string }` |
| `accessRevoked` | `{ projectId }` |

## 6. Envelope (v1)

```ts
interface EventEnvelope<T = unknown> {
  eventId: string;        // uuid v7
  type: EventType;
  version: 1;
  projectId: string;
  seq: number;            // sem lacunas por projeto
  occurredAt: string;     // ISO 8601 UTC
  actor: { userId: string | null; displayName: string }; // null = system
  resource: { type: "Project" | "Board" | "Column" | "Task" | "Label" | "Comment" | "Member"; id: string; version: number | null };
  commandId: string | null;     // Idempotency-Key de origem
  correlationId: string | null; // traceparent
  payload: T;
}
```

JSON Schema: [`contracts/events.v1.schema.json`](contracts/events.v1.schema.json).

## 7. Catálogo de eventos (v1)

Princípio: **eventos de entidade carregam a entidade completa (DTO)**. O cliente faz *upsert se `resource.version` > a versão em cache*. Isso simplifica o reducer e torna os eventos autossuficientes. Os campos extras (`changedFields`, `fromColumnId`) servem só à UI.

| Tipo | Payload | Autorização (para gerar) | Efeito no cliente |
|---|---|---|---|
| `ProjectUpdated` | `{ project: ProjectDto }` | ProjectAdmin | atualiza o cabeçalho |
| `ProjectArchived` / `ProjectRestored` | `{ project }` | ProjectAdmin | modo somente leitura on/off |
| `BoardCreated` / `BoardRenamed` / `BoardArchived` / `BoardRestored` | `{ board: BoardDto }` | ProjectAdmin | lista de quadros; arquivado → sai do quadro |
| `ColumnCreated` / `ColumnUpdated` / `ColumnReordered` / `ColumnArchived` / `ColumnRestored` | `{ column: ColumnDto }` | ProjectAdmin | upsert ou remoção, reordena por rank |
| `ColumnTasksRebalanced` | `{ columnId, ranks: { taskId, rank }[] }` | (sistema, no comando de move) | atualiza ranks |
| `TaskCreated` | `{ task: TaskDto }` | Editor | upsert (reconcilia o `commandId` local) |
| `TaskUpdated` | `{ task, changedFields: ("title"\|"description"\|"priority"\|"dueDate")[] }` | Editor | upsert; aviso se o campo está em edição |
| `TaskMoved` | `{ task, fromColumnId }` | Editor | upsert (muda de coluna) |
| `TaskAssigneesChanged` | `{ task, added: uuid[], removed: uuid[] }` | Editor / sistema | upsert |
| `TaskLabelsChanged` | `{ task, added, removed }` | Editor | upsert |
| `TaskArchived` / `TaskRestored` | `{ task }` | Editor | remove do quadro / reinsere |
| `LabelCreated` / `LabelUpdated` / `LabelArchived` | `{ label: LabelDto }` | Editor | atualiza o catálogo de etiquetas |
| `CommentAdded` / `CommentEdited` / `CommentDeleted` | `{ comment: CommentDto, taskId, commentCount }` | Editor (autor ou admin para excluir) | lista de comentários e contador do card |
| `MemberJoinedProject` / `MemberRoleChanged` | `{ member: MemberDto }` | ProjectAdmin / aceite de convite | lista de membros; se `member.userId` = eu, recarrega permissões |
| `MemberLeftProject` | `{ userId }` | ProjectAdmin / o próprio / sistema | remove o membro; se for eu, o servidor também envia `accessRevoked` |

**Política de duplicidade e ordenação (todos os eventos):** chave de deduplicação `(projectId, seq)`, equivalente ao `eventId`. O cliente aplica estritamente em ordem de `seq`: duplicatas (`seq ≤ lastAppliedSeq`) são descartadas, e lacunas são bufferizadas por 2 s e depois recuperadas. O upsert por `resource.version` protege contra estado obsoleto vindo do snapshot.

**Consumidores:** (1) a SPA (cache do quadro, detalhe, membros); (2) as projeções síncronas no servidor (atividade e notificações), gravadas na mesma transação e não como consumidores assíncronos.

### 7.1 DTOs principais
```ts
TaskDto = { id, projectId, boardId, columnId, number, key, title, description: string|null,
  priority: "none"|"low"|"medium"|"high"|"urgent", dueDate: string|null, rank,
  assigneeIds: string[], labelIds: string[], commentCount, createdBy, createdAt, updatedAt,
  completedAt: string|null, archivedAt: string|null, version,
  fieldVersions: { title, description, priority, dueDate, position } }
ColumnDto = { id, boardId, name, category: "todo"|"in_progress"|"done", rank, wipLimit: number|null, archivedAt, version }
BoardDto  = { id, projectId, name, archivedAt, version }
LabelDto  = { id, projectId, name, color, archivedAt }
CommentDto = { id, taskId, authorId, authorName, body: string|null, createdAt, editedAt, deletedAt, version, mentions: string[] }
MemberDto = { userId, displayName, email, avatarColor, role: "ProjectAdmin"|"Editor"|"Viewer", via: "project"|"organization" }
```
No snapshot do quadro, `TaskDto.description` vem como `null` (economia de payload). Detalhe e eventos trazem o valor completo.

## 8. Ciclo de vida e recuperação

```
[start] → connect → OnConnected (registra a conexão; >10 → abort "too_many_connections")
  → ao abrir o projeto: JoinProject(p)
       servidor: valida o papel efetivo (DB) → Groups.Add("project:p") → presença += conexão
       retorna currentSeq S_srv e a presença
  → cliente: compara com o lastAppliedSeq L (do snapshot em cache)
       L == S_srv → ok
       L <  S_srv → GET /api/projects/p/events?afterSeq=L (paginado até hasMore=false)
       sem snapshot ou 410 → GET /api/boards/{b} (snapshot com seq) → L = snapshot.seq
       eventos ao vivo recebidos durante a recuperação → buffer → aplicados em ordem; ≤ L descartados
  → reconexão (novo connectionId) → reentra em todos os projetos abertos → repete a comparação
  → close (logout, revogação de sessão) → o cliente não reconecta se o motivo for 401
```

Para evitar a corrida entre snapshot e join: o cliente **entra no grupo antes** (ou junto) de buscar o snapshot. Como o snapshot traz o `seq` lido na mesma transação, todo evento ao vivo com `seq > snapshot.seq` é aplicado e os demais são descartados.

### 8.1 Endpoint de recuperação
`GET /api/projects/{projectId}/events?afterSeq={n}&limit={1..500}` (Viewer+)
- 200: `{ events: EventEnvelope[], currentSeq, hasMore }`
- 410 `EVENTS_EXPIRED`: `afterSeq < minRetainedSeq - 1`.

## 9. Critérios de aceite do protocolo
Os ACs funcionais estão em SPEC-FR §4.1. ACs adicionais do protocolo:
- **AC-RT-P01:** o envelope de todo evento publicado valida contra `events.v1.schema.json` (teste de contrato no backend).
- **AC-RT-P02:** `JoinProject` sem acesso devolve `HubException` com a mensagem `forbidden`, e a conexão **não** entra no grupo.
- **AC-RT-P03:** com `afterSeq` além da retenção, a resposta é 410.
- **AC-RT-P04:** a 11ª conexão simultânea do mesmo usuário é encerrada pelo servidor.

## 10. Cenários de falha
| Cenário | Comportamento |
|---|---|
| O cliente perde mensagens (buffer cheio, queda) | Detecta a lacuna de seq → catch-up. |
| O servidor reinicia | Eventos pendentes no outbox são publicados após o restart. Os clientes reconectam e fazem catch-up. |
| Evento entregue duas vezes (retry do dispatcher depois de um ack perdido) | Descartado por seq. |
| Join concorrente com a remoção do membro | Se a remoção comitar antes, o join falha. Se depois, a remoção retira a conexão do grupo (registro de conexões). |

## 11. Histórico
| Data | Mudança |
|---|---|
| 2026-12-15 | Criação (Fase C). Presença como lista completa em vez de deltas. Eventos de entidade com DTO completo. Sem canal de org. |
