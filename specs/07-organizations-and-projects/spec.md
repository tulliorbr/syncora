# SPEC-ORG: Organizações, Membros, Convites e Projetos

| Campo | Valor |
|---|---|
| ID | SPEC-ORG |
| Status | Em revisão |
| Depende de | SPEC-AUTH |
| Última atualização | 2026-12-15 |

## 1. Objetivo
Modelar o tenant (organização), a filiação de usuários, os convites e os projetos, que são a unidade de colaboração e de isolamento de eventos.

## 2. Escopo
**Dentro:** CRUD de org (sem exclusão), membros e papéis, convites (org e org+projeto), CRUD de projeto com arquivamento, membros de projeto, troca de org ativa.
**Fora:** exclusão de org, transferência de projeto entre orgs, domínios verificados, limites por plano.

## 3. Atores
Org Owner/Admin/Member, ProjectAdmin, Convidado (com ou sem conta).

## 4. Requisitos funcionais

### 4.1 Organizações
| ID | Requisito | Prior. |
|---|---|---|
| FR-ORG-001 | O usuário cria uma organização (nome) e vira `Owner`. | MVP |
| FR-ORG-002 | Admin/Owner renomeia a org. | MVP |
| FR-ORG-003 | O usuário lista as próprias orgs e troca a org ativa. A última usada é lembrada. | MVP |
| FR-ORG-004 | Membros da org são listados (nome, e-mail, papel, data de entrada), com paginação. | MVP |
| FR-ORG-005 | Admin/Owner altera o papel de um membro e remove membros (respeitando BR-AUTH-013 e a matriz). | MVP |
| FR-ORG-006 | Admin/Owner convida por e-mail para a org com um papel e, opcionalmente, para 1..N projetos com papel de projeto. | MVP |
| FR-ORG-007 | O convite gera um link com token de uso único, válido por 7 dias. No MVP o link é exibido para cópia a quem convidou e só é escrito em log em Development (é um segredo bearer; nunca em logs de produção). | MVP |
| FR-ORG-008 | Convites pendentes são listados, reenviados (gera um token novo e invalida o anterior) e revogados. | MVP |
| FR-ORG-009 | O convidado aceita o convite (com cadastro ou com a conta existente do mesmo e-mail). | MVP |
| FR-ORG-010 | Ao aceitar, as filiações de org e de projeto são criadas de forma atômica. | MVP |
| FR-ORG-011 | O membro sai da org voluntariamente (exceto o último Owner). | MVP |
| FR-ORG-012 | A remoção de um membro da org remove também todas as filiações dele aos projetos da org. | MVP |

### 4.2 Projetos
| ID | Requisito | Prior. |
|---|---|---|
| FR-PROJ-001 | Um membro da org cria um projeto (nome, chave, descrição opcional) e vira ProjectAdmin. | MVP |
| FR-PROJ-002 | Ao criar um projeto, o sistema cria o quadro padrão (BR-BOARD-001). | MVP |
| FR-PROJ-003 | A chave do projeto é sugerida a partir do nome e pode ser editada até a criação da primeira tarefa. | MVP |
| FR-PROJ-004 | ProjectAdmin edita o nome e a descrição. | MVP |
| FR-PROJ-005 | ProjectAdmin arquiva e restaura o projeto. Arquivado = somente leitura e oculto da lista padrão. | MVP |
| FR-PROJ-006 | O dashboard lista os projetos visíveis ao usuário (ativos por padrão, com filtro "arquivados"), com contadores de tarefas abertas e de "minhas tarefas". | MVP |
| FR-PROJ-007 | ProjectAdmin adiciona membros **da org** ao projeto com um papel. | MVP |
| FR-PROJ-008 | ProjectAdmin convida um e-mail de fora da org para o projeto, o que gera um convite de org `Member` + projeto (FR-ORG-006). | MVP |
| FR-PROJ-009 | ProjectAdmin altera o papel de um membro do projeto. | MVP |
| FR-PROJ-010 | ProjectAdmin remove um membro do projeto, com revogação imediata (BR-AUTH-020). | MVP |
| FR-PROJ-011 | Um membro do projeto sai do projeto voluntariamente. | MVP |
| FR-PROJ-012 | Mudanças de membros publicam `MemberJoinedProject`, `MemberLeftProject` e `MemberRoleChanged` em tempo real. | MVP |

## 5. NFR específicos
- A lista de projetos carrega em menos de 500 ms p95 com até 100 projetos (NFR-PERF-004).
- O token do convite é armazenado **apenas como hash** (SHA-256) e tem 256 bits de entropia (NFR-SEC-008).

## 6. Regras de negócio
| ID | Regra |
|---|---|
| BR-ORG-001 | Nome da org: 2 a 80 caracteres. O slug é gerado e único globalmente (usado em URLs). |
| BR-ORG-002 | Um usuário pode pertencer a até 20 orgs (limite anti-abuso). |
| BR-ORG-003 | Convite: chave natural `(org_id, email normalizado)` com no máximo 1 convite pendente. Um novo convite substitui o anterior. |
| BR-ORG-004 | O aceite exige que o e-mail da conta autenticada seja igual ao e-mail do convite. |
| BR-ORG-005 | Convidar alguém que já é membro da org: se houver projetos no convite, adiciona direto aos projetos (sem convite). Se não houver, 409 `ALREADY_MEMBER`. |
| BR-ORG-006 | O papel de org no convite não pode ser maior que o de quem convida (um Admin não convida um Owner). |
| BR-ORG-007 | Se um projeto do convite estiver arquivado no momento do aceite, ele é ignorado e o usuário é avisado. |
| BR-PROJ-001 | Nome do projeto: 1 a 100 caracteres. Descrição: até 2.000 caracteres. |
| BR-PROJ-002 | Chave: 2 a 10 caracteres `[A-Z][A-Z0-9]*`, única por org entre todos os projetos, inclusive os arquivados. |
| BR-PROJ-003 | Número da tarefa: sequencial por projeto, a partir de 1, nunca reutilizado. |
| BR-PROJ-004 | Só membros da org podem ser membros do projeto. |
| BR-PROJ-005 | Org Owner/Admin têm acesso implícito (BR-AUTH-011) e **não** aparecem em `project_members` a menos que sejam adicionados explicitamente. A lista de membros do projeto mostra os dois grupos, com a marcação "via organização". |
| BR-PROJ-006 | Um projeto precisa manter pelo menos um ProjectAdmin efetivo. Como Owners da org sempre contam como ProjectAdmin, a regra é sempre satisfeita. |
| BR-PROJ-007 | Limite de 200 membros por projeto (alinhado à P1). |

## 7. Fluxos
- UF-01 (criar org), UF-03 (convite), UF-04 (criar projeto), UF-09 (remoção), UF-12 (arquivar).
- **Alternativo (aceite concorrente):** dois cliques em "aceitar" (duas abas). Garantido por idempotência e unicidade: uma única filiação é criada e o segundo request recebe 200 com o mesmo resultado.

## 8. Critérios de aceite
- **AC-ORG-001.1:** *Dado* um usuário autenticado, *quando* ele cria a org "Acme", *então* recebe 201, é `Owner` e a org aparece em `GET /api/me`.
- **AC-ORG-005.1:** *Dado* um Admin, *quando* ele tenta alterar o papel de um Owner, *então* recebe 403.
- **AC-ORG-006.1:** *Dado* um Admin da org O, *quando* ele convida `x@y.com` como Member + Editor em P, *então* um convite pendente é criado e a resposta inclui o link (o token nunca é persistido em texto puro).
- **AC-ORG-006.2:** *Dado* um convite pendente para `x@y.com` em O, *quando* um novo convite é criado para o mesmo e-mail, *então* o token anterior deixa de funcionar.
- **AC-ORG-009.1:** *Dado* um convite válido e uma conta logada com o mesmo e-mail, *quando* o convidado aceita, *então* as filiações de org e de projeto são criadas na mesma transação e o projeto aparece no dashboard.
- **AC-ORG-009.2:** *Dado* um convite expirado, revogado ou já aceito, *quando* alguém abre o link, *então* recebe 410 `INVITATION_INVALID`, sem distinguir o motivo para quem não está autenticado.
- **AC-ORG-009.3:** *Dado* um convite para `x@y.com`, *quando* `z@y.com` logado tenta aceitar, *então* recebe 403 `INVITATION_EMAIL_MISMATCH`.
- **AC-ORG-010.1:** *Dado* dois requests de aceite simultâneos, *quando* ambos são processados, *então* existe exatamente uma filiação e os dois recebem sucesso.
- **AC-ORG-012.1:** *Dado* Bruno, membro de P1 e P2 em O, *quando* é removido de O, *então* perde acesso a P1 e P2, e `MemberLeftProject` é publicado em ambos.
- **AC-PROJ-001.1:** *Dado* um Member da org, *quando* ele cria o projeto "Syncora" com a chave `SYN`, *então* recebe 201, é ProjectAdmin e o quadro padrão existe com 3 colunas.
- **AC-PROJ-002.1:** *Dado* a chave `SYN` já usada na org (mesmo por um projeto arquivado), *quando* outro projeto tenta usá-la, *então* recebe 409 `PROJECT_KEY_TAKEN`.
- **AC-PROJ-003.1:** *Dado* um projeto com pelo menos 1 tarefa, *quando* alguém tenta mudar a chave, *então* recebe 409 `PROJECT_KEY_LOCKED`.
- **AC-PROJ-005.1:** *Dado* um projeto arquivado, *quando* um Editor tenta criar uma tarefa, *então* recebe 409 `PROJECT_ARCHIVED`.
- **AC-PROJ-005.2:** *Dado* clientes conectados ao projeto, *quando* ele é arquivado, *então* todos recebem `ProjectArchived` e a UI entra em modo somente leitura sem reload.
- **AC-PROJ-007.1:** *Dado* um usuário que não pertence à org, *quando* o ProjectAdmin tenta adicioná-lo diretamente, *então* recebe 422 `NOT_ORG_MEMBER` (deve usar convite).
- **AC-ORG-002.1:** *Dado* um Member, *quando* ele tenta renomear a org, *então* recebe 403. Um Admin consegue (200).
- **AC-ORG-003.1:** *Dado* um usuário em 2 orgs, *quando* troca para a org B e recarrega o app, *então* a org B continua ativa (`lastOrgId` persistido).
- **AC-ORG-004.1:** *Dado* uma org com 60 membros, *quando* um Member lista os membros, *então* recebe páginas de 25 com cursor, e cada item traz nome, e-mail, papel e data de entrada.
- **AC-ORG-007.1:** *Dado* um convite criado há mais de 7 dias, *quando* o link é aberto, *então* retorna 410 `INVITATION_INVALID`.
- **AC-ORG-008.1:** *Dado* um convite pendente, *quando* um Admin o revoga, *então* o link passa a retornar 410 e o convite some da lista de pendentes.
- **AC-ORG-011.1:** *Dado* um Member, *quando* ele sai da org, *então* perde o acesso à org e a todos os projetos dela, e `MemberLeftProject` é publicado em cada projeto onde estava.
- **AC-PROJ-004.1:** *Dado* um ProjectAdmin, *quando* ele renomeia o projeto, *então* `ProjectUpdated` é publicado e o nome muda no cabeçalho de todos os conectados. Um Editor recebe 403.
- **AC-PROJ-006.1:** *Dado* um Member com acesso a 2 de 5 projetos da org, *quando* abre o dashboard, *então* vê só os 2, cada um com a contagem de tarefas abertas e de "minhas tarefas". Arquivados aparecem só com o filtro.
- **AC-PROJ-008.1:** *Dado* um ProjectAdmin que não é Admin da org, *quando* convida um e-mail externo para o seu projeto, *então* o convite é criado com papel de org `Member` e escopo apenas nesse projeto. Tentar incluir outro projeto → 403.
- **AC-PROJ-009.1:** *Dado* que Bruno é rebaixado de Editor para Viewer, *quando* o rebaixamento é commitado, *então* `MemberRoleChanged` é publicado, a próxima mutação de Bruno recebe 403 e a UI dele entra em somente leitura sem reload.
- **AC-PROJ-011.1:** *Dado* um Editor, *quando* ele sai do projeto, *então* perde o acesso, é desatribuído das tarefas (BR-TASK-005) e `MemberLeftProject` é publicado.
- **AC-PROJ-010.1:** ver AC-AUTH-020.1.
- **AC-PROJ-012.1:** *Dado* A e B conectados a P, *quando* C é adicionado a P, *então* A e B recebem `MemberJoinedProject` com `seq` e a lista de membros se atualiza sem reload.

## 9. Contratos (resumo)

| Método | Rota | Papel mínimo |
|---|---|---|
| POST | `/api/orgs` | autenticado |
| PATCH | `/api/orgs/{orgId}` | Org Admin |
| GET | `/api/orgs/{orgId}/members?cursor=` | Org Member |
| PATCH / DELETE | `/api/orgs/{orgId}/members/{userId}` | Org Admin (Owner para Owners) |
| POST | `/api/orgs/{orgId}/leave` | Org Member |
| POST / GET | `/api/orgs/{orgId}/invitations` | Org Admin (ou ProjectAdmin, só com escopo de projeto: FR-PROJ-008) |
| POST | `/api/orgs/{orgId}/invitations/{id}/resend` · DELETE `/…/{id}` | Org Admin / quem convidou |
| GET | `/api/invitations/{token}` | público (retorna só o nome da org, quem convidou e o e-mail mascarado) |
| POST | `/api/invitations/{token}/accept` | autenticado |
| GET / POST | `/api/orgs/{orgId}/projects` | Org Member |
| GET / PATCH | `/api/projects/{projectId}` | Viewer / ProjectAdmin |
| POST | `/api/projects/{projectId}/archive` · `/restore` | ProjectAdmin |
| GET / POST | `/api/projects/{projectId}/members` | Viewer / ProjectAdmin |
| PATCH / DELETE | `/api/projects/{projectId}/members/{userId}` | ProjectAdmin (o próprio usuário pode usar DELETE para sair) |

**Eventos** (no seq do projeto, detalhados em SPEC-RT): `ProjectUpdated`, `ProjectArchived`, `ProjectRestored`, `MemberJoinedProject`, `MemberLeftProject`, `MemberRoleChanged`. No canal `org:{orgId}`: `ProjectCreated` e `ProjectArchived`, apenas para atualizar o dashboard, e filtrados para quem tem acesso (Fase C).

## 10. Cenários de falha
| Cenário | Comportamento |
|---|---|
| Falha entre criar o projeto e criar o quadro padrão | Tudo na mesma transação: rollback completo. |
| Projeto arquivado enquanto um Editor arrasta um card | O move recebe 409 `PROJECT_ARCHIVED`, a UI faz rollback e entra em somente leitura. |
| Convite aceito depois de o convidador ter sido removido | Válido. O convite pertence à org, não ao convidador. |
| Remoção de membro com mutações em voo | Os requests em voo, depois do commit da remoção, recebem 404. Os eventos já commitados antes são publicados normalmente. |

## 11. Autorização
Conforme a matriz em SPEC-AUTH §6.3. O endpoint público de convite expõe o mínimo (sem lista de projetos e sem e-mail completo).

## 12. Estratégia de testes
| Nível | Cobertura |
|---|---|
| Unitário | Regras do convite (BR-ORG-003..007), chave do projeto, último Owner. |
| Integração | Fluxo completo de convite, aceite concorrente (AC-ORG-010.1 com `Task.WhenAll`), cascata de remoção, unicidade da chave. |
| Hub | AC-PROJ-005.2, AC-PROJ-012.1, AC-ORG-012.1. |
| E2E | UF-03 com dois contextos (Ana convida, Bruno se cadastra pelo link). |

## 13. Dependências e riscos
- Risco: o canal `org:{orgId}` vazar nomes de projetos privados. Mitigação: na Fase C, decidir entre enviar `ProjectCreated` só por `Clients.Users(lista com acesso)` ou não ter canal de org e deixar o dashboard refazer a consulta. **Tendência: usar `Clients.Users`.**

## 14. Histórico
| Data | Mudança |
|---|---|
| 2026-12-15 | Criação (Fase B) |
