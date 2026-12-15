# SPEC-DATA: Modelo de Dados

| Campo | Valor |
|---|---|
| ID | SPEC-DATA |
| Status | Aprovada (Fase C) |
| Depende de | SPEC-ARCH, ADR-004/005/006/008/009 |
| Última atualização | 2026-12-15 |

## 1. Convenções
snake_case. PKs `uuid` (v7, geradas na aplicação). Timestamps `timestamptz` (UTC). Soft delete via `archived_at`/`deleted_at`. Strings com limite (`varchar(n)`) conforme as BRs. Ranks com `COLLATE "C"`.

## 2. ERD
```mermaid
erDiagram
  users ||--o{ org_members : ""
  organizations ||--o{ org_members : ""
  organizations ||--o{ projects : ""
  organizations ||--o{ invitations : ""
  projects ||--o{ project_members : ""
  users ||--o{ project_members : ""
  projects ||--o{ boards : ""
  boards ||--o{ columns : ""
  columns ||--o{ tasks : ""
  tasks ||--o{ task_assignees : ""
  tasks ||--o{ task_labels : ""
  projects ||--o{ labels : ""
  tasks ||--o{ comments : ""
  comments ||--o{ comment_mentions : ""
  projects ||--o{ project_events : ""
  projects ||--o{ activity_entries : ""
  users ||--o{ notifications : ""
```

## 3. Tabelas

| Tabela | Colunas principais | Restrições e índices |
|---|---|---|
| `users` (Identity, `AspNetUsers` renomeada) | id, email, normalized_email, password_hash, security_stamp, display_name(80), avatar_color(7), last_org_id, lockout_end, access_failed_count | UNIQUE(normalized_email) |
| `organizations` | id, name(80), slug(100), created_at | UNIQUE(slug) |
| `org_members` | org_id, user_id, role(`Owner`/`Admin`/`Member`), joined_at | PK(org_id, user_id); IX(user_id) |
| `invitations` | id, org_id, email, org_role, project_grants jsonb `[{projectId, role}]`, token_hash(64), invited_by, created_at, expires_at, accepted_at, revoked_at | UNIQUE(token_hash); UNIQUE parcial(org_id, email) WHERE pendente |
| `projects` | id, org_id, name(100), key(10), description(2000), event_seq bigint, task_seq bigint, version, created_at, archived_at | UNIQUE(org_id, key); IX(org_id) |
| `project_members` | project_id, user_id, role(`ProjectAdmin`/`Editor`/`Viewer`), joined_at | PK(project_id, user_id); IX(user_id) |
| `boards` | id, project_id, name(60), version, created_at, archived_at | IX(project_id) |
| `columns` | id, board_id, project_id, name(50), category, rank(64, C), wip_limit, version, archived_at | IX(board_id, rank) |
| `tasks` | id, project_id, board_id, column_id, number, title(200), description(20000), priority, due_date date, rank(64, C), created_by, created_at, updated_at, completed_at, archived_at, version, title_version, description_version, priority_version, due_date_version, position_version, search_vector tsvector | UNIQUE(project_id, number); IX(column_id, rank) WHERE archived_at IS NULL; IX(board_id) WHERE archived_at IS NULL; GIN(search_vector); IX(project_id, due_date) |
| `task_assignees` | task_id, user_id | PK(task_id, user_id); IX(user_id) |
| `labels` | id, project_id, name(30), color(7), archived_at | UNIQUE parcial(project_id, lower(name)) WHERE archived_at IS NULL |
| `task_labels` | task_id, label_id | PK |
| `comments` | id, task_id, project_id, author_id, body(5000), created_at, edited_at, deleted_at, version | IX(task_id, created_at, id) |
| `comment_mentions` | comment_id, user_id | PK |
| `project_events` | project_id, seq, event_id, type(50), actor_id, actor_name, resource_type, resource_id, resource_version, command_id, correlation_id, payload jsonb, occurred_at, status(`pending`/`published`/`dead_letter`), attempts, next_attempt_at, published_at, last_error | PK(project_id, seq); UNIQUE(event_id); IX(next_attempt_at) WHERE status='pending' |
| `activity_entries` | id, project_id, task_id, event_id, actor_id, actor_name, kind, data jsonb, occurred_at | IX(task_id, occurred_at DESC); IX(project_id, occurred_at DESC) |
| `notifications` | id, user_id, project_id, type, event_id, data jsonb, created_at, read_at | UNIQUE(event_id, user_id); IX(user_id, created_at DESC) |
| `idempotency_keys` | user_id, key(100), request_hash(64), status_code, response_body text, created_at | PK(user_id, key); IX(created_at) |

## 4. Integridade
- FKs com `ON DELETE RESTRICT` (não há exclusão física de domínio no MVP).
- A consistência de `tasks.project_id`, `board_id` e `column_id` é garantida pelo domínio e verificada em teste. Considerar FK composta `(column_id, board_id) → columns(id, board_id)` (aplicada).
- `CHECK (priority IN (...))`, `CHECK (category IN (...))`, `CHECK (role IN (...))`.

## 5. Retenção
| Dado | Retenção | Mecanismo |
|---|---|---|
| `project_events` publicados | 30 dias | job diário (`DELETE … WHERE occurred_at < now()-30d AND status='published'`). O `min(seq)` por projeto define o limite do 410. |
| `idempotency_keys` | 24 h | job horário |
| `notifications` | lidas 90 d, não lidas 180 d | job diário |
| `activity_entries` | permanente | — |

## 6. Migrations
EF Core migrations em `backend/src/Syncora.Api/Infrastructure/Persistence/Migrations`. Aplicadas automaticamente na subida quando `Database:MigrateOnStartup=true` (dev, test, compose). Os testes de integração aplicam todas as migrations num Postgres limpo (Testcontainers), o que funciona como teste de migration.

## 7. Histórico
| Data | Mudança |
|---|---|
| 2026-12-15 | Criação (Fase C) |
