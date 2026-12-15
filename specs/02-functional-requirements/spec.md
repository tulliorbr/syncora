# SPEC-FR: Requisitos Funcionais (catálogo, convenções transversais e tempo real)

| Campo | Valor |
|---|---|
| ID | SPEC-FR |
| Status | Em revisão |
| Depende de | todas as specs de área |
| Última atualização | 2026-12-15 |

## 1. Objetivo
1. Consolidar **todos os FRs** do produto num catálogo único com link para a spec de origem (§5).
2. Definir os **requisitos transversais** (FR-X) válidos para qualquer endpoint ou tela (§3).
3. Definir os **requisitos funcionais de tempo real** (FR-RT), que a Fase C detalha como protocolo em SPEC-RT e a Fase D como entrega e concorrência em SPEC-EVT e SPEC-CONC (§4).

## 2. Escopo
Os FRs de área vivem nas próprias specs. Esta spec só os referencia, para evitar duplicação e divergência.

## 3. Requisitos transversais (FR-X)

| ID | Requisito |
|---|---|
| FR-X-001 | Erros de API no formato **RFC 9457 Problem Details** (`application/problem+json`), com a extensão `code` (estável, `UPPER_SNAKE`), `traceId` e, em validação, `errors: { campo: [mensagens] }`. |
| FR-X-002 | Toda mutação aceita o header `Idempotency-Key` (UUID), **obrigatório** nos endpoints de domínio. Mesma chave + mesmo payload → a resposta original. Mesma chave + payload diferente → 422 `IDEMPOTENCY_KEY_REUSED`. Validade de 24h. |
| FR-X-003 | Listas paginadas por **cursor opaco** (`?cursor=&limit=`, 25 por padrão, 100 no máximo), com resposta `{ items, nextCursor }`. Sem paginação por offset. |
| FR-X-004 | O cliente repete uma mutação que falhou por erro transitório (rede, 5xx, 429 com `Retry-After`) **com a mesma `Idempotency-Key`**. Erros 4xx definitivos não são repetidos automaticamente. |
| FR-X-005 | Datas e horas em UTC, ISO 8601 com milissegundos (`2026-12-15T18:51:00.123Z`). Datas sem hora em `YYYY-MM-DD`. A UI exibe no fuso do navegador. |
| FR-X-006 | Identificadores públicos são UUID v7 (ordenáveis no tempo). Números sequenciais só para a chave legível da tarefa (`SYN-42`). |
| FR-X-007 | Interface em **pt-BR**, com textos centralizados (preparados para i18n, sem outras línguas no MVP). |
| FR-X-008 | Toda tela de dados tem estados de **carregando** (skeleton), **vazio** (com ação sugerida), **erro** (com repetir) e **somente leitura** quando aplicável. |
| FR-X-009 | Mutações retornam `{ ...entidade, version, seq }`. O `seq` é o do evento gerado ou o atual, se não houve mudança. |
| FR-X-010 | Respostas de leitura de entidade versionada incluem `ETag: "v{version}"`. |
| FR-X-011 | Toda requisição carrega ou recebe um correlation ID (W3C `traceparent`), devolvido no Problem Details (`traceId`). |

## 4. Requisitos funcionais de tempo real (FR-RT)

| ID | Requisito | Prior. |
|---|---|---|
| FR-RT-001 | Depois do login, o cliente mantém **uma conexão de tempo real por aba**, autenticada pela sessão. | MVP |
| FR-RT-002 | Ao abrir um projeto, a conexão entra no canal do projeto **somente após autorização no servidor**. Ao sair do projeto, sai do canal. | MVP |
| FR-RT-003 | O cliente recebe todos os eventos de domínio do projeto (catálogo em SPEC-RT) e os aplica **em ordem de `seq`**. | MVP |
| FR-RT-004 | O cliente reconhece o eco das **próprias** mutações (`commandId`) e as confirma (pendente → sincronizado) sem aplicá-las duas vezes. | MVP |
| FR-RT-005 | Indicador de conexão sempre visível, com os estados **Conectado**, **Reconectando…** (com tentativa N), **Sincronizando…** (durante a recuperação) e **Desconectado** (com "Tentar agora"). O estado é anunciado a leitores de tela. | MVP |
| FR-RT-006 | Reconexão **automática** com backoff exponencial e jitter (0, 2, 5, 10, 30 s, depois a cada 30 s por até 5 min). Também reconecta ao voltar online (`online`) e ao voltar a aba para o primeiro plano (`visibilitychange`). | MVP |
| FR-RT-007 | Eventos sobre uma entidade em edição local **não** apagam o rascunho. A UI sinaliza "X alterou este campo" (ver BR-TASK-010). | MVP |
| FR-RT-008 | Depois de reconectar, o cliente **recupera os eventos perdidos** desde o último `seq` aplicado. Se o ponto estiver fora da retenção, recarrega o snapshot. Em nenhum caso fica um estado divergente sem aviso. | MVP |
| FR-RT-009 | Com a conexão ativa, uma **lacuna de `seq`** (evento N+2 chega antes do N+1) é bufferizada por até 2 s. Se a lacuna persistir, o cliente busca os eventos faltantes. | MVP |
| FR-RT-010 | Eventos **duplicados** (mesmo `seq`/`eventId`) e **obsoletos** (`resource.version` menor ou igual ao cacheado) são ignorados sem efeito visível. | MVP |
| FR-RT-011 | Revogação de acesso: o servidor retira as conexões do usuário do canal e envia `AccessRevoked`. O cliente limpa os dados do projeto do cache e redireciona (UF-09). | MVP |
| FR-RT-012 | **Isolamento:** um cliente nunca recebe eventos, presença ou notificações de projetos ou orgs aos quais não tem acesso. | MVP |
| FR-RT-013 | Com o tempo real desconectado mas o HTTP funcionando, mutações continuam sendo enviadas normalmente. Com o HTTP falhando, a mutação vai para **falhou** (com repetir). **Não há fila offline persistente** (P2/escopo). | MVP |
| FR-RT-014 | Abas da mesma sessão são independentes (cada uma com conexão, recuperação e estado otimista próprios) e convergem pelos eventos. | MVP |
| FR-RT-015 | O canal pessoal do usuário (notificações e controle) funciona em qualquer tela, independentemente do projeto aberto. | MVP |
| FR-RT-016 | Antes de sair (fechar a aba) com mutações **pendentes ou falhas**, o navegador mostra o aviso padrão de "alterações não salvas". | MVP |

### 4.1 Critérios de aceite (tempo real)
- **AC-RT-002.1:** *Dado* que A abre o projeto P, *quando* o join é concluído, *então* A recebe `currentSeq` e passa a receber eventos de P. Sem acesso, o join falha e nada de P é recebido (ver AC-AUTH-011.2).
- **AC-RT-003.1:** *Dado* 100 mutações rápidas de A em P, *quando* B as recebe, *então* B as aplica na ordem `seq` 1..100 e o estado final de B é igual ao snapshot do servidor.
- **AC-RT-001.1:** *Dado* um usuário logado com 1 aba, *quando* o app carrega, *então* existe exatamente 1 conexão de hub para essa aba (navegar entre telas não abre outra). Sem sessão, nenhuma conexão é tentada.
- **AC-RT-007.1:** *Dado* que A edita o título (rascunho "X") e chega `TaskUpdated` alterando o título para "Y", *quando* a UI processa o evento, *então* o campo mantém "X", mostra o aviso "B alterou este campo" e o valor do servidor fica acessível (ver as duas versões).
- **AC-RT-011.1:** ver AC-AUTH-020.1. Além disso, depois do `AccessRevoked` o cache do TanStack Query não contém mais dados do projeto.
- **AC-RT-014.1:** *Dado* o mesmo usuário com 2 abas no quadro, *quando* move uma tarefa na aba 1, *então* a aba 2 recebe o evento e reflete o move. Cada aba tem `connectionId` e `lastAppliedSeq` próprios.
- **AC-RT-015.1:** *Dado* um usuário na tela de configurações de perfil (sem nenhum projeto aberto), *quando* é mencionado, *então* recebe a notificação em tempo real.
- **AC-RT-004.1:** *Dado* que A cria uma tarefa, *quando* chegam a resposta HTTP e o evento de eco (em qualquer ordem), *então* A vê exatamente 1 card, em estado sincronizado.
- **AC-RT-005.1:** *Dado* que a rede de B cai, *quando* o transporte detecta a queda, *então* o indicador mostra "Reconectando…" em até 5 s (com `aria-live`).
- **AC-RT-006.1:** *Dado* que o servidor fica indisponível por 20 s, *quando* ele volta, *então* o cliente reconecta sozinho, sem ação do usuário, na próxima tentativa.
- **AC-RT-008.1:** *Dado* B desconectado enquanto A gera 10 eventos, *quando* B reconecta, *então* B recupera exatamente os 10 eventos (por `afterSeq`) e o quadro de B fica igual ao de A.
- **AC-RT-008.2:** *Dado* B desconectado além da retenção do log (simulada no teste com retenção curta), *quando* reconecta, *então* recebe 410 na recuperação, recarrega o snapshot e converge.
- **AC-RT-008.3:** *Dado* que eventos chegam ao vivo **durante** a recuperação, *quando* a recuperação termina, *então* nenhum evento é aplicado duas vezes nem perdido.
- **AC-RT-009.1:** *Dado* que o cliente recebe `seq` 11 e depois 13 (o 12 foi descartado no teste), *quando* passam 2 s sem o 12, *então* o cliente busca `afterSeq=11` e aplica 12 e 13 na ordem.
- **AC-RT-010.1:** *Dado* o mesmo evento entregue 2 vezes, *quando* processado, *então* o estado e a UI não mudam na segunda vez (sem animação, toast nem contador duplicado).
- **AC-RT-012.1:** *Dado* A em P1 e B em P2 (mesma org) e C em P3 (outra org), *quando* cada um gera eventos, *então* nenhum recebe eventos, presença ou notificações dos outros projetos (teste de hub com asserção de "nenhuma mensagem").
- **AC-RT-013.1:** *Dado* WebSocket bloqueado e HTTP disponível, *quando* A edita uma tarefa, *então* a edição é salva (200) e a UI mostra sincronizado após a confirmação HTTP. O indicador continua "Reconectando…".
- **AC-RT-016.1:** *Dado* uma mutação em estado "falhou", *quando* o usuário tenta fechar a aba, *então* o navegador exibe o aviso de saída.

## 5. Catálogo consolidado de FRs

> Gerado a partir das specs de área. A partir da Fase F, um script regenera esta seção e o CI verifica que ela está atualizada.

<!-- CATALOG:START -->
| ID | Requisito | Prior. | Spec |
|---|---|---|---|
| FR-X-001 | Erros de API no formato **RFC 9457 Problem Details** (`application/problem+json`), com a extensão `code` (e… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-X-002 | Toda mutação aceita o header `Idempotency-Key` (UUID), **obrigatório** nos endpoints de domínio. Mesma chav… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-X-003 | Listas paginadas por **cursor opaco** (`?cursor=&limit=`, 25 por padrão, 100 no máximo), com resposta `{ it… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-X-004 | O cliente repete uma mutação que falhou por erro transitório (rede, 5xx, 429 com `Retry-After`) **com a mes… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-X-005 | Datas e horas em UTC, ISO 8601 com milissegundos (`2026-12-15T18:51:00.123Z`). Datas sem hora em `YYYY-MM-D… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-X-006 | Identificadores públicos são UUID v7 (ordenáveis no tempo). Números sequenciais só para a chave legível da … | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-X-007 | Interface em **pt-BR**, com textos centralizados (preparados para i18n, sem outras línguas no MVP). | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-X-008 | Toda tela de dados tem estados de **carregando** (skeleton), **vazio** (com ação sugerida), **erro** (com r… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-X-009 | Mutações retornam `{ ...entidade, version, seq }`. O `seq` é o do evento gerado ou o atual, se não houve mu… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-X-010 | Respostas de leitura de entidade versionada incluem `ETag: "v{version}"`. | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-X-011 | Toda requisição carrega ou recebe um correlation ID (W3C `traceparent`), devolvido no Problem Details (`tra… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-AUTH-001 | O visitante se cadastra com nome de exibição, e-mail e senha. \\| MVP \\| [SPEC-AUTH](../06-authentication-an… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-AUTH-002 | Após o cadastro, a sessão é iniciada automaticamente. \\| MVP \\| [SPEC-AUTH](../06-authentication-and-author… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-AUTH-003 | A senha é validada pela política BR-AUTH-003, com feedback inline. \\| MVP \\| [SPEC-AUTH](../06-authenticati… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-AUTH-004 | O usuário faz login com e-mail e senha, com a opção "manter conectado". \\| MVP \\| [SPEC-AUTH](../06-authent… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-AUTH-005 | O logout encerra a sessão e as conexões de tempo real daquela sessão. \\| MVP \\| [SPEC-AUTH](../06-authentic… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-AUTH-006 | A sessão expira conforme BR-AUTH-006. Após a expiração, HTTP retorna 401 e o hub encerra a conexão. \\| MVP … | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-AUTH-007 | `GET /api/me` retorna o perfil, as organizações e os papéis do usuário. \\| MVP \\| [SPEC-AUTH](../06-authent… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-AUTH-008 | O usuário edita o nome de exibição. O avatar é gerado (iniciais + cor determinística). \\| MVP \\| [SPEC-AUTH… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-AUTH-009 | O usuário troca a senha informando a atual. As outras sessões são invalidadas. \\| MVP \\| [SPEC-AUTH](../06-… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-AUTH-010 | Todo endpoint de domínio exige autenticação e autoriza pelo papel efetivo (§6.2). \\| MVP \\| [SPEC-AUTH](../… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-AUTH-011 | O hub exige autenticação, e cada entrada em grupo é autorizada consultando o banco (SPEC-RT). \\| MVP \\| [SP… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-AUTH-012 | Mutações HTTP exigem proteção CSRF (token antiforgery + SameSite). \\| MVP \\| [SPEC-AUTH](../06-authenticati… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-ORG-001 | O usuário cria uma organização (nome) e vira `Owner`. \\| MVP \\| [SPEC-ORG](../07-organizations-and-projects… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-ORG-002 | Admin/Owner renomeia a org. \\| MVP \\| [SPEC-ORG](../07-organizations-and-projects/spec.md) \| MVP \| [SPEC-FR… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-ORG-003 | O usuário lista as próprias orgs e troca a org ativa. A última usada é lembrada. \\| MVP \\| [SPEC-ORG](../07… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-ORG-004 | Membros da org são listados (nome, e-mail, papel, data de entrada), com paginação. \\| MVP \\| [SPEC-ORG](../… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-ORG-005 | Admin/Owner altera o papel de um membro e remove membros (respeitando BR-AUTH-013 e a matriz). \\| MVP \\| [S… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-ORG-006 | Admin/Owner convida por e-mail para a org com um papel e, opcionalmente, para 1..N projetos com papel de pr… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-ORG-007 | O convite gera um link com token de uso único, válido por 7 dias. No MVP o link é exibido para cópia e regi… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-ORG-008 | Convites pendentes são listados, reenviados (gera um token novo e invalida o anterior) e revogados. \\| MVP … | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-ORG-009 | O convidado aceita o convite (com cadastro ou com a conta existente do mesmo e-mail). \\| MVP \\| [SPEC-ORG](… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-ORG-010 | Ao aceitar, as filiações de org e de projeto são criadas de forma atômica. \\| MVP \\| [SPEC-ORG](../07-organ… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-ORG-011 | O membro sai da org voluntariamente (exceto o último Owner). \\| MVP \\| [SPEC-ORG](../07-organizations-and-p… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-ORG-012 | A remoção de um membro da org remove também todas as filiações dele aos projetos da org. \\| MVP \\| [SPEC-OR… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PROJ-001 | Um membro da org cria um projeto (nome, chave, descrição opcional) e vira ProjectAdmin. \\| MVP \\| [SPEC-ORG… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PROJ-002 | Ao criar um projeto, o sistema cria o quadro padrão (BR-BOARD-001). \\| MVP \\| [SPEC-ORG](../07-organization… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PROJ-003 | A chave do projeto é sugerida a partir do nome e pode ser editada até a criação da primeira tarefa. \\| MVP … | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PROJ-004 | ProjectAdmin edita o nome e a descrição. \\| MVP \\| [SPEC-ORG](../07-organizations-and-projects/spec.md) \| M… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PROJ-005 | ProjectAdmin arquiva e restaura o projeto. Arquivado = somente leitura e oculto da lista padrão. \\| MVP \\| … | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PROJ-006 | O dashboard lista os projetos visíveis ao usuário (ativos por padrão, com filtro "arquivados"), com contado… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PROJ-007 | ProjectAdmin adiciona membros **da org** ao projeto com um papel. \\| MVP \\| [SPEC-ORG](../07-organizations-… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PROJ-008 | ProjectAdmin convida um e-mail de fora da org para o projeto, o que gera um convite de org `Member` + proje… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PROJ-009 | ProjectAdmin altera o papel de um membro do projeto. \\| MVP \\| [SPEC-ORG](../07-organizations-and-projects/… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PROJ-010 | ProjectAdmin remove um membro do projeto, com revogação imediata (BR-AUTH-020). \\| MVP \\| [SPEC-ORG](../07-… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PROJ-011 | Um membro do projeto sai do projeto voluntariamente. \\| MVP \\| [SPEC-ORG](../07-organizations-and-projects/… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PROJ-012 | Mudanças de membros publicam `MemberJoinedProject`, `MemberLeftProject` e `MemberRoleChanged` em tempo real… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-BOARD-001 | Todo projeto novo nasce com um quadro padrão (BR-BOARD-001). \\| MVP \\| [SPEC-BOARD](../08-boards-and-column… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-BOARD-002 | ProjectAdmin cria quadros adicionais no projeto. Cada quadro novo nasce com as colunas padrão. \\| MVP \\| [S… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-BOARD-003 | ProjectAdmin renomeia um quadro. \\| MVP \\| [SPEC-BOARD](../08-boards-and-columns/spec.md) \| MVP \| [SPEC-FR]… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-BOARD-004 | ProjectAdmin arquiva e restaura um quadro (o último quadro ativo não pode ser arquivado). \\| MVP \\| [SPEC-B… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-BOARD-005 | Os membros listam os quadros do projeto e alternam entre eles. A URL identifica o quadro. \\| MVP \\| [SPEC-B… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-BOARD-006 | `GET` do quadro retorna um **snapshot consistente**: quadro, colunas ativas, tarefas ativas (resumo do card… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-COL-001 | ProjectAdmin cria uma coluna (nome, categoria e posição; por padrão, no fim). \\| MVP \\| [SPEC-BOARD](../08-… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-COL-002 | ProjectAdmin renomeia uma coluna e muda a categoria dela. \\| MVP \\| [SPEC-BOARD](../08-boards-and-columns/s… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-COL-003 | ProjectAdmin reordena colunas com drag and drop **ou** teclado / menu "Mover para a esquerda/direita". \\| M… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-COL-004 | ProjectAdmin define um limite WIP opcional. Acima do limite, a coluna mostra um alerta visual (não bloqueia… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-COL-005 | Coluna de categoria `done` marca `completedAt` nas tarefas que entram nela e limpa o campo nas que saem. \\|… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-COL-006 | ProjectAdmin arquiva uma coluna **sem tarefas ativas**. Uma coluna com tarefas exige mover ou arquivar as t… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-COL-007 | ProjectAdmin restaura uma coluna arquivada (ela volta no fim do quadro). \\| MVP \\| [SPEC-BOARD](../08-board… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-COL-008 | Todas as mudanças de quadro e coluna são publicadas em tempo real aos membros do projeto. \\| MVP \\| [SPEC-B… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-TASK-001 | O Editor cria uma tarefa numa coluna informando só o título (criação inline no fim da coluna, ou no topo pe… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-TASK-002 | A tarefa recebe um número sequencial do projeto e a chave `CHAVE-N`. \\| MVP \\| [SPEC-TASK](../09-tasks-and-… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-TASK-003 | O detalhe da tarefa abre num painel com URL própria (`/o/{org}/p/{KEY}/t/{n}`) e é acessível por deep link.… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-TASK-004 | O Editor edita título, descrição, prioridade e prazo. A edição é **parcial** (só os campos enviados) e cond… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-TASK-005 | O Editor adiciona e remove responsáveis (membros do projeto). \\| MVP \\| [SPEC-TASK](../09-tasks-and-comment… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-TASK-006 | O Editor move a tarefa entre colunas do mesmo quadro e reordena dentro da coluna, com **drag and drop, tecl… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-TASK-007 | O Editor adiciona e remove etiquetas da tarefa. \\| MVP \\| [SPEC-TASK](../09-tasks-and-comments/spec.md) \| M… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-TASK-008 | O Editor cria, renomeia, recolore e arquiva etiquetas do projeto. \\| MVP \\| [SPEC-TASK](../09-tasks-and-com… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-TASK-009 | O card e o detalhe mostram as datas de criação, atualização e conclusão, além do prazo. O prazo vencido apa… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-TASK-010 | O Editor arquiva uma tarefa. Ela sai do quadro de todos em tempo real. \\| MVP \\| [SPEC-TASK](../09-tasks-an… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-TASK-011 | A visão "Arquivadas" lista as tarefas arquivadas do projeto (paginada, com busca). \\| MVP \\| [SPEC-TASK](..… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-TASK-012 | O Editor restaura uma tarefa arquivada (BR-TASK-031). \\| MVP \\| [SPEC-TASK](../09-tasks-and-comments/spec.m… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-TASK-013 | O status exibido é derivado da categoria da coluna (`A fazer`, `Em andamento`, `Concluído`). \\| MVP \\| [SPE… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-TASK-014 | Toda mutação de tarefa é publicada em tempo real e reflete no card e no detalhe abertos de outros usuários.… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-TASK-015 | A UI mostra o estado de sincronização por item: pendente, falhou (com repetir), conflito (com resolver). \\|… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-CMT-001 | O Editor adiciona um comentário em markdown a uma tarefa. \\| MVP \\| [SPEC-TASK](../09-tasks-and-comments/sp… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-CMT-002 | O editor de comentário oferece autocomplete de `@` com os membros do projeto. As menções válidas geram noti… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-CMT-003 | O autor edita o próprio comentário. O comentário exibe "(editado)". \\| MVP \\| [SPEC-TASK](../09-tasks-and-c… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-CMT-004 | O autor exclui o próprio comentário, e o ProjectAdmin exclui qualquer um. Fica o marcador "Comentário remov… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-CMT-005 | Os comentários são listados em ordem cronológica, com paginação por cursor ("carregar anteriores"). \\| MVP … | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-CMT-006 | Comentários novos, editados e excluídos aparecem em tempo real para quem tem a tarefa aberta, e o contador … | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-ACT-001 | O detalhe da tarefa mostra o histórico de atividades (cronológico, paginado), intercalável com os comentári… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-ACT-002 | O projeto tem um feed de atividade recente (paginado). \\| MVP \\| [SPEC-TASK](../09-tasks-and-comments/spec.… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-ACT-003 | Cada entrada registra o ator, o momento, a ação e, para campos curtos, o valor anterior → o novo. Na descri… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-ACT-004 | O histórico é imutável e atualizado em tempo real. \\| MVP \\| [SPEC-TASK](../09-tasks-and-comments/spec.md) … | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-SRCH-001 | O quadro tem filtros **locais** (sobre o snapshot): texto (título/chave), responsável (eu, sem responsável,… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-SRCH-002 | Os filtros ficam refletidos na URL (link compartilhável) e combinam com E entre tipos e OU dentro do mesmo … | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-SRCH-003 | Eventos recebidos são aplicados também sob filtro: tarefas passam a aparecer ou somem conforme passam a cas… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-SRCH-004 | A busca do projeto (servidor) usa texto completo em título, descrição e chave, insensível a acentos e caixa… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-SRCH-005 | A busca aceita os mesmos filtros do quadro, mais quadro, coluna e "incluir arquivadas", e as ordenações rel… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-SRCH-006 | Resultados paginados por cursor (25 por padrão, 100 no máximo). \\| MVP \\| [SPEC-TASK](../09-tasks-and-comme… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-RT-001 | Depois do login, o cliente mantém **uma conexão de tempo real por aba**, autenticada pela sessão. | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-RT-002 | Ao abrir um projeto, a conexão entra no canal do projeto **somente após autorização no servidor**. Ao sair … | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-RT-003 | O cliente recebe todos os eventos de domínio do projeto (catálogo em SPEC-RT) e os aplica **em ordem de `se… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-RT-004 | O cliente reconhece o eco das **próprias** mutações (`commandId`) e as confirma (pendente → sincronizado) s… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-RT-005 | Indicador de conexão sempre visível, com os estados **Conectado**, **Reconectando…** (com tentativa N), **S… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-RT-006 | Reconexão **automática** com backoff exponencial e jitter (0, 2, 5, 10, 30 s, depois a cada 30 s por até 5 … | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-RT-007 | Eventos sobre uma entidade em edição local **não** apagam o rascunho. A UI sinaliza "X alterou este campo" … | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-RT-008 | Depois de reconectar, o cliente **recupera os eventos perdidos** desde o último `seq` aplicado. Se o ponto … | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-RT-009 | Com a conexão ativa, uma **lacuna de `seq`** (evento N+2 chega antes do N+1) é bufferizada por até 2 s. Se … | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-RT-010 | Eventos **duplicados** (mesmo `seq`/`eventId`) e **obsoletos** (`resource.version` menor ou igual ao cachea… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-RT-011 | Revogação de acesso: o servidor retira as conexões do usuário do canal e envia `AccessRevoked`. O cliente l… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-RT-012 | **Isolamento:** um cliente nunca recebe eventos, presença ou notificações de projetos ou orgs aos quais não… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-RT-013 | Com o tempo real desconectado mas o HTTP funcionando, mutações continuam sendo enviadas normalmente. Com o … | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-RT-014 | Abas da mesma sessão são independentes (cada uma com conexão, recuperação e estado otimista próprios) e con… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-RT-015 | O canal pessoal do usuário (notificações e controle) funciona em qualquer tela, independentemente do projet… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-RT-016 | Antes de sair (fechar a aba) com mutações **pendentes ou falhas**, o navegador mostra o aviso padrão de "al… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PRES-001 | O cabeçalho do projeto mostra os avatares dos membros conectados ao projeto (no máximo 5 + "+N", com a list… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PRES-002 | O quadro mostra quem está **vendo aquele quadro**. \\| MVP \\| [SPEC-PRES](../11-presence/spec.md) \| MVP \| [S… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PRES-003 | O detalhe da tarefa mostra quem está com **aquela tarefa aberta**. \\| MVP \\| [SPEC-PRES](../11-presence/spe… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PRES-004 | Um usuário com várias abas ou dispositivos aparece uma única vez. Ele sai da presença só quando a última co… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PRES-005 | A presença expira com o disconnect (após o período de carência BR-PRES-003) ou sem heartbeat dentro do TTL.… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PRES-006 | Ao entrar (ou reentrar) no projeto, o cliente recebe o snapshot completo da presença, e depois apenas os de… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PRES-007 | O próprio usuário aparece na lista ("Você"). \\| MVP \\| [SPEC-PRES](../11-presence/spec.md) \| MVP \| [SPEC-FR… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-PRES-008 | A presença é removida imediatamente quando o acesso é revogado. \\| MVP \\| [SPEC-PRES](../11-presence/spec.m… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-NOTIF-001 | O sistema gera notificações dos tipos da §6.1 a partir de eventos de domínio. \\| MVP \\| [SPEC-NOTIF](../14-… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-NOTIF-002 | A notificação é entregue em tempo real ao destinatário, em qualquer página do app e em todas as abas dele. … | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-NOTIF-003 | O sino no cabeçalho mostra o contador de não lidas (até "99+"). \\| MVP \\| [SPEC-NOTIF](../14-notifications/… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-NOTIF-004 | A central lista as notificações (as mais recentes primeiro, paginadas, com filtro "não lidas"). \\| MVP \\| [… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-NOTIF-005 | Ao clicar numa notificação, ela é marcada como lida e o usuário vai até a origem (tarefa ou comentário). \\|… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-NOTIF-006 | O usuário marca uma notificação ou todas como lidas. A leitura sincroniza entre as abas dele em tempo real.… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-NOTIF-007 | Uma notificação nova mostra um toast discreto (não modal, com `aria-live="polite"`) que some sozinho. \\| MV… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |
| FR-NOTIF-008 | Depois de uma reconexão, o contador e a lista são reconciliados com o servidor (sem depender dos eventos pe… | MVP | [SPEC-FR](../02-functional-requirements/spec.md) |

**Total:** 124 FRs.
<!-- CATALOG:END -->

## 6. Histórico
| Data | Mudança |
|---|---|
| 2026-12-15 | Criação (Fase B) |
