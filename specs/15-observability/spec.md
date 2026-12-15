# SPEC-OBS: Observabilidade

| Campo | Valor |
|---|---|
| ID | SPEC-OBS |
| Status | Aprovada (Fase C) |
| Depende de | ADR-011, NFR-OBS-*, NFR-SEC-009 |
| Última atualização | 2026-12-15 |

## 1. Sinais
| Sinal | Implementação |
|---|---|
| Traces | OpenTelemetry: instrumentação ASP.NET Core, HttpClient, Npgsql e `ActivitySource("Syncora")` com spans `command.{name}`, `outbox.dispatch`, `hub.{method}`. O `traceparent` do request vai para `project_events.correlation_id` e o span de dispatch é **ligado** (link) ao trace de origem. |
| Métricas | `Meter("Syncora")` (ver §2) + métricas ASP.NET Core e SignalR nativas. |
| Logs | `ILogger` estruturado, JSON no console e exportação OTLP. Escopos com `traceId`, `userId`, `projectId`, `eventId` e `commandId`. |
| Health | `/health/live` (processo) e `/health/ready` (Postgres + dispatcher com heartbeat < 10 s + lag do outbox < 10 s). |

## 2. Métricas customizadas
| Nome | Tipo | Tags |
|---|---|---|
| `syncora.realtime.connections.active` | UpDownCounter | — |
| `syncora.realtime.connects` / `syncora.realtime.disconnects` | Counter | `reason` (disconnects) |
| `syncora.realtime.join.denied` | Counter | — |
| `syncora.commands.duration` | Histogram (ms) | `command`, `outcome` |
| `syncora.commands.conflicts` | Counter | `command` |
| `syncora.outbox.lag` | Histogram (ms) | — (commit → publicação) |
| `syncora.outbox.published` / `syncora.outbox.failures` / `syncora.outbox.dead_letters` | Counter | — |
| `syncora.outbox.pending` | ObservableGauge | — |
| `syncora.ratelimit.rejected` | Counter | `policy` |

## 3. Redaction e privacidade
- Logs de request não incluem headers. O `HttpLogging` está desabilitado em produção.
- Nunca logar: cookies, `Authorization`, `X-XSRF-TOKEN`, senha, token de convite, corpo de auth, e-mail, conteúdo de tarefa ou comentário.
- Teste automatizado: captura os logs de um fluxo de login + criação de tarefa e verifica a ausência de senha, cookie e e-mail.

## 4. Ambiente local
`docker compose` sobe o `aspire-dashboard` (UI em `http://localhost:18888`, OTLP em `:4317`). A API exporta quando `OTEL_EXPORTER_OTLP_ENDPOINT` está definido.

## 5. Critérios de aceite
- **AC-OBS-001:** um request de mutação gera um trace com spans HTTP, comando e Npgsql, e o evento resultante carrega o `correlationId` com o mesmo trace id.
- **AC-OBS-002:** `/health/ready` retorna 503 se o banco estiver inacessível.
- **AC-OBS-003:** os logs de login não contêm a senha nem o valor do cookie.
- **AC-OBS-004:** depois de uma falha de publicação, `syncora.outbox.failures` é incrementado.

## 6. Histórico
| Data | Mudança |
|---|---|
| 2026-12-15 | Criação (Fase C) |
