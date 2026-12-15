# SPEC-TEST: Estratégia de Testes

| Campo | Valor |
|---|---|
| ID | SPEC-TEST |
| Status | Aprovada (Fase D) |
| Depende de | ADR-012, todas as specs |
| Última atualização | 2026-12-15 |

## 1. Pirâmide e ferramentas
| Nível | Projeto | Ferramentas | Executa no CI |
|---|---|---|---|
| Domínio | `backend/tests/Syncora.Domain.Tests` | xUnit, Shouldly | PR |
| Integração, API, hub, arquitetura | `backend/tests/Syncora.Api.Tests` | WebApplicationFactory, Testcontainers PostgreSQL, SignalR client, NetArchTest | PR |
| Frontend | `frontend/src/**/*.test.ts(x)` | Vitest, RTL, jsdom | PR |
| E2E multiusuário | `e2e/` | Playwright (Chromium no PR; Firefox e WebKit no noturno) | PR |
| Carga | `backend/tools/LoadTest` (futuro) | HubConnection em .NET | manual |

## 2. Princípios
1. **Banco real** em integração (nunca InMemory). Um container por execução de suíte, e o banco é limpo entre testes (Respawn), mantendo `__EFMigrationsHistory`.
2. **Clientes reais** de hub: `HubConnection` contra o `TestServer` (`HttpMessageHandlerFactory` + transporte LongPolling/WebSockets do TestServer), cada um com o cookie de um usuário diferente.
3. **Esperas por condição** (`WaitUntil(predicate, timeout)`), nunca `Task.Delay` fixo para asserção positiva. Para asserções negativas ("não recebeu"), há uma janela fixa curta e documentada (500 ms) **depois** de uma barreira positiva (um evento-sentinela que chega depois).
4. **Determinismo:** `TimeProvider` falso em presença e TTL. Opções de backoff do outbox reduzidas nos testes.
5. **Rastreabilidade:** `[Trait("AC", "AC-…")]` e IDs no título dos testes de frontend e E2E.

## 3. Cenários obrigatórios de tempo real (mapa para testes)
| Cenário (enunciado) | Teste |
|---|---|
| Conexão, desconexão e reconexão | Hub: `Reconnect_rejoins_and_catches_up` |
| Vários clientes no mesmo projeto | Hub: `Event_reaches_all_project_members` |
| Clientes em projetos diferentes | Hub: `Events_do_not_leak_across_projects_or_orgs` (AC-RT-012.1) |
| Usuário sem acesso tentando entrar em grupo | Hub: `Join_without_access_is_forbidden` (AC-AUTH-011.2) |
| Evento duplicado | Frontend: `applyEvent ignores duplicates` (AC-RT-010.1) |
| Evento fora de ordem | Frontend: `buffers gap and recovers` (AC-RT-009.1) |
| Perda de conexão durante uma alteração | E2E UF-08 + integração de idempotência (AC-CONC-003) |
| Recuperação de estado após reconexão | Hub + E2E (AC-RT-008.1) |
| Falha na publicação e retentativa | Integração: `Outbox_retries_and_preserves_order` (AC-EVT-002) |
| Presença expirada | Unitário `PresenceTracker` com TTL + hub `Presence_removed_on_disconnect` |

## 4. E2E multiusuário obrigatório
Arquivo `e2e/tests/multiuser.spec.ts`:
1. Cria dois **contextos de browser independentes** (`browser.newContext()` × 2), usuários A e B.
2. A cria a org e o projeto e adiciona B (setup pela API, com o contexto de request de cada usuário).
3. A cria uma tarefa → B a vê sem reload.
4. B altera a prioridade → A vê.
5. Os dois conferem um estado idêntico (lista de títulos e colunas igual), também após reload.
6. **Concorrência:** A e B editam o título da mesma tarefa a partir da mesma versão → um salva e o outro vê o diálogo de conflito. Moves concorrentes → a tarefa aparece uma única vez nas duas sessões.
7. **Offline:** `contextB.setOffline(true)` → A cria tarefas → `setOffline(false)` → B converge.

## 5. Critérios de pronto (testes)
- Todo AC com `[Trait]`/ID em pelo menos um teste. O script de rastreabilidade indica os ACs ainda sem teste.
- O CI falha com qualquer teste vermelho. Testes instáveis não são tolerados com retry (NFR-MAINT-006).

## 6. Histórico
| Data | Mudança |
|---|---|
| 2026-12-15 | Criação (Fase D) |
