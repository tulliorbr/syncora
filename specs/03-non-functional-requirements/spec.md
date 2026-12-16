# SPEC-NFR: Requisitos Não Funcionais

| Campo | Valor |
|---|---|
| ID | SPEC-NFR |
| Status | Em revisão |
| Depende de | SPEC-PRD, SPEC-DISC (P1–P9) |
| Última atualização | 2026-12-15 |

## 1. Objetivo
Definir metas **mensuráveis** de desempenho, capacidade, confiabilidade, segurança, privacidade, acessibilidade, observabilidade, manutenibilidade e portabilidade, cada uma com seu método de verificação.

## 2. Contexto de medição
- **Local/CI:** Docker Compose, 1 instância da API, Postgres em container, máquina de CI padrão (GitHub-hosted runner).
- **Deploy demo:** plano gratuito ou de baixo custo (Q3). As metas de latência são relaxadas e documentadas na Fase I.
- As percentis são medidas sob a carga de referência **CR-1**: 1 projeto, 50 clientes conectados, 500 tarefas ativas, 5 mutações/s no total.

## 3. Requisitos

### 3.1 Desempenho (PERF)
| ID | Requisito | Verificação |
|---|---|---|
| NFR-PERF-001 | Mutações HTTP (criar, editar, mover tarefa): p95 < 200 ms no servidor sob CR-1. | Métrica OTel + teste de carga (k6) |
| NFR-PERF-002 | Propagação de evento (commit → recebido por outro cliente): **p95 < 300 ms local**, < 1 s no deploy. Presença e notificação: p95 < 1 s. | Teste de hub com timestamps + métrica `outbox.lag_ms` |
| NFR-PERF-003 | Snapshot de quadro com 500 tarefas: p95 < 1 s até o render interativo (local). Payload < 300 KB (gzip/brotli). | Playwright trace + teste de API |
| NFR-PERF-004 | Lista de projetos (até 100): p95 < 500 ms. | Teste de API |
| NFR-PERF-005 | Busca no projeto (até 50k tarefas): p95 < 500 ms. | Teste de integração com seed volumoso (job noturno, opcional) |
| NFR-PERF-006 | Recuperação após reconexão de até 1.000 eventos perdidos: < 2 s até "Conectado". | Teste de hub |
| NFR-PERF-007 | Feedback otimista na UI (drag/edição) < 100 ms (sem esperar a rede). Arrastar card a 60 fps em quadro com 500 cards (virtualização se necessário). | Teste manual guiado + Playwright performance mark |
| NFR-PERF-008 | Bundle inicial do frontend < 300 KB gzip. Rotas carregadas sob demanda. | Checagem de bundle no CI |

### 3.2 Capacidade (CAP)
| ID | Requisito | Verificação |
|---|---|---|
| NFR-CAP-001 | Uma instância suporta **500 conexões simultâneas** e 50 por projeto sem violar o NFR-PERF-002. | k6 (WebSocket) no job de carga |
| NFR-CAP-002 | O dispatcher do outbox publica ≥ 200 eventos/s numa instância. | Teste de integração de vazão |
| NFR-CAP-003 | Presença e heartbeat não geram escrita no banco. | Revisão + teste (contador de comandos SQL) |
| NFR-CAP-004 | Limites de domínio documentados e aplicados (BR-*): 20 quadros/projeto, 30 colunas/quadro, 2.000 tarefas ativas por snapshot, 200 membros/projeto, 10 conexões/usuário. | Testes de borda |

### 3.3 Confiabilidade e consistência (REL)
| ID | Requisito | Verificação |
|---|---|---|
| NFR-REL-001 | **Nenhuma alteração confirmada fica sem evento**, e nenhum evento é publicado de uma alteração não confirmada (outbox transacional). | Testes de integração com falha injetada antes e depois do commit |
| NFR-REL-002 | Publicação **at-least-once** com retry e backoff exponencial (até 10 tentativas, teto de 5 min) e dead-letter visível (métrica + endpoint admin de replay). | Teste com publisher que falha N vezes |
| NFR-REL-003 | Aplicação no cliente com **efeito exactly-once** (deduplicação por seq e eventId e reconciliação por commandId). | Testes de hub e frontend |
| NFR-REL-004 | Ordem total de eventos **por projeto** (seq sem lacunas). Não há garantia de ordem entre projetos. | Teste de concorrência com 20 escritores |
| NFR-REL-005 | Convergência: depois de qualquer sequência de quedas e reconexões, o estado do cliente é igual ao do servidor (verificado por snapshot). | Teste de caos no E2E (offline/online aleatório) |
| NFR-REL-006 | Graceful shutdown: ao receber SIGTERM, a instância para de aceitar conexões, conclui os requests em voo (até 30 s) e encerra as conexões, que reconectam. | Teste manual + documentação |
| NFR-REL-007 | Reinício da API sem perda de eventos: os pendentes no outbox são publicados após o restart. | Teste de integração (parar e iniciar o host) |
| NFR-REL-008 | Migrations versionadas, aplicadas de forma idempotente na subida (dev) ou num job dedicado (deploy). Rollback documentado. | Teste de migrations do zero e incremental |

### 3.4 Segurança (SEC)
| ID | Requisito | Verificação |
|---|---|---|
| NFR-SEC-001 | Autenticação e autorização em **toda** operação HTTP e de hub. Negação por padrão (fallback policy autenticada). | Teste de matriz de permissões + teste que varre endpoints sem `[Authorize]` explícito |
| NFR-SEC-002 | `project_id`/`org_id` do cliente nunca são usados para autorizar (BR-AUTH-015). | Testes AC-AUTH-010.3 |
| NFR-SEC-003 | Validação de entrada em todas as fronteiras: tamanho do corpo HTTP ≤ 256 KB, mensagem de hub ≤ 32 KB, limites de campo (BR-*). | Testes de borda |
| NFR-SEC-004 | Segredos só por variável de ambiente ou secret store. Nada no repositório (verificação por secret scanning no CI). | CI (gitleaks ou equivalente) |
| NFR-SEC-005 | XSS: markdown sanitizado, CSP restritiva (`default-src 'self'`; sem `unsafe-inline` em script), cabeçalhos `X-Content-Type-Options`, `Referrer-Policy`, `frame-ancestors 'none'`. | Teste de XSS + teste de cabeçalhos |
| NFR-SEC-006 | Rate limiting: login 10/min/IP e 5/min/conta; cadastro 5/h/IP; mutações 120/min/usuário; mensagens de hub 30 por 10 s por conexão; busca 60/min/usuário. Resposta 429 + `Retry-After`. | Testes de integração |
| NFR-SEC-007 | No máximo 10 conexões de hub por usuário. Validação de `Origin` no handshake. | Teste de hub |
| NFR-SEC-008 | Tokens (convite, antiforgery) com ≥ 128 bits de entropia. Tokens de convite persistidos só como hash. | Revisão + teste |
| NFR-SEC-009 | **Logs sem dados sensíveis**: cookies, `Authorization`, senhas, tokens e corpo de auth são redigidos. | Teste que captura os logs e procura padrões sensíveis |
| NFR-SEC-010 | Dependências verificadas no CI (`dotnet list package --vulnerable`, `npm audit` com nível alto bloqueante) e Dependabot ativo. | CI |
| NFR-SEC-011 | HTTPS obrigatório no deploy, HSTS, cookies `Secure`. | Verificação no deploy |

### 3.5 Privacidade (PRIV)
| ID | Requisito | Verificação |
|---|---|---|
| NFR-PRIV-001 | Dados pessoais mínimos: nome, e-mail e hash de senha. Presença e notificações expõem só nome e cor do avatar a outros usuários; o e-mail aparece só para membros da mesma org. | Revisão de contratos |
| NFR-PRIV-002 | LGPD: exclusão e exportação de conta ficam **fora do MVP**, documentadas como dívida, com o desenho previsto (anonimização do autor em comentários e eventos). | Documento |
| NFR-PRIV-003 | Logs e traces não carregam e-mail nem conteúdo de tarefas e comentários, apenas IDs. | Teste de logs (NFR-SEC-009) |

### 3.6 Acessibilidade e UX (A11Y, UX)
| ID | Requisito | Verificação |
|---|---|---|
| NFR-A11Y-001 | WCAG 2.2 nível AA nas telas do MVP. | axe-core no Playwright (zero violações sérias ou críticas) |
| NFR-A11Y-002 | Navegação completa por teclado, foco visível e ordem lógica. Diálogos com foco preso e retorno de foco. | Testes E2E de teclado |
| NFR-A11Y-003 | Drag and drop com alternativa por teclado e por menu, e anúncios ARIA (pegar, mover, soltar, cancelar). | AC-TASK-006.5, AC-COL-003.3 |
| NFR-A11Y-004 | Mudanças em tempo real relevantes (conexão, conflito, notificação) anunciadas por regiões `aria-live` adequadas, sem anunciar cada evento do quadro. | Teste de componente |
| NFR-A11Y-005 | Contraste AA. Prioridade, etiqueta e estado nunca dependem só de cor (ícone ou texto junto). | axe + revisão |
| NFR-UX-001 | Responsivo de **360 px** a 1920 px. No mobile, o quadro tem rolagem horizontal por coluna e o detalhe abre em tela cheia. | Playwright em viewports móvel e desktop |
| NFR-UX-002 | Suporte às 2 últimas versões estáveis de Chrome, Edge, Firefox e Safari. | Playwright: Chromium, Firefox e WebKit |
| NFR-UX-003 | Nenhuma alteração é exibida como salva antes da confirmação do servidor. Estados pendente, falhou e conflito são distinguíveis (ícone + texto). | E2E (UF-06/07/08) |
| NFR-UX-004 | Respeita `prefers-reduced-motion` (sem animações de movimento de card vindas de eventos remotos). | Teste de componente |

### 3.7 Observabilidade (OBS)
| ID | Requisito | Verificação |
|---|---|---|
| NFR-OBS-001 | Logs estruturados (JSON) com `traceId`, `spanId`, `userId` (quando houver), `projectId`, `eventId` e `commandId`, quando aplicáveis. | Teste de log |
| NFR-OBS-002 | Traces distribuídos (OTel) cobrindo HTTP → handler → EF Core → outbox → publicação no hub, com o mesmo `traceId` propagado no evento (`correlationId`). | Teste de integração com exporter em memória |
| NFR-OBS-003 | Métricas: conexões ativas, connects, disconnects (por motivo), joins negados, latência de comandos, lag do outbox, falhas de publicação, dead letters, conflitos por tipo, 429s. | Teste com `MeterListener` |
| NFR-OBS-004 | Health checks `/health/live` e `/health/ready` (banco, dispatcher vivo, lag do outbox < 10 s). | Teste de integração |
| NFR-OBS-005 | Ambiente local com dashboard de traces, métricas e logs subindo pelo Compose (Aspire Dashboard). | Docker Compose |

### 3.8 Manutenibilidade (MAINT)
| ID | Requisito | Verificação |
|---|---|---|
| NFR-MAINT-001 | Monólito modular com regras de dependência entre módulos verificadas por teste de arquitetura. | NetArchTest no CI |
| NFR-MAINT-002 | **Todo AC tem pelo menos um teste automatizado** que o referencia. Cobertura de linhas ≥ 80% em domínio e aplicação (backend) e em `realtime/` e hooks de mutação (frontend), como indicador e não como meta isolada. | Script de rastreabilidade + coverage no CI |
| NFR-MAINT-003 | Lint e format obrigatórios (`dotnet format`, analyzers com warnings como erro; ESLint + Prettier + `tsc --noEmit` estrito). | CI |
| NFR-MAINT-004 | Contrato HTTP publicado em OpenAPI, e cliente TypeScript gerado ou validado a partir dele (sem divergência manual). | CI compara o gerado com o versionado |
| NFR-MAINT-005 | Schemas dos eventos versionados (JSON Schema). Mudança incompatível exige nova versão do evento. | Teste de contrato de eventos |
| NFR-MAINT-006 | Testes **não instáveis**: o E2E multiusuário roda sem retry e falha por instabilidade é tratada como bug. | Política de CI |

### 3.9 Portabilidade e operação (PORT)
| ID | Requisito | Verificação |
|---|---|---|
| NFR-PORT-001 | `docker compose up` sobe o ambiente completo (API servindo a SPA, Postgres, Aspire Dashboard) em Windows, macOS e Linux, sem passos manuais além de copiar `.env.example`. | CI (job de compose smoke) + README |
| NFR-PORT-002 | O desenvolvimento roda sem Docker para API e SPA (só o Postgres em container), com hot reload. | README |
| NFR-PORT-003 | A imagem da API é multi-stage, roda como usuário não root e tem no máximo cerca de 250 MB. | CI |
| NFR-PORT-004 | O host de deploy suporta WebSocket persistente e processo long-running. Comportamento de suspensão documentado (ADR-013). | SPEC-DEPLOY |

### 3.10 Conformidade de engenharia (COMP)
| ID | Requisito | Verificação |
|---|---|---|
| NFR-COMP-001 | CI em todo PR: build, lint, testes unitários, de integração (Testcontainers), de hub, frontend e E2E multiusuário. | GitHub Actions |
| NFR-COMP-002 | Branch `main` protegida, merge só com CI verde. | Configuração do repositório (Fase F) |

## 4. Critérios de aceite
Cada NFR acima é aceito quando o método da coluna "Verificação" está automatizado (ou documentado, quando indicado) e passando. Os NFRs de carga (PERF-001/002, CAP-001/002) rodam num job separado (manual ou noturno), para não deixar o CI de PR lento.

## 5. Riscos
- Metas de latência no deploy gratuito podem ser inalcançáveis por cold start. Serão reportadas separadamente e não bloqueiam (R5).
- O k6 com WebSocket SignalR exige implementar o protocolo de handshake JSON. Alternativa: um load client em .NET com `HubConnection` (decisão na Fase D).

## 6. Histórico
| Data | Mudança |
|---|---|
| 2026-12-15 | Criação (Fase B) |
