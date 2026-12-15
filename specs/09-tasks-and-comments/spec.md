# SPEC-TASK: Tarefas, Etiquetas, Comentários, Atividade e Busca

| Campo | Valor |
|---|---|
| ID | SPEC-TASK |
| Status | Em revisão |
| Depende de | SPEC-BOARD, SPEC-AUTH, ADR-005, ADR-006, ADR-009 |
| Última atualização | 2026-12-15 |

## 1. Objetivo
Especificar o ciclo de vida das tarefas (criar, editar, mover, arquivar, restaurar), seus atributos, comentários com menções, o histórico de atividades e a busca e filtragem, com as **regras de concorrência por operação**.

## 2. Escopo
**Dentro:** tarefa com título, descrição (markdown), responsáveis, prioridade, prazo, etiquetas, datas (criação, atualização, conclusão) e status derivado; comentários; menções; atividade; filtros no quadro; busca paginada no projeto.
**Fora (MVP):** anexos (G7, ver §13), subtarefas, checklists, dependências, estimativas, mover tarefa entre quadros ou projetos, observadores ("watch") explícitos, reações a comentários.

## 3. Atores
Editor e ProjectAdmin (alteram), Viewer (lê), Sistema (gera atividade e notificações).

## 4. Requisitos funcionais

### 4.1 Tarefas
| ID | Requisito | Prior. |
|---|---|---|
| FR-TASK-001 | O Editor cria uma tarefa numa coluna informando só o título (criação inline no fim da coluna, ou no topo pelo menu). Os demais campos são opcionais. | MVP |
| FR-TASK-002 | A tarefa recebe um número sequencial do projeto e a chave `CHAVE-N`. | MVP |
| FR-TASK-003 | O detalhe da tarefa abre num painel com URL própria (`/o/{org}/p/{KEY}/t/{n}`) e é acessível por deep link. | MVP |
| FR-TASK-004 | O Editor edita título, descrição, prioridade e prazo. A edição é **parcial** (só os campos enviados) e condicionada à versão-base (BR-TASK-010). | MVP |
| FR-TASK-005 | O Editor adiciona e remove responsáveis (membros do projeto). | MVP |
| FR-TASK-006 | O Editor move a tarefa entre colunas do mesmo quadro e reordena dentro da coluna, com **drag and drop, teclado e menu "Mover para…"**. | MVP |
| FR-TASK-007 | O Editor adiciona e remove etiquetas da tarefa. | MVP |
| FR-TASK-008 | O Editor cria, renomeia, recolore e arquiva etiquetas do projeto. | MVP |
| FR-TASK-009 | O card e o detalhe mostram as datas de criação, atualização e conclusão, além do prazo. O prazo vencido aparece em destaque (exceto em tarefas `done`). | MVP |
| FR-TASK-010 | O Editor arquiva uma tarefa. Ela sai do quadro de todos em tempo real. | MVP |
| FR-TASK-011 | A visão "Arquivadas" lista as tarefas arquivadas do projeto (paginada, com busca). | MVP |
| FR-TASK-012 | O Editor restaura uma tarefa arquivada (BR-TASK-031). | MVP |
| FR-TASK-013 | O status exibido é derivado da categoria da coluna (`A fazer`, `Em andamento`, `Concluído`). | MVP |
| FR-TASK-014 | Toda mutação de tarefa é publicada em tempo real e reflete no card e no detalhe abertos de outros usuários. | MVP |
| FR-TASK-015 | A UI mostra o estado de sincronização por item: pendente, falhou (com repetir), conflito (com resolver). | MVP |

### 4.2 Comentários e menções
| ID | Requisito | Prior. |
|---|---|---|
| FR-CMT-001 | O Editor adiciona um comentário em markdown a uma tarefa. | MVP |
| FR-CMT-002 | O editor de comentário oferece autocomplete de `@` com os membros do projeto. As menções válidas geram notificação (SPEC-NOTIF). | MVP |
| FR-CMT-003 | O autor edita o próprio comentário. O comentário exibe "(editado)". | MVP |
| FR-CMT-004 | O autor exclui o próprio comentário, e o ProjectAdmin exclui qualquer um. Fica o marcador "Comentário removido". | MVP |
| FR-CMT-005 | Os comentários são listados em ordem cronológica, com paginação por cursor ("carregar anteriores"). | MVP |
| FR-CMT-006 | Comentários novos, editados e excluídos aparecem em tempo real para quem tem a tarefa aberta, e o contador do card se atualiza. | MVP |

### 4.3 Histórico de atividades
| ID | Requisito | Prior. |
|---|---|---|
| FR-ACT-001 | O detalhe da tarefa mostra o histórico de atividades (cronológico, paginado), intercalável com os comentários (aba "Tudo / Comentários / Atividade"). | MVP |
| FR-ACT-002 | O projeto tem um feed de atividade recente (paginado). | MVP |
| FR-ACT-003 | Cada entrada registra o ator, o momento, a ação e, para campos curtos, o valor anterior → o novo. Na descrição, só "alterou a descrição". | MVP |
| FR-ACT-004 | O histórico é imutável e atualizado em tempo real. | MVP |

### 4.4 Busca e filtros
| ID | Requisito | Prior. |
|---|---|---|
| FR-SRCH-001 | O quadro tem filtros **locais** (sobre o snapshot): texto (título/chave), responsável (eu, sem responsável, pessoas), etiqueta, prioridade, prazo (vencidas, próximos 7 dias, sem prazo). | MVP |
| FR-SRCH-002 | Os filtros ficam refletidos na URL (link compartilhável) e combinam com E entre tipos e OU dentro do mesmo tipo. | MVP |
| FR-SRCH-003 | Eventos recebidos são aplicados também sob filtro: tarefas passam a aparecer ou somem conforme passam a casar ou deixam de casar. Se a tarefa saiu do filtro por uma ação **do próprio usuário**, um toast avisa "SYN-42 não corresponde mais ao filtro". | MVP |
| FR-SRCH-004 | A busca do projeto (servidor) usa texto completo em título, descrição e chave, insensível a acentos e caixa. `SYN-42` faz match exato pela chave. | MVP |
| FR-SRCH-005 | A busca aceita os mesmos filtros do quadro, mais quadro, coluna e "incluir arquivadas", e as ordenações relevância, atualização, prazo e prioridade. | MVP |
| FR-SRCH-006 | Resultados paginados por cursor (25 por padrão, 100 no máximo). | MVP |

## 5. NFR específicos
- Busca p95 < 500 ms em projetos com até 50k tarefas (NFR-PERF-005).
- Markdown renderizado com sanitização (sem HTML cru, links com `rel="noopener noreferrer nofollow"`) (NFR-SEC-005).
- Card, detalhe e diálogo de conflito acessíveis (NFR-A11Y-*).

## 6. Regras de negócio

### 6.1 Atributos
| ID | Regra |
|---|---|
| BR-TASK-001 | Título: 1 a 200 caracteres depois de trim, sem caracteres de controle. |
| BR-TASK-002 | Descrição: até 20.000 caracteres, em markdown (CommonMark + GFM: listas, tarefas, tabelas, código). |
| BR-TASK-003 | Prioridade ∈ {`none` (padrão), `low`, `medium`, `high`, `urgent`}. |
| BR-TASK-004 | Prazo: data sem hora (`YYYY-MM-DD`), pode estar no passado. "Vencida" é calculada no **fuso local do usuário** e só para tarefas fora de colunas `done`. |
| BR-TASK-005 | Responsáveis: até 10, cada um com papel efetivo no projeto (qualquer papel). Ao remover um membro do projeto, ele é desatribuído de todas as tarefas do projeto **na mesma transação** (um `TaskAssigneesChanged` por tarefa afetada, com o ator `system`). |
| BR-TASK-006 | Etiquetas: escopo de projeto. Nome de 1 a 30 caracteres, único entre as ativas do projeto (sem diferenciar caixa). Cor de uma paleta fixa de 12 cores acessíveis. Até 100 por projeto e 10 por tarefa. Arquivar uma etiqueta a oculta das tarefas e dos filtros e preserva as associações para uma eventual restauração. |
| BR-TASK-007 | Tarefa nova: rank no fim da coluna (ou no início, se criada pelo "adicionar no topo"). |
| BR-TASK-008 | `updatedAt` muda em qualquer mutação da tarefa (inclusive mover, responsáveis e etiquetas). Comentários **não** alteram `updatedAt`. |

### 6.2 Concorrência na edição (refina o ADR-005)

> **Decisão B-02 (para revisão): detecção de conflito por grupo de campos.** Com uma versão só por entidade, um move feito por Bruno faria a edição de descrição de Ana falhar com 409 sem que exista conflito real. Por isso:
> - A entidade mantém `version` (incrementa a cada mutação; serve para ordenação, ETag e descarte de eventos obsoletos no cliente).
> - Cada **grupo de campos** registra em qual `version` foi alterado por último: `title`, `description`, `priority`, `dueDate`, `position` (coluna + rank), `archived`.
> - O cliente envia `baseVersion` (a versão que ele tinha ao começar a editar). **Há conflito somente se algum grupo enviado foi alterado depois de `baseVersion`.**
> - Responsáveis e etiquetas são operações de conjunto (adicionar ou remover um elemento), comutativas e idempotentes, e **nunca** conflitam.

| ID | Regra |
|---|---|
| BR-TASK-010 | `PATCH` com `baseVersion`: se algum grupo do patch tiver `lastModifiedVersion > baseVersion` → 409 `VERSION_CONFLICT`, com a tarefa atual e a lista `conflictingFields`. Caso contrário, aplica, faz `version += 1` e atualiza a versão dos grupos alterados. |
| BR-TASK-011 | Um patch sem mudança efetiva (valores iguais aos atuais) retorna 200, sem evento e sem incrementar a versão. |
| BR-TASK-012 | Qualquer mutação numa tarefa arquivada (exceto restaurar) → 409 `TASK_ARCHIVED`. |
| BR-TASK-013 | A resolução de conflito é feita pelo usuário: "Manter o meu" reenvia o patch com `baseVersion` = a versão atual (sobrescrita consciente). "Descartar" adota o valor do servidor. Não há merge automático de texto. |

### 6.3 Movimentação
| ID | Regra |
|---|---|
| BR-TASK-020 | Uma tarefa tem exatamente um `columnId` (não nulo) e pertence ao quadro da coluna. A duplicação é estruturalmente impossível (uma linha por tarefa). |
| BR-TASK-021 | O move envia `toColumnId`, `beforeTaskId?`, `afterTaskId?` e `baseVersion`. Há conflito (409) **somente se o grupo `position` mudou depois de `baseVersion`**, ou seja, se alguém moveu essa tarefa nesse meio tempo. Edições de título e afins não bloqueiam o move. |
| BR-TASK-022 | A coluna de destino precisa estar ativa e no **mesmo quadro**: arquivada → 409 `COLUMN_ARCHIVED`, de outro quadro → 422 `INVALID_POSITION`. |
| BR-TASK-023 | O rank é calculado **pelo servidor**: entre `afterTaskId` e `beforeTaskId` se ainda forem adjacentes na coluna de destino. Se não forem, usa `afterTaskId` como âncora (logo abaixo), depois `beforeTaskId` (logo acima), e por fim o fim da coluna. Mudanças nos vizinhos **não** geram conflito. |
| BR-TASK-024 | Mover para a mesma coluna e a mesma posição relativa é no-op (200, sem evento). |
| BR-TASK-025 | Entrar numa coluna `done` preenche `completedAt`, e sair dela limpa o campo (BR-COL). |
| BR-TASK-026 | A gravação é condicional e atômica (`UPDATE … WHERE id=@id AND position_version <= @base AND archived_at IS NULL`). Com 0 linhas afetadas, o servidor determina o motivo (conflito, arquivada, inexistente) e responde de acordo. |

### 6.4 Arquivamento
| ID | Regra |
|---|---|
| BR-TASK-030 | Arquivar é idempotente (arquivar uma tarefa já arquivada → 200 sem evento). Arquivar **não** exige `baseVersion`: vence edições concorrentes, que recebem `TASK_ARCHIVED`. |
| BR-TASK-031 | Restaurar: volta para a coluna original se estiver ativa. Caso contrário, vai para a primeira coluna ativa do quadro (menor rank). O rank fica no fim da coluna. Se o quadro estiver arquivado, a tarefa é restaurada, mas segue oculta até o quadro ser restaurado. |

### 6.5 Comentários
| ID | Regra |
|---|---|
| BR-CMT-001 | Corpo: 1 a 5.000 caracteres, markdown sanitizado. |
| BR-CMT-002 | Menções são armazenadas como token `@[Nome](userId)`, inserido pelo autocomplete. O servidor valida que cada `userId` tem papel efetivo no projeto **no momento do post**. As inválidas viram texto simples e não notificam. Até 20 menções por comentário. Mencionar a si mesmo não notifica. |
| BR-CMT-003 | Só o autor edita, com `baseVersion` do comentário (conflito com outra aba do mesmo autor → 409). Ao editar, **só as menções novas** notificam. |
| BR-CMT-004 | Exclusão lógica: o corpo é apagado e fica o marcador com o autor e a data. O evento `CommentDeleted` é publicado. A contagem do card desconsidera comentários excluídos. |
| BR-CMT-005 | Tarefa arquivada: comentários somente leitura. |
| BR-CMT-006 | Comentários são append-only e **não** geram conflito entre autores diferentes. |

### 6.6 Atividade
| ID | Regra |
|---|---|
| BR-ACT-001 | Entradas de atividade são projeções dos eventos de domínio, gravadas **na mesma transação** do evento. Não há consumidor assíncrono, então o histórico nunca fica atrás do evento. |
| BR-ACT-002 | Tipos registrados: criada, campo alterado (título, prioridade, prazo: de → para; descrição: só o fato), movida (coluna de → para; reordenação dentro da coluna **não** é registrada), responsável ±, etiqueta ±, arquivada, restaurada, comentário adicionado ou removido. |
| BR-ACT-003 | Sem agrupamento de entradas consecutivas no MVP. |

## 7. Fluxos
- Principais: UF-05 (criar, editar, mover), UF-10 (comentar), UF-11 (buscar), UF-12 (arquivar).
- Conflitos: UF-06 (campo), UF-07 (move).

### 7.1 Edição no detalhe enquanto chegam eventos
1. Ana está com o detalhe aberto e editando a descrição (rascunho local, `baseVersion = 5`).
2. Chega `TaskUpdated(v6, campos=[priority])`. A prioridade se atualiza na tela, e o rascunho da descrição é preservado. Ao salvar com `baseVersion = 5`, **não há conflito** (o grupo `description` não mudou).
3. Se chega `TaskUpdated(v7, campos=[description])` enquanto Ana edita, o campo exibe o aviso "Bruno alterou a descrição". Ao salvar, o resultado é 409 e o diálogo de conflito, com a opção de ver as duas versões lado a lado.

## 8. Critérios de aceite

**Tarefas**
- **AC-TASK-001.1:** *Dado* um Editor, *quando* ele cria a tarefa "Configurar CI" na coluna X, *então* recebe 201 com `number` = último + 1, `key` = `SYN-{n}` e rank no fim de X, e `TaskCreated` é publicado com o `commandId` do request.
- **AC-TASK-001.2:** *Dado* um título vazio ou com mais de 200 caracteres, *quando* alguém tenta criar a tarefa, *então* recebe 422 com erro no campo `title`.
- **AC-TASK-002.1:** *Dado* 20 criações concorrentes no mesmo projeto, *quando* todas terminam, *então* os números são 1..20 sem repetição e sem lacunas.
- **AC-TASK-004.1:** *Dado* a tarefa v5, *quando* Bruno altera a prioridade (base 5) e depois Ana altera o título (base 5), *então* as duas são aceitas (v6, v7). Grupos diferentes não conflitam.
- **AC-TASK-004.2:** *Dado* a tarefa v5, *quando* Bruno altera o título (base 5 → v6) e Ana altera o título com base 5, *então* Ana recebe 409 `VERSION_CONFLICT` com `conflictingFields: ["title"]` e `current.title` igual ao de Bruno.
- **AC-TASK-004.3:** *Dado* a tarefa v5, *quando* Bruno move a tarefa (v6) e Ana edita a descrição com base 5, *então* a edição de Ana é aceita.
- **AC-TASK-004.4:** *Dado* um patch com valores idênticos aos atuais, *quando* ele é enviado, *então* recebe 200, a versão não muda e nenhum evento é publicado.
- **AC-TASK-004.5:** *Dado* uma resposta 409, *quando* a UI exibe o diálogo, *então* o valor local **não** aparece como salvo em nenhum momento, e "Manter o meu" reenvia com a versão atual e tem sucesso.
- **AC-TASK-005.1:** *Dado* que Ana e Bruno adicionam responsáveis diferentes ao mesmo tempo, *quando* ambos terminam, *então* os dois responsáveis constam e não há 409.
- **AC-TASK-005.2:** *Dado* um usuário sem papel no projeto, *quando* alguém tenta atribuí-lo, *então* recebe 422 `NOT_PROJECT_MEMBER`.
- **AC-TASK-005.3:** *Dado* Bruno responsável por 3 tarefas de P, *quando* ele é removido de P, *então* deixa de ser responsável pelas 3 e 3 eventos `TaskAssigneesChanged` com ator `system` são publicados.
- **AC-TASK-006.1:** *Dado* a tarefa T em A (v3), *quando* Ana move T para B (base 3) e Bruno move T para C (base 3) ao mesmo tempo, *então* exatamente um move é aceito, o outro recebe 409, e T existe uma única vez no banco e nos dois clientes, depois dos eventos.
- **AC-TASK-006.2:** *Dado* que T foi editada no título (v4) e não foi movida, *quando* Bruno move T com base 3, *então* o move é aceito.
- **AC-TASK-006.3:** *Dado* `afterTaskId` = X, mas X foi movida para outra coluna, *quando* T é movida, *então* o servidor aceita, usa `beforeTaskId` ou o fim da coluna, e o rank final vem no evento.
- **AC-TASK-006.4:** *Dado* uma coluna de destino arquivada, *quando* T é movida para ela, *então* recebe 409 `COLUMN_ARCHIVED` e a UI faz rollback.
- **AC-TASK-006.5:** *Dado* o foco de teclado num card, *quando* o usuário pega o card (espaço), muda de coluna (setas) e solta (espaço), *então* o move acontece com anúncios ARIA em cada etapa. Esc cancela.
- **AC-TASK-006.6:** *Dado* um viewport móvel (360 px), *quando* o usuário usa "Mover para…" no menu do card, *então* consegue escolher a coluna e a posição (topo/fim) sem drag and drop.
- **AC-TASK-010.1:** *Dado* que A arquiva T enquanto B edita T, *quando* B salva, *então* B recebe 409 `TASK_ARCHIVED`, e a UI de B informa "Tarefa arquivada por A" e oferece copiar o rascunho.
- **AC-TASK-012.1:** *Dado* T arquivada com a coluna original também arquivada, *quando* T é restaurada, *então* vai para o fim da primeira coluna ativa do quadro.
- **AC-TASK-014.1:** *Dado* A e B no quadro, *quando* A cria, edita, move ou arquiva uma tarefa, *então* B reflete cada mudança sem reload em até 1 s (no CI local).
- **AC-TASK-015.1:** *Dado* uma mutação rejeitada (4xx/5xx), *quando* a resposta chega, *então* o card volta ao estado do servidor e exibe o estado "falhou" (erro transitório, com repetir) ou o motivo (erro definitivo). Ele nunca fica com a aparência de salvo.

- **AC-TASK-003.1:** *Dado* a URL `/o/acme/p/SYN/t/42` aberta direto (deep link), *quando* o usuário tem acesso, *então* o quadro carrega com o detalhe da tarefa aberto. Sem acesso → página "não encontrado" (404).
- **AC-TASK-007.1:** *Dado* que Ana e Bruno adicionam etiquetas diferentes ao mesmo tempo, *quando* ambos terminam, *então* as duas constam, sem 409. A 11ª etiqueta na tarefa → 422 `LIMIT_REACHED`.
- **AC-TASK-008.1:** *Dado* a etiqueta "bug" ativa, *quando* alguém cria "BUG", *então* recebe 409 `LABEL_NAME_TAKEN`. Arquivar "bug" a remove das tarefas e dos filtros em todos os clientes. Restaurar a traz de volta com as associações.
- **AC-TASK-009.1:** *Dado* uma tarefa com prazo ontem (no fuso do usuário) em coluna `todo`, *quando* exibida, *então* o card mostra o prazo com o estilo "vencida" (ícone + texto, não só cor). Na coluna `done`, não mostra.
- **AC-TASK-011.1:** *Dado* 40 tarefas arquivadas, *quando* o usuário abre "Arquivadas", *então* vê uma lista paginada por cursor com busca por título, e nenhuma delas aparece no quadro.
- **AC-TASK-013.1:** *Dado* uma tarefa movida de uma coluna `todo` para uma `in_progress`, *quando* o detalhe é exibido, *então* o status mostra "Em andamento", e não existe endpoint para alterar o status diretamente.

**Comentários**
- **AC-CMT-006.1:** *Dado* A e B com a mesma tarefa aberta, *quando* A adiciona, edita e exclui um comentário, *então* B vê cada mudança sem reload, e o `commentCount` do card se atualiza para quem está só no quadro.
- **AC-CMT-001.1:** *Dado* um Editor, *quando* ele comenta, *então* recebe 201, `CommentAdded` é publicado e o `commentCount` do card aumenta em todos os clientes.
- **AC-CMT-002.1:** *Dado* um comentário com `@[Bruno](idB)` e `@[X](idDeNaoMembro)`, *quando* ele é postado, *então* só Bruno é notificado e a menção a X é renderizada como texto simples.
- **AC-CMT-003.1:** *Dado* um comentário de Ana, *quando* Bruno tenta editá-lo, *então* recebe 403.
- **AC-CMT-003.2:** *Dado* que Ana edita o comentário e adiciona `@Carla`, mantendo `@Bruno`, *quando* salva, *então* só Carla é notificada.
- **AC-CMT-004.1:** *Dado* um comentário excluído, *quando* a lista é exibida, *então* aparece o marcador "Comentário removido", sem o corpo, também via API.
- **AC-CMT-005.1:** *Dado* 120 comentários, *quando* o detalhe é aberto, *então* carrega os 30 mais recentes, e "carregar anteriores" busca as páginas seguintes por cursor, sem duplicar nem pular itens mesmo com comentários novos chegando no meio.

**Atividade**
- **AC-ACT-001.1:** *Dado* que T foi criada, movida de A para B e teve a prioridade alterada de `low` para `high`, *quando* o histórico é aberto, *então* mostra 3 entradas na ordem, com ator, momento e de → para.
- **AC-ACT-001.2:** *Dado* uma transação de move que falha, *quando* o histórico é consultado, *então* não existe entrada de atividade correspondente (gravada na mesma transação).

- **AC-ACT-002.1:** *Dado* atividades em 3 tarefas do projeto, *quando* o feed do projeto é aberto, *então* lista as entradas das 3, das mais recentes para as mais antigas, paginadas por cursor, com link para cada tarefa.
- **AC-ACT-003.1:** *Dado* que a descrição foi alterada, *quando* o histórico é exibido, *então* a entrada diz "alterou a descrição", sem conteúdo. Reordenar dentro da mesma coluna não gera entrada.
- **AC-ACT-004.1:** *Dado* o histórico aberto em B, *quando* A move a tarefa, *então* a nova entrada aparece em B sem reload. Não existe endpoint de alteração ou exclusão de atividade.

**Busca e filtros**
- **AC-SRCH-005.1:** *Dado* uma busca com `archived=true` e `sort=dueDate`, *quando* executada, *então* inclui as tarefas arquivadas (marcadas como tal) ordenadas por prazo crescente, com as sem prazo no fim.
- **AC-SRCH-001.1:** *Dado* o filtro "Responsável: eu" + "Prioridade: alta, urgente", *quando* aplicado, *então* só aparecem as tarefas atribuídas ao usuário E com prioridade alta OU urgente.
- **AC-SRCH-002.1:** *Dado* uma URL com filtros, *quando* outro membro a abre, *então* vê o quadro com os mesmos filtros aplicados.
- **AC-SRCH-003.1:** *Dado* o filtro "Prioridade: alta" ativo em B, *quando* A muda T de `low` para `high`, *então* T aparece no quadro filtrado de B sem reload.
- **AC-SRCH-004.1:** *Dado* uma tarefa com o título "Configuração de autenticação", *quando* o usuário busca "configuracao autenticacao", *então* a tarefa aparece nos resultados.
- **AC-SRCH-004.2:** *Dado* a busca "SYN-42", *quando* executada, *então* a tarefa 42 é o primeiro resultado.
- **AC-SRCH-004.3:** *Dado* um usuário sem acesso ao projeto P2, *quando* ele busca, *então* nenhum resultado de P2 é retornado (a busca é sempre restrita a um projeto autorizado).
- **AC-SRCH-006.1:** *Dado* 60 resultados, *quando* paginados de 25 em 25, *então* 3 páginas trazem 60 itens únicos.

## 9. Contratos (resumo)

| Método | Rota | Papel | Notas |
|---|---|---|---|
| POST | `/api/columns/{columnId}/tasks` | Editor | `{title, position?: "top"\|"bottom", description?, priority?, dueDate?, assigneeIds?, labelIds?}` |
| GET | `/api/tasks/{taskId}` · `/api/projects/{projectId}/tasks/by-number/{n}` | Viewer | detalhe completo + `version` + `fieldVersions` |
| PATCH | `/api/tasks/{taskId}` | Editor | `{baseVersion, title?, description?, priority?, dueDate?}` |
| POST | `/api/tasks/{taskId}/move` | Editor | `{baseVersion, toColumnId, beforeTaskId?, afterTaskId?}` |
| PUT / DELETE | `/api/tasks/{taskId}/assignees/{userId}` | Editor | idempotentes |
| PUT / DELETE | `/api/tasks/{taskId}/labels/{labelId}` | Editor | idempotentes |
| POST | `/api/tasks/{taskId}/archive` · `/restore` | Editor | idempotentes |
| GET | `/api/projects/{projectId}/tasks?q=&assignee=&label=&priority=&due=&boardId=&columnId=&archived=&sort=&cursor=&limit=` | Viewer | busca |
| GET / POST | `/api/projects/{projectId}/labels` · PATCH, POST `/archive` em `/api/labels/{id}` | Viewer / Editor | |
| GET / POST | `/api/tasks/{taskId}/comments?cursor=` | Viewer / Editor | |
| PATCH / DELETE | `/api/comments/{commentId}` | autor (DELETE: autor ou ProjectAdmin) | PATCH com `baseVersion` |
| GET | `/api/tasks/{taskId}/activity?cursor=` · `/api/projects/{projectId}/activity?cursor=` | Viewer | |

Todas as mutações: header `Idempotency-Key` obrigatório (ADR-009). Respostas de mutação incluem `{ entity, version, seq }`.

**Resposta 409 (exemplo):**
```json
{ "type": "https://syncora.dev/problems/version-conflict", "title": "Conflito de versão", "status": 409,
  "code": "VERSION_CONFLICT", "conflictingFields": ["title"],
  "current": { "id": "…", "version": 6, "title": "A", "…": "…" },
  "lastModifiedBy": { "userId": "…", "displayName": "Bruno" } }
```

**Eventos:** `TaskCreated`, `TaskUpdated` (com `changedFields`), `TaskMoved`, `TaskAssigneesChanged`, `TaskLabelsChanged`, `TaskArchived`, `TaskRestored`, `LabelCreated`, `LabelUpdated`, `LabelArchived`, `CommentAdded`, `CommentEdited`, `CommentDeleted`. Os payloads e o JSON Schema ficam em SPEC-RT (Fase C).

## 10. Cenários de falha
| Cenário | Comportamento |
|---|---|
| Rede cai depois do envio do PATCH e antes da resposta | O cliente marca a mutação como **pendente/incerta**. Ao reconectar, ou ela foi confirmada pelo eco do evento (`commandId`), ou o retry com a mesma `Idempotency-Key` retorna a resposta original. Nunca há aplicação dupla. |
| Servidor retorna 500 numa mutação | Rollback otimista, estado "falhou" com repetir (mesma chave). |
| Evento de uma tarefa chega antes da resposta HTTP da criação dela (ao próprio autor) | O cliente reconcilia pelo `commandId`: substitui o item temporário (id local) pelo definitivo, sem duplicar o card. |
| Evento chega para uma tarefa com versão menor ou igual à do cache | É ignorado (ADR-010). |
| Projeto com rank esgotado na coluna | Rebalance na transação (SPEC-BOARD §10). |
| Menção a um usuário removido entre o autocomplete e o envio | A menção vira texto simples e não notifica (BR-CMT-002). |
| Markdown malicioso (`<script>`, `javascript:`) | Sanitizado na renderização, e o texto é armazenado como recebido. Há teste de XSS. |

## 11. Autorização
Conforme SPEC-AUTH §6.3. Tarefa, comentário e etiqueta resolvem o projeto pelo banco. Responsáveis e menções só podem referenciar usuários com papel efetivo no projeto.

## 12. Estratégia de testes
| Nível | Cobertura |
|---|---|
| Unitário (domínio) | Detecção de conflito por grupo (tabela de casos), cálculo de rank e âncoras, regras de arquivar e restaurar, parser de menções, transições de `completedAt`. |
| Integração | Moves concorrentes reais (AC-TASK-006.1 com `Barrier`, 50 repetições), numeração concorrente (AC-TASK-002.1), idempotência (mesma chave → mesma resposta, payload diferente → 422), atividade na mesma transação, busca com acentos, cursor estável. |
| Hub | Eventos de tarefa e comentário chegam a N clientes do projeto e a nenhum cliente de outro projeto. |
| Frontend | Hooks de mutação otimista (sucesso, 409, 5xx, timeout), reconciliação por `commandId`, diálogo de conflito, DnD (mouse e teclado), filtros com eventos, formulário (RHF + Zod) com erros do servidor mapeados para os campos. |
| E2E | UF-05, UF-06, UF-07, UF-10, UF-11, UF-12. |

## 13. Dependências e riscos
- Depende de SPEC-BOARD (colunas, rank), SPEC-NOTIF (menções), SPEC-RT/CONC/EVT (Fases C e D).
- **Risco:** a detecção por grupo de campos (B-02) adiciona colunas e lógica. Mitigação: isolar num value object `FieldVersions` com testes de tabela. A alternativa (versão única) continua disponível, se você preferir simplicidade.
- **Anexos (G7, fora do MVP):** quando entrarem, serão um sub-recurso `attachments` com `IFileStorage` (volume local / S3-compatível), limite de 10 MB, varredura de tipo por magic bytes e download via URL assinada. A spec fica para essa fase.

## 14. Histórico
| Data | Mudança |
|---|---|
| 2026-12-15 | Criação (Fase B). Decisão B-02 (conflito por grupo de campos) proposta. |
