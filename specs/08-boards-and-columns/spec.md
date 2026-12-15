# SPEC-BOARD: Quadros e Colunas

| Campo | Valor |
|---|---|
| ID | SPEC-BOARD |
| Status | Em revisão |
| Depende de | SPEC-ORG, SPEC-AUTH, ADR-005, ADR-006 |
| Última atualização | 2026-12-15 |

## 1. Objetivo
Definir os quadros Kanban de um projeto e as colunas deles: criação, renomeação, reordenação, arquivamento, a categoria de status e o carregamento consistente do quadro (snapshot).

## 2. Escopo
**Dentro:** CRUD de quadro (sem exclusão física), CRUD de coluna, reordenação de colunas, categoria e limite WIP informativo, snapshot do quadro.
**Fora:** swimlanes, automações por coluna, templates de quadro, quadros compartilhados entre projetos.

## 3. Atores
ProjectAdmin (gerencia), Editor e Viewer (leem).

## 4. Requisitos funcionais
| ID | Requisito | Prior. |
|---|---|---|
| FR-BOARD-001 | Todo projeto novo nasce com um quadro padrão (BR-BOARD-001). | MVP |
| FR-BOARD-002 | ProjectAdmin cria quadros adicionais no projeto. Cada quadro novo nasce com as colunas padrão. | MVP |
| FR-BOARD-003 | ProjectAdmin renomeia um quadro. | MVP |
| FR-BOARD-004 | ProjectAdmin arquiva e restaura um quadro (o último quadro ativo não pode ser arquivado). | MVP |
| FR-BOARD-005 | Os membros listam os quadros do projeto e alternam entre eles. A URL identifica o quadro. | MVP |
| FR-BOARD-006 | `GET` do quadro retorna um **snapshot consistente**: quadro, colunas ativas, tarefas ativas (resumo do card) e o `seq` atual do projeto, lidos na mesma transação. | MVP |
| FR-COL-001 | ProjectAdmin cria uma coluna (nome, categoria e posição; por padrão, no fim). | MVP |
| FR-COL-002 | ProjectAdmin renomeia uma coluna e muda a categoria dela. | MVP |
| FR-COL-003 | ProjectAdmin reordena colunas com drag and drop **ou** teclado / menu "Mover para a esquerda/direita". | MVP |
| FR-COL-004 | ProjectAdmin define um limite WIP opcional. Acima do limite, a coluna mostra um alerta visual (não bloqueia). | MVP |
| FR-COL-005 | Coluna de categoria `done` marca `completedAt` nas tarefas que entram nela e limpa o campo nas que saem. | MVP |
| FR-COL-006 | ProjectAdmin arquiva uma coluna **sem tarefas ativas**. Uma coluna com tarefas exige mover ou arquivar as tarefas antes. | MVP |
| FR-COL-007 | ProjectAdmin restaura uma coluna arquivada (ela volta no fim do quadro). | MVP |
| FR-COL-008 | Todas as mudanças de quadro e coluna são publicadas em tempo real aos membros do projeto. | MVP |

## 5. NFR específicos
- O snapshot de um quadro com 500 tarefas ativas carrega em até 1 s p95 (local) (NFR-PERF-003).
- O drag and drop de colunas é operável por teclado e anunciado por leitor de tela (NFR-A11Y-003).

## 6. Regras de negócio
| ID | Regra |
|---|---|
| BR-BOARD-001 | Colunas padrão: "A fazer" (`todo`), "Em andamento" (`in_progress`), "Concluído" (`done`). |
| BR-BOARD-002 | Nome do quadro: 1 a 60 caracteres. Até 20 quadros ativos por projeto. |
| BR-BOARD-003 | Um projeto tem pelo menos 1 quadro ativo. |
| BR-BOARD-004 | Quadro arquivado: oculto da navegação. As tarefas dele permanecem (ativas, mas invisíveis nas visões do quadro) e continuam acessíveis pela busca. Ao restaurar, tudo volta. |
| BR-COL-001 | Nome da coluna: 1 a 50 caracteres. Nomes repetidos são permitidos (sem unicidade). |
| BR-COL-002 | Até 30 colunas ativas por quadro. |
| BR-COL-003 | Categoria ∈ {`todo`, `in_progress`, `done`}. Um quadro precisa ter pelo menos 1 coluna ativa de qualquer categoria. |
| BR-COL-004 | Ordem das colunas: `rank` fracionário (ADR-006). Reordenar altera só o `rank` da coluna movida. O servidor calcula o rank a partir de `beforeColumnId` e `afterColumnId`. |
| BR-COL-005 | Reordenar, renomear e mudar a categoria exigem `expectedVersion` da coluna. Versão obsoleta → 409 (ADR-005). |
| BR-COL-006 | Arquivar uma coluna com tarefas ativas → 409 `COLUMN_NOT_EMPTY`, com a contagem. A verificação e o arquivamento acontecem na mesma transação, com lock na coluna, para evitar a corrida "tarefa movida para a coluna enquanto ela é arquivada". |
| BR-COL-007 | Mover ou criar uma tarefa numa coluna arquivada → 409 `COLUMN_ARCHIVED`. |
| BR-COL-008 | Mudar a categoria de uma coluna para ou de `done` recalcula `completedAt` das tarefas dela. É publicado como um único evento `ColumnUpdated` (sem um evento por tarefa) e os clientes recalculam localmente. |
| BR-COL-009 | O limite WIP é um inteiro de 1 a 999, ou nulo. |

## 7. Fluxos
### 7.1 Principal: reordenar coluna
1. O ProjectAdmin arrasta "Em revisão" para entre "Em andamento" e "Concluído". A UI aplica de forma otimista.
2. `POST /api/columns/{id}/move { beforeColumnId, afterColumnId, expectedVersion }` + `Idempotency-Key`.
3. O servidor valida que as colunas vizinhas pertencem ao mesmo quadro e estão ativas, calcula o rank e grava (versão +1, evento `ColumnReordered`).
4. Os outros clientes aplicam o evento.

### 7.2 Alternativos
- **Vizinhos mudaram** (outra coluna foi movida no meio tempo, mas a coluna movida não): aceito. O rank é calculado sobre os vizinhos informados, se ainda forem adjacentes. Se não forem, o servidor recalcula usando `afterColumnId` como âncora. O resultado final é o mesmo para todos via evento.
- **A mesma coluna foi movida por outro:** 409 → rollback e aviso.
- **Arquivar com tarefas:** diálogo "Mova ou arquive as N tarefas antes", com atalho "Arquivar todas as tarefas desta coluna" (uma ação em lote: N eventos `TaskArchived` seguidos de `ColumnArchived`).

## 8. Critérios de aceite
- **AC-BOARD-001.1:** *Dado* um projeto recém-criado, *quando* o quadro é carregado, *então* há 3 colunas na ordem e com as categorias de BR-BOARD-001.
- **AC-BOARD-004.1:** *Dado* um projeto com um único quadro ativo, *quando* alguém tenta arquivá-lo, *então* recebe 409 `LAST_BOARD`.
- **AC-BOARD-006.1:** *Dado* um quadro, *quando* o snapshot é obtido, *então* a resposta contém `seq` igual ao `event_seq` do projeto no instante da leitura. Teste: com escritas concorrentes durante o GET, aplicar os eventos com `seq` maior que o do snapshot leva exatamente ao estado do banco.
- **AC-BOARD-006.2:** *Dado* tarefas e colunas arquivadas, *quando* o snapshot é obtido, *então* elas não estão incluídas.
- **AC-COL-001.1:** *Dado* um ProjectAdmin, *quando* ele cria a coluna "Em revisão" sem posição, *então* ela fica no fim e `ColumnCreated` é publicado.
- **AC-COL-001.2:** *Dado* um Editor, *quando* ele tenta criar uma coluna, *então* recebe 403.
- **AC-COL-003.1:** *Dado* colunas [A, B, C], *quando* C é movida para entre A e B, *então* a ordem persistida é [A, C, B], só o `rank` de C mudou e `ColumnReordered` contém o novo rank.
- **AC-COL-003.2:** *Dado* dois ProjectAdmins movendo a mesma coluna com a mesma `expectedVersion`, *quando* os dois requests concorrem, *então* exatamente um é aceito e o outro recebe 409. A ordem final é igual em ambos os clientes.
- **AC-COL-003.3:** *Dado* o foco de teclado numa coluna, *quando* o usuário usa o atalho de mover para a direita, *então* a coluna é movida e um anúncio ARIA confirma a nova posição.
- **AC-COL-004.1:** *Dado* WIP = 3 e 4 tarefas na coluna, *quando* o quadro é exibido, *então* a coluna mostra o alerta de WIP excedido, e mover uma 5ª tarefa **é permitido**.
- **AC-COL-005.1:** *Dado* uma tarefa movida para uma coluna `done`, *quando* o move é confirmado, *então* `completedAt` é preenchido. Ao sair para uma coluna `todo`, o campo é limpo.
- **AC-COL-006.1:** *Dado* uma coluna com 2 tarefas ativas, *quando* alguém tenta arquivá-la, *então* recebe 409 `COLUMN_NOT_EMPTY` com `activeTaskCount: 2`.
- **AC-COL-006.2:** *Dado* um arquivamento de coluna e um move de tarefa para a mesma coluna simultâneos, *quando* ambos são processados, *então* ou o arquivamento falha com `COLUMN_NOT_EMPTY` ou o move falha com `COLUMN_ARCHIVED`. Nunca fica uma tarefa ativa numa coluna arquivada.
- **AC-BOARD-002.1:** *Dado* um ProjectAdmin, *quando* ele cria o quadro "Bugs", *então* ele nasce com as 3 colunas padrão e `BoardCreated` é publicado. O 21º quadro ativo → 409 `LIMIT_REACHED`.
- **AC-BOARD-003.1:** *Dado* a renomeação de um quadro com `If-Match` obsoleto, *quando* enviada, *então* recebe 409. Com a versão correta, `BoardRenamed` é publicado.
- **AC-BOARD-005.1:** *Dado* um projeto com 2 quadros, *quando* o usuário alterna entre eles, *então* a URL muda para `…/b/{boardId}`, abrir essa URL direto leva ao mesmo quadro, e a presença "vendo o quadro" acompanha a troca.
- **AC-COL-002.1:** *Dado* uma coluna `in_progress` com 2 tarefas, *quando* a categoria muda para `done`, *então* as 2 tarefas recebem `completedAt`, e um único `ColumnUpdated` é publicado.
- **AC-COL-007.1:** *Dado* uma coluna arquivada, *quando* é restaurada, *então* volta no fim do quadro e `ColumnRestored` é publicado.
- **AC-COL-008.1:** *Dado* A e B no mesmo quadro, *quando* A renomeia uma coluna, *então* B vê o nome novo sem reload.

## 9. Contratos (resumo)
| Método | Rota | Papel |
|---|---|---|
| GET | `/api/projects/{projectId}/boards` | Viewer |
| POST | `/api/projects/{projectId}/boards` | ProjectAdmin |
| GET | `/api/boards/{boardId}` (snapshot) | Viewer |
| PATCH | `/api/boards/{boardId}` (`If-Match`) | ProjectAdmin |
| POST | `/api/boards/{boardId}/archive` · `/restore` | ProjectAdmin |
| POST | `/api/boards/{boardId}/columns` | ProjectAdmin |
| PATCH | `/api/columns/{columnId}` (nome, categoria, WIP; `If-Match`) | ProjectAdmin |
| POST | `/api/columns/{columnId}/move` | ProjectAdmin |
| POST | `/api/columns/{columnId}/archive` · `/restore` | ProjectAdmin |

Snapshot (resumo):
```json
{ "board": {"id":"…","name":"…","version":3},
  "columns": [{"id":"…","name":"A fazer","category":"todo","rank":"a0","wipLimit":null,"version":1}],
  "tasks": [{"id":"…","number":42,"key":"SYN-42","columnId":"…","rank":"a0V","title":"…","priority":"high",
             "dueDate":"2026-12-20","assigneeIds":["…"],"labelIds":["…"],"commentCount":3,"version":7}],
  "seq": 1842 }
```

**Eventos:** `BoardCreated`, `BoardRenamed`, `BoardArchived`, `BoardRestored`, `ColumnCreated`, `ColumnUpdated` (nome, categoria, WIP), `ColumnReordered`, `ColumnArchived`, `ColumnRestored`, `ColumnTasksRebalanced`.

## 10. Cenários de falha
| Cenário | Comportamento |
|---|---|
| Rank esgotado (chave longa demais depois de muitas inserções no mesmo ponto) | Rebalance automático da coluna (ou do quadro, no caso de colunas) na mesma transação. O evento `ColumnTasksRebalanced` traz os novos ranks. |
| `beforeColumnId` pertence a outro quadro ou está arquivada | 422 `INVALID_POSITION`. |
| Snapshot muito grande (acima de 2.000 tarefas ativas) | Retorna 200 com as primeiras 2.000 e `truncated: true`. A UI avisa e oferece filtros (limite documentado, P1). |

## 11. Autorização
Leitura: Viewer+. Mutação: ProjectAdmin (SPEC-AUTH §6.3). O quadro e a coluna resolvem o projeto pelo banco.

## 12. Estratégia de testes
| Nível | Cobertura |
|---|---|
| Unitário | Algoritmo de rank (entre, início, fim, esgotamento, rebalance), regras de categoria e WIP. |
| Integração | Consistência do snapshot sob escrita concorrente, corrida arquivar coluna × mover tarefa, 409 em reordenação concorrente. |
| Hub | Propagação dos eventos de coluna para N clientes. |
| Frontend | Componente de coluna (WIP, somente leitura para Editor), DnD e teclado de colunas, rollback. |
| E2E | Reordenar coluna em A e ver em B. |

## 13. Dependências e riscos
- Depende de SPEC-TASK (contagem de tarefas, `completedAt`).
- Risco: complexidade do recálculo de `completedAt` ao mudar a categoria. Mitigação: um único UPDATE em lote e um único evento.

## 14. Histórico
| Data | Mudança |
|---|---|
| 2026-12-15 | Criação (Fase B) |
