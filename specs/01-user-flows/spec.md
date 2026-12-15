# SPEC-FLOW: Fluxos de Usuário

| Campo | Valor |
|---|---|
| ID | SPEC-FLOW |
| Status | Em revisão |
| Depende de | SPEC-PRD |
| Última atualização | 2026-12-15 |

Cada fluxo referencia os requisitos que exercita. Os fluxos marcados como **E2E** viram cenários Playwright obrigatórios (SPEC-TEST).

---

### UF-01: Cadastro e onboarding (E2E)
1. O visitante acessa `/signup` e informa nome, e-mail e senha.
2. A conta é criada e a sessão é iniciada (cookie).
3. Sem convite pendente, o usuário vai para **"Criar sua organização"** (nome). Ele vira `Owner`.
4. Vai para o dashboard vazio da org, com a chamada "Criar primeiro projeto".

**Alternativos:** e-mail já cadastrado → "e-mail já cadastrado" (risco aceito, BR-AUTH-002). Senha fraca → erro de validação inline. Usuário chegou por link de convite → UF-03.
**Requisitos:** FR-AUTH-001..003, FR-ORG-001.

### UF-02: Login, logout e sessão expirada
1. Login com e-mail e senha leva ao dashboard da última org usada.
2. Logout encerra a sessão e **fecha a conexão SignalR**.
3. Sessão expirada: a próxima chamada HTTP retorna 401 e o usuário vai para o login com `returnUrl`. A conexão em tempo real é encerrada pelo servidor.

**Alternativos:** 5 falhas seguidas → bloqueio temporário (BR-AUTH-004).
**Requisitos:** FR-AUTH-004..007.

### UF-03: Convite para organização e projeto (E2E)
1. Ana (Admin) convida `bruno@x.com` para a org como `Member` e, opcionalmente, para o projeto `SYN` como `Editor`.
2. O sistema gera um link de convite (no MVP: copiável e registrado no mailbox de dev).
3. Bruno abre o link:
   - **Não tem conta** → cadastro com e-mail pré-preenchido e travado → aceite automático.
   - **Tem conta e está logado com o mesmo e-mail** → tela "Aceitar convite".
   - **Logado com outro e-mail** → erro "Este convite é para outro e-mail" e opção de trocar de conta.
4. Após o aceite, Bruno vê o projeto. Quem está no projeto vê `MemberJoinedProject` em tempo real.

**Alternativos:** convite expirado ou revogado → mensagem e pedido de novo convite. Convite já aceito → redireciona para a org.
**Requisitos:** FR-ORG-006..011, FR-PROJ-007..009.

### UF-04: Criar projeto e quadro
1. Ana cria o projeto "Syncora", com chave `SYN` sugerida automaticamente e editável.
2. O sistema cria o quadro padrão com as colunas **A fazer** (todo), **Em andamento** (in_progress) e **Concluído** (done).
3. Ana chega ao quadro.

**Requisitos:** FR-PROJ-001..003, FR-BOARD-001, BR-BOARD-001.

### UF-05: Colaboração básica em tempo real (E2E obrigatório)
1. Ana e Bruno abrem o mesmo quadro em sessões independentes.
2. Os dois veem o avatar um do outro em "online" e "vendo este quadro".
3. Ana cria a tarefa "Configurar CI": ela aparece para Ana na hora (pendente → sincronizado) e para Bruno sem reload.
4. Bruno abre a tarefa e muda a prioridade para Alta. Ana vê a mudança no card.
5. Bruno arrasta a tarefa para "Em andamento". Ana vê o card mudar de coluna.
6. O estado final é idêntico nas duas sessões, e também após reload.

**Requisitos:** FR-TASK-001/004/006, FR-RT-001..004, FR-PRES-001..003.

### UF-06: Conflito de edição de campo (E2E obrigatório)
1. Ana e Bruno abrem o detalhe da mesma tarefa (versão 5).
2. Bruno salva o título "A" → versão 6. Ana recebe o evento.
   - Se Ana **não** estava editando o título, a tela dela é atualizada.
   - Se Ana **estava** editando o título, o campo mostra o aviso "Bruno alterou este campo" e o rascunho dela é preservado.
3. Ana salva o título "B" com `If-Match: 5` → **409**.
4. A UI mostra o diálogo de conflito: valor atual ("A", de Bruno) × o seu ("B"), com as ações **Manter o meu** (reenvia com versão 6) ou **Descartar o meu**.
5. Em nenhum momento a UI mostra "B" como salvo antes da confirmação.

**Requisitos:** FR-TASK-004, FR-RT-007, BR-TASK-010, AC-TASK-004.*.

### UF-07: Movimentação concorrente (E2E obrigatório)
1. A tarefa T está em "A fazer" (versão 3) nas duas sessões.
2. Ana arrasta T para "Em andamento" e, ao mesmo tempo, Bruno arrasta T para "Concluído".
3. O servidor aceita a primeira gravação (ex.: a de Ana) e rejeita a de Bruno com 409.
4. Bruno vê o card voltar e ir para a posição real ("Em andamento"), com o aviso "Ana moveu esta tarefa antes. Sua alteração não foi aplicada." e a ação **Mover mesmo assim**.
5. T aparece **uma única vez** nas duas sessões e no banco.

**Requisitos:** FR-TASK-006, BR-TASK-020..023.

### UF-08: Queda de conexão e recuperação (E2E obrigatório)
1. Bruno perde a rede. Em até ~5s o indicador mostra "Reconectando…".
2. Enquanto isso, Ana cria duas tarefas e move uma terceira.
3. Bruno tenta editar uma tarefa offline: a mutação fica **pendente**, e se a reconexão não acontecer a tempo vai para **falhou**, com a ação "Tentar novamente".
4. A rede volta: reconexão automática, recuperação dos eventos perdidos e quadro idêntico ao de Ana. O indicador volta para "Conectado".
5. A mutação que falhou, ao ser repetida, usa a mesma `Idempotency-Key`. Se ela já tinha chegado ao servidor antes da queda, não é aplicada de novo.

**Requisitos:** FR-RT-005..010, FR-X-004.

### UF-09: Acesso revogado em tempo real
1. Bruno está com o quadro aberto e Ana o remove do projeto.
2. A conexão de Bruno sai do grupo do projeto. Ele vê a mensagem "Seu acesso a este projeto foi removido" e vai para o dashboard.
3. Bruno não recebe mais nenhum evento do projeto. Chamadas HTTP ao projeto retornam 404.

**Requisitos:** FR-PROJ-010, FR-RT-011, BR-AUTH-020.

### UF-10: Comentário com menção e notificação (E2E)
1. Ana comenta na tarefa: "@Bruno pode revisar?".
2. Quem está com a tarefa aberta vê o comentário aparecer.
3. Bruno, em qualquer tela, recebe a notificação (o contador do sino aumenta e aparece um toast discreto).
4. Ao clicar na notificação, Bruno abre a tarefa na posição do comentário e a notificação fica marcada como lida.

**Requisitos:** FR-CMT-001..004, FR-NOTIF-001..006.

### UF-11: Buscar e filtrar
1. No quadro, Bruno filtra por "Responsável: eu" e "Prioridade: Alta". O quadro mostra só as tarefas correspondentes, e os eventos continuam atualizando a visão filtrada.
2. Na busca do projeto, Bruno digita "deploy" e recebe uma lista paginada de tarefas (incluindo arquivadas, se marcar a opção).

**Requisitos:** FR-SRCH-001..006.

### UF-12: Arquivar e restaurar
1. Ana arquiva uma tarefa: ela some do quadro de todos em tempo real.
2. Em "Arquivadas", Ana restaura a tarefa, que volta à coluna original (ou à primeira coluna ativa, se a original estiver arquivada).

**Requisitos:** FR-TASK-010..012, FR-COL-006, FR-PROJ-004..005.

### UF-13: Visualizador (Viewer)
1. Carla (Viewer) abre o quadro e vê tudo em tempo real, inclusive a presença.
2. Os controles de edição, o arrastar e o "Nova tarefa" ficam ocultos ou desabilitados. Uma chamada direta à API retorna 403.

**Requisitos:** FR-AUTH-010, matriz de permissões em SPEC-AUTH.

## Histórico
| Data | Mudança |
|---|---|
| 2026-12-15 | Criação (Fase B) |
