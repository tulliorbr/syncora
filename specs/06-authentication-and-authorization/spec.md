# SPEC-AUTH: Autenticação e Autorização

| Campo | Valor |
|---|---|
| ID | SPEC-AUTH |
| Status | Em revisão (parte funcional, Fase B). Detalhes técnicos de CSRF e hub entram na Fase C. |
| Depende de | SPEC-PRD, ADR-003 |
| Última atualização | 2026-12-15 |

## 1. Objetivo
Garantir que só usuários autenticados acessem o sistema e que **cada operação HTTP e cada assinatura de tempo real** sejam autorizadas no servidor, com base no papel efetivo do usuário sobre o recurso realmente afetado.

## 2. Escopo
**Dentro:** cadastro, login, logout, sessão, perfil básico, troca de senha, RBAC por org e projeto, autorização de endpoints e do hub, CSRF, lockout, rate limit de auth.
**Fora (MVP):** confirmação de e-mail, recuperação de senha por e-mail (o mailbox de dev pode ser adicionado depois), MFA, OIDC/SSO, exclusão de conta, upload de avatar.

## 3. Atores
Visitante, Usuário autenticado, Sistema (validador de sessão).

## 4. Requisitos funcionais

| ID | Requisito | Prior. |
|---|---|---|
| FR-AUTH-001 | O visitante se cadastra com nome de exibição, e-mail e senha. | MVP |
| FR-AUTH-002 | Após o cadastro, a sessão é iniciada automaticamente. | MVP |
| FR-AUTH-003 | A senha é validada pela política BR-AUTH-003, com feedback inline. | MVP |
| FR-AUTH-004 | O usuário faz login com e-mail e senha, com a opção "manter conectado". | MVP |
| FR-AUTH-005 | O logout encerra a sessão e as conexões de tempo real daquela sessão. | MVP |
| FR-AUTH-006 | A sessão expira conforme BR-AUTH-006. Após a expiração, HTTP retorna 401 e o hub encerra a conexão. | MVP |
| FR-AUTH-007 | `GET /api/me` retorna o perfil, as organizações e os papéis do usuário. | MVP |
| FR-AUTH-008 | O usuário edita o nome de exibição. O avatar é gerado (iniciais + cor determinística). | MVP |
| FR-AUTH-009 | O usuário troca a senha informando a atual. As outras sessões são invalidadas. | MVP |
| FR-AUTH-010 | Todo endpoint de domínio exige autenticação e autoriza pelo papel efetivo (§6.2). | MVP |
| FR-AUTH-011 | O hub exige autenticação, e cada entrada em grupo é autorizada consultando o banco (SPEC-RT). | MVP |
| FR-AUTH-012 | Mutações HTTP exigem proteção CSRF (token antiforgery + SameSite). | MVP |

## 5. NFR específicos
- NFR-SEC-001..010 (SPEC-NFR) se aplicam. Em especial: hash de senha do Identity (PBKDF2), tokens e cookies nunca logados, rate limit de auth.

## 6. Regras de negócio

### 6.1 Identidade e sessão
| ID | Regra |
|---|---|
| BR-AUTH-001 | O e-mail é normalizado (trim + lowercase) e único. |
| BR-AUTH-002 | Login com falha retorna sempre a mesma mensagem genérica ("E-mail ou senha inválidos"). **Risco aceito:** o cadastro informa "e-mail já cadastrado", porque o MVP não tem verificação de e-mail. Mitigação: rate limit (NFR-SEC-006). |
| BR-AUTH-003 | Senha com 10 a 128 caracteres, com pelo menos 1 letra maiúscula, 1 minúscula, 2 números e 1 caractere especial; diferente do e-mail e fora da lista local de senhas comuns. O cadastro exige **confirmação da senha** (só no cliente) e mostra os requisitos ao vivo. Fonte única no servidor: `Syncora.Domain.PasswordPolicy`, espelhada em `frontend/src/lib/passwordPolicy.ts` com a mesma tabela de testes. *(Revisada em 2026-12-16 por decisão do responsável pelo produto. A versão anterior seguia o NIST SP 800-63B, sem regras de composição.)* |
| BR-AUTH-004 | 5 falhas de login consecutivas bloqueiam a conta por 15 minutos (lockout do Identity). |
| BR-AUTH-005 | Cookie de sessão `__Host-syncora`: HttpOnly, Secure, SameSite=Lax, Path=/. |
| BR-AUTH-006 | Sessão com expiração deslizante de 8h. Com "manter conectado", cookie persistente de 14 dias. A troca de senha, o logout de todas as sessões ou a revogação de acesso invalidam o security stamp. |
| BR-AUTH-007 | Nome de exibição com 1 a 80 caracteres, sem caracteres de controle. |

### 6.2 Papéis e papel efetivo
| ID | Regra |
|---|---|
| BR-AUTH-010 | Papéis de org: `Owner`, `Admin`, `Member`. Papéis de projeto: `ProjectAdmin`, `Editor`, `Viewer`. |
| BR-AUTH-011 | **Papel efetivo no projeto:** org `Owner`/`Admin` → `ProjectAdmin` implícito em todos os projetos da org. Org `Member` → o papel em `project_members` (se ativo), senão **nenhum**. |
| BR-AUTH-012 | Projetos são privados: só quem tem papel efetivo vê o projeto. |
| BR-AUTH-013 | Uma org tem pelo menos um `Owner` em todos os momentos. O último Owner não pode sair nem ser rebaixado. |
| BR-AUTH-014 | Recurso inexistente **ou** sem papel efetivo → **404** (não revela existência). Recurso visível, mas papel insuficiente → **403**. |
| BR-AUTH-015 | IDs de org ou projeto enviados pelo cliente servem só para localizar. A autorização usa o projeto/org **carregado do banco** a partir do recurso afetado (ex.: a tarefa → o projeto da tarefa). |
| BR-AUTH-016 | Projeto arquivado é somente leitura para todos. Só `ProjectAdmin` pode restaurá-lo. |
| BR-AUTH-020 | Revogação (remoção da org ou do projeto, ou rebaixamento) tem efeito imediato: o próximo request já é negado, e as conexões de tempo real são removidas dos grupos afetados (UF-09). |

### 6.3 Matriz de permissões (papel efetivo no projeto)

| Ação | Viewer | Editor | ProjectAdmin |
|---|:-:|:-:|:-:|
| Ver projeto, quadros, tarefas, comentários, atividade, presença | ✅ | ✅ | ✅ |
| Criar, editar, mover, arquivar e restaurar tarefa | ❌ | ✅ | ✅ |
| Atribuir responsáveis, etiquetas, prazo e prioridade | ❌ | ✅ | ✅ |
| Comentar | ❌ | ✅ | ✅ |
| Editar ou excluir o **próprio** comentário | ❌ | ✅ | ✅ |
| Excluir comentário de outro (moderação) | ❌ | ❌ | ✅ |
| Criar, editar e arquivar etiquetas do projeto | ❌ | ✅ | ✅ |
| Criar, renomear, reordenar e arquivar colunas | ❌ | ❌ | ✅ |
| Criar, renomear e arquivar quadros | ❌ | ❌ | ✅ |
| Editar dados do projeto | ❌ | ❌ | ✅ |
| Gerenciar membros e papéis do projeto, convidar | ❌ | ❌ | ✅ |
| Arquivar e restaurar projeto | ❌ | ❌ | ✅ |

**Nível de organização:**

| Ação | Member | Admin | Owner |
|---|:-:|:-:|:-:|
| Ver a lista de membros da org | ✅ | ✅ | ✅ |
| Ver projetos da org | só os seus | todos | todos |
| Criar projeto (vira ProjectAdmin dele) | ✅ | ✅ | ✅ |
| Convidar para a org e gerenciar convites | ❌ | ✅ | ✅ |
| Alterar papel de Member ↔ Admin, remover membros | ❌ | ✅ (exceto Owners) | ✅ |
| Promover ou rebaixar Owner | ❌ | ❌ | ✅ |
| Renomear a org | ❌ | ✅ | ✅ |
| Sair da org | ✅ | ✅ | ✅ (se não for o último Owner) |

> **Decisão B-01 (para revisão):** qualquer `Member` pode criar projetos. Alternativa: só Admin/Owner. Escolhi a opção de menos atrito para times pequenos.

## 7. Fluxos
- Principal: UF-01, UF-02.
- Exceções: lockout, sessão expirada durante o uso do quadro (o cliente detecta 401 ou o fechamento do hub com motivo `unauthorized` → redireciona para o login preservando `returnUrl`; mutações pendentes ficam **falhou**, não somem em silêncio).

## 8. Critérios de aceite

- **AC-AUTH-001.1:** *Dado* um e-mail novo e uma senha válida, *quando* o visitante se cadastra, *então* a conta é criada, um cookie `__Host-syncora` HttpOnly é emitido e `GET /api/me` retorna 200.
- **AC-AUTH-001.2:** *Dado* um e-mail já cadastrado (com outra caixa ou com espaços), *quando* o visitante tenta se cadastrar, *então* recebe 409 `EMAIL_TAKEN` e nenhuma conta nova é criada.
- **AC-AUTH-003.1:** *Dado* uma senha de 9 caracteres, uma senha igual ao e-mail ou uma senha da lista comum, *quando* o visitante se cadastra, *então* recebe 422 com erro no campo `password`.
- **AC-AUTH-004.1:** *Dado* uma senha incorreta, *quando* o usuário faz login, *então* recebe 401 com a mensagem genérica, idêntica à de e-mail inexistente.
- **AC-AUTH-004.2:** *Dado* 5 falhas consecutivas, *quando* o usuário tenta a 6ª com a senha **correta**, *então* recebe 423/401 `LOCKED_OUT` até que se passem 15 minutos.
- **AC-AUTH-005.1:** *Dado* um usuário com o hub conectado, *quando* ele faz logout, *então* a conexão SignalR é encerrada e um novo `GET /api/me` retorna 401.
- **AC-AUTH-006.1:** *Dado* uma sessão invalidada (troca de senha em outra sessão), *quando* o cliente faz um request, *então* recebe 401. A conexão de hub da sessão antiga é encerrada em até 60s (intervalo de revalidação).
- **AC-AUTH-009.1:** *Dado* duas sessões ativas, *quando* o usuário troca a senha na sessão A, *então* a sessão A continua válida e a B passa a receber 401.
- **AC-AUTH-010.1:** *Dado* um usuário sem papel no projeto P, *quando* ele faz `GET` de uma tarefa de P, *então* recebe 404.
- **AC-AUTH-010.2:** *Dado* um Viewer em P, *quando* ele faz `POST` de uma tarefa em P, *então* recebe 403 e nenhum evento é publicado.
- **AC-AUTH-010.3:** *Dado* um Editor em P1 e uma tarefa de P2, *quando* ele envia `PATCH /api/tasks/{idDeP2}` informando `projectId=P1` no corpo ou na rota, *então* recebe 404 (o projeto é resolvido pela tarefa).
- **AC-AUTH-010.4:** *Dado* um Admin da org O, *quando* ele acessa qualquer projeto de O sem estar em `project_members`, *então* tem permissões de ProjectAdmin.
- **AC-AUTH-011.1:** *Dado* uma conexão de hub sem cookie válido, *quando* ela tenta negociar, *então* recebe 401.
- **AC-AUTH-011.2:** *Dado* um usuário autenticado sem acesso a P, *quando* ele invoca `JoinProject(P)`, *então* recebe um `HubException` `forbidden` e não recebe nenhum evento de P (verificado com um segundo cliente gerando eventos em P).
- **AC-AUTH-012.1:** *Dado* uma mutação sem token antiforgery válido, *quando* ela é enviada com o cookie de sessão, *então* recebe 400/403 e nada é alterado.
- **AC-AUTH-013.1:** *Dado* uma org com um único Owner, *quando* esse Owner tenta sair ou se rebaixar, *então* recebe 409 `LAST_OWNER`.
- **AC-AUTH-020.1:** *Dado* Bruno conectado ao grupo de P, *quando* Ana o remove de P, *então* Bruno recebe `AccessRevoked(P)`, eventos posteriores de P não chegam a ele, e o próximo `GET` em P retorna 404.

- **AC-AUTH-002.1:** *Dado* um cadastro bem-sucedido, *quando* a resposta chega, *então* o usuário já está autenticado (sem login separado) e é levado ao onboarding (UF-01).
- **AC-AUTH-007.1:** *Dado* um usuário com papéis em 2 orgs, *quando* faz `GET /api/me`, *então* recebe as 2 orgs com o papel de cada uma e o `lastOrgId`, e nunca o hash de senha nem o security stamp.
- **AC-AUTH-008.1:** *Dado* um novo nome de exibição válido, *quando* o usuário salva, *então* o nome é atualizado e passa a aparecer nos eventos e na presença seguintes. A cor do avatar é determinística pelo `userId`.

## 9. Contratos (resumo; o OpenAPI detalhado vem na Fase C)

| Método | Rota | Sucesso | Erros |
|---|---|---|---|
| POST | `/api/auth/signup` | 201 + cookie | 409 `EMAIL_TAKEN`, 422, 429 |
| POST | `/api/auth/login` | 204 + cookie | 401 `INVALID_CREDENTIALS`, 423 `LOCKED_OUT`, 429 |
| POST | `/api/auth/logout` | 204 | — |
| GET | `/api/auth/antiforgery` | 204 + cookie `XSRF-TOKEN` (lido pela SPA e enviado no header `X-XSRF-TOKEN`) | — |
| GET | `/api/me` | 200 `{ id, email, displayName, avatarColor, orgs:[{id,name,role}], lastOrgId }` | 401 |
| PATCH | `/api/me` | 200 | 422 |
| POST | `/api/me/password` | 204 | 401 (senha atual errada), 422 |

Erros no formato **RFC 9457 Problem Details** com a extensão `code` (ver SPEC-FR §3).

## 10. Cenários de falha
| Cenário | Comportamento |
|---|---|
| Banco indisponível no login | 503 + `Retry-After`. Nenhuma mensagem vaza detalhes. |
| Cookie adulterado | Tratado como não autenticado (401). Log de aviso sem o valor do cookie. |
| Duas abas, logout em uma | A outra recebe 401 no próximo request ou o fechamento do hub, e vai para o login. |
| Usuário removido de todas as orgs | Login funciona e leva ao onboarding "Criar organização / aguardar convite". |
| Corrida: convite aceito e remoção da org ao mesmo tempo | A remoção vence se o commit for posterior, e a revogação se aplica (BR-AUTH-020). |

## 11. Autorização
Esta spec **define** o modelo usado por todas as outras. Implementação prevista (Fase C): policies do ASP.NET Core com handler `ProjectRoleRequirement(minRole)`, resolvendo o projeto **pelo recurso**, e um filtro de hub para autorização por método.

## 12. Estratégia de testes
| Nível | Cobertura |
|---|---|
| Unitário | Resolução de papel efetivo (BR-AUTH-011), regra do último Owner, política de senha. |
| Integração (Testcontainers) | Cadastro, login, lockout, troca de senha invalidando sessões, CSRF. **Teste parametrizado da matriz §6.3 inteira** (papel × endpoint → status esperado). |
| Hub | AC-AUTH-011.*, AC-AUTH-020.1 com 2 a 3 clientes reais. |
| E2E | UF-01, UF-02, UF-13 (Viewer sem controles de edição). |

## 13. Dependências e riscos
- Depende de SPEC-ORG (memberships) e SPEC-RT (join).
- Risco: a matriz cresce e diverge do código. Mitigação: a matriz vira uma **tabela de dados no teste parametrizado**.
- Risco: CSRF com cookie (R10). Mitigação: FR-AUTH-012 e verificação de `Origin` no handshake.

## 14. Histórico
| Data | Mudança |
|---|---|
| 2026-12-15 | Criação (Fase B) |
