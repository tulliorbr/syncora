# SPEC-CONC: Concorrência e Sincronização

| Campo | Valor |
|---|---|
| ID | SPEC-CONC |
| Status | Aprovada (Fase D) |
| Depende de | ADR-005, ADR-006, ADR-009, ADR-010, ADR-015, SPEC-TASK §6.2–6.4 |
| Última atualização | 2026-12-15 |

## 1. Objetivo
Consolidar a estratégia de concorrência de servidor e cliente: serialização, detecção de conflito, idempotência, ordenação, atualização otimista e rollback.

## 2. Servidor

### 2.1 Serialização
Todo comando de projeto roda dentro de `CommandRunner.RunAsync(projectId, …)`:
1. `BEGIN` (READ COMMITTED).
2. `SELECT id, event_seq, archived_at FROM projects WHERE id=@p FOR UPDATE`. Projeto arquivado → `PROJECT_ARCHIVED` (exceto em restore).
3. Autorização (papel efetivo) e handler de domínio.
4. Para cada evento emitido: `seq = ++event_seq`. INSERT do evento, da atividade e das notificações.
5. `UPDATE projects SET event_seq=@seq`. INSERT `idempotency_keys`. `COMMIT`.
6. Sinal ao dispatcher.

Comandos que afetam vários projetos (remover membro da org) bloqueiam os projetos em ordem crescente de id.

### 2.2 Política por operação
| Operação | Pré-condição | Conflito |
|---|---|---|
| `PATCH /tasks/{id}` | `baseVersion` | algum grupo enviado com `*_version > baseVersion` → 409 + `conflictingFields` |
| `POST /tasks/{id}/move` | `baseVersion` | `position_version > baseVersion` → 409 |
| assignees / labels PUT e DELETE | — | nunca (idempotente) |
| archive / restore | — | nunca (idempotente) |
| mutação em tarefa arquivada | — | 409 `TASK_ARCHIVED` |
| coluna, quadro e projeto (PATCH, move) | `If-Match: "v{n}"` ou `expectedVersion` | `version != esperado` → 409 |
| comentário PATCH | `baseVersion` | `version != base` → 409 |

### 2.3 Detecção de conflito (domínio puro)
```
ConflictDetector.Detect(fieldVersions, baseVersion, requestedGroups) → conflictingGroups[]
  conflito(g) ⇔ fieldVersions[g] > baseVersion
```
Aplicação: `version += 1` e `fieldVersions[g] = version` para cada grupo **efetivamente alterado** (BR-TASK-011: patch sem mudança não incrementa).

### 2.4 Por que a tarefa não fica duplicada nem num estado impossível
1. **Estrutural:** uma linha por tarefa, `column_id NOT NULL`. Não existe tabela de junção.
2. **Referencial:** FK composta `(column_id, board_id)` garante que a coluna pertence ao quadro da tarefa.
3. **Serialização:** o lock do projeto impede que dois moves leiam o mesmo estado ao mesmo tempo.
4. **Semântica:** `baseVersion` impede que um move feito a partir de uma posição obsoleta sobrescreva outro sem aviso.
5. **Coluna arquivada:** verificada dentro do mesmo lock (corrida arquivar × mover resolvida, AC-COL-006.2).

### 2.5 Idempotência
Conforme ADR-009. A chave é única por usuário. O replay devolve status e corpo idênticos.

## 3. Cliente

### 3.1 Registro de operações (`pendingOps`, Zustand)
`{ commandId, kind, entityId, status: 'pending'|'failed'|'conflict', error?, retry() }`.

### 3.2 Ciclo de uma mutação otimista
```
onMutate: cancela queries do quadro → snapshot anterior → aplica o patch → pendingOps.add(pending)
  sucesso HTTP: upsert com a entidade da resposta (se version > cache) → pendingOps.remove
  eco do evento (commandId conhecido): upsert normal (idempotente) → pendingOps.remove
  409 VERSION_CONFLICT: rollback para `current` do 409 → pendingOps = conflict → diálogo
  409/410/403/404/422 definitivos: rollback (ou refetch) → toast com o motivo → remove
  rede/5xx/429: rollback → pendingOps = failed (retry com o mesmo commandId)
```
"Rollback" restaura o **estado do servidor mais recente conhecido** (eventos aplicados no meio do caminho são preservados), e não cegamente o snapshot de antes. Implementação: a mutação otimista é uma *camada* sobre o cache. Desfazê-la significa remover a camada e reaplicar a entidade do servidor (resposta, `current` do 409 ou o valor do cache atualizado por evento).

### 3.3 Edição com rascunho
O formulário do detalhe guarda o rascunho e a `baseVersion` de quando a edição começou. Um evento que altera o mesmo campo durante a edição mostra o aviso "X alterou este campo", sem trocar o rascunho.

## 4. Critérios de aceite
Os ACs normativos estão em SPEC-TASK (AC-TASK-004.*, 006.*), SPEC-BOARD (AC-COL-003.2, 006.2) e SPEC-FR (AC-RT-004.1, 010.1). Adicionais:
- **AC-CONC-001:** 50 moves concorrentes da mesma tarefa com a mesma `baseVersion` → exatamente 1 sucesso e 49 respostas 409. No final, existe 1 linha e `seq` sem lacunas.
- **AC-CONC-002:** 20 criações concorrentes em projetos diferentes não se bloqueiam (lock por projeto, não global).
- **AC-CONC-003:** mesma `Idempotency-Key` enviada 5 vezes em paralelo → 1 efeito, 1 evento, 5 respostas idênticas.
- **AC-CONC-004 (frontend):** rollback depois de 5xx preserva um evento remoto aplicado durante a mutação pendente.

## 5. Histórico
| Data | Mudança |
|---|---|
| 2026-12-15 | Criação (Fase D) |
