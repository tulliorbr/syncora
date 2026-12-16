# Plano Incremental (Fase E)

> Status: ✅ concluído · 🟡 parcial · ⏳ pendente. Atualizado ao fim de cada lote.

## Grafo de dependências
```
F (fundação) → G1 (esqueleto de tempo real) → G2 (concorrência + recuperação) → G3 (orgs/RBAC/convites)
                                             ↘ G4 (quadro completo) → G5 (comentários/atividade/notificações) → G6 (presença)
H (testes multiusuário e E2E) acompanha G1–G6 · I (observabilidade, deploy, docs) ao final
```

## Tarefas

| ID | Tarefa | Specs | Depende | Status |
|---|---|---|---|---|
| **F** | **Fundação** | | | |
| T-001 | Solução .NET (`Syncora.Domain`, `Syncora.Api`, projetos de teste), `Directory.Build.props` (nullable, warnings como erro, analyzers) | ARCH | — | ✅ |
| T-002 | App Vite React TS com Tailwind, lint (oxlint) e Vitest | ARCH | — | ✅ (oxlint no lugar de ESLint+Prettier) |
| T-003 | Docker Compose (postgres, aspire-dashboard, api) e Dockerfile multi-stage | DEPLOY | T-001, T-002 | ✅ (sem Mailpit: ver P5 revisado) |
| T-004 | CI GitHub Actions (backend build/test, frontend lint/test/build, E2E) | TEST | T-001, T-002 | ✅ (validado localmente; sem remoto para rodar no GitHub) |
| T-005 | Health checks, logs JSON, OpenTelemetry base | OBS | T-001 | ✅ |
| **G1** | **Esqueleto de tempo real** | | | |
| T-010 | Domínio: `Rank`, `EffectiveRole`, `TaskFieldVersions`/`ConflictDetector`, `MentionParser` + testes | CONC, AUTH | T-001 | ✅ |
| T-011 | Persistência: `AppDbContext`, entidades, migration inicial | DATA | T-001 | ✅ |
| T-012 | Identity + cookie + antiforgery + signup/login/logout/me | AUTH | T-011 | ✅ |
| T-013 | `CommandRunner` (lock do projeto, seq, outbox, atividade) + `IdempotencyFilter` | CONC, EVT | T-011 | ✅ |
| T-014 | `OutboxDispatcher` + `IEventPublisher` + retry/dead-letter | EVT | T-013 | ✅ |
| T-015 | `CollabHub` (join/leave, autorização) + `ConnectionRegistry` | RT | T-012 | ✅ |
| T-016 | Endpoints: org, projeto (com quadro padrão), snapshot do quadro, criar e mover tarefa | ORG, BOARD, TASK | T-013 | ✅ |
| T-017 | Frontend: auth, onboarding, dashboard, quadro com DnD, cliente realtime, reducer de eventos | TASK, RT | T-016 | ✅ |
| **G2** | **Concorrência e recuperação** | | | |
| T-020 | PATCH de tarefa com detecção por grupo, 409 com `current` | CONC | T-016 | ✅ |
| T-021 | `GET /events?afterSeq` + 410 + retenção | EVT | T-014 | ✅ |
| T-022 | Cliente: buffer de lacunas, catch-up, reconexão, indicador de conexão | RT | T-017, T-021 | ✅ |
| T-023 | Cliente: `pendingOps`, rollback em camada, diálogo de conflito, aviso de campo alterado | CONC | T-020 | ✅ (otimismo só em mover; edição de campo confirma no servidor) |
| **G3** | **Organizações, RBAC, convites** | | | |
| T-030 | Membros da org e do projeto, papéis, revogação ao vivo (`accessRevoked`) | ORG, AUTH | T-015 | 🟡 API completa e testada; UI só lista membros (sem trocar papel/remover) |
| T-031 | Convites (criar, listar, revogar, aceitar) + mailbox de dev (log) | ORG | T-030 | 🟡 API completa; UI cria e aceita convites (sem listar/reenviar/revogar) |
| T-032 | Testes da matriz de permissões | AUTH | T-030 | ✅ (casos representativos por papel) |
| **G4** | **Quadro completo** | | | |
| T-040 | Colunas (criar, renomear, categoria, WIP, mover, arquivar, restaurar), quadros adicionais | BOARD | T-016 | 🟡 API completa; UI só cria coluna (sem renomear/WIP/mover/arquivar, sem quadros adicionais) |
| T-041 | Tarefa: responsáveis, etiquetas (CRUD), prazo, prioridade, arquivar/restaurar, lista de arquivadas | TASK | T-020 | 🟡 API completa; UI sem CRUD de etiquetas e sem lista de arquivadas |
| T-042 | Busca server-side (FTS + unaccent) e filtros no quadro (URL) | TASK | T-041 | 🟡 busca server-side testada; UI só filtra localmente por texto (sem filtros na URL) |
| **G5** | **Colaboração** | | | |
| T-050 | Comentários (CRUD, menções), atividade (tarefa e projeto) | TASK | T-041 | 🟡 API completa; UI sem editar comentário e sem feed de atividade |
| T-051 | Notificações (geração, entrega, central, lidas) | NOTIF | T-050, T-014 | ✅ |
| **G6** | **Presença** | | | |
| T-060 | `PresenceTracker` (carência, TTL), viewers de quadro e tarefa, avatares | PRES | T-015 | ✅ |
| **H** | **Validação** | | | |
| T-070 | Testes de hub multi-cliente (isolamento, reconexão, falha de publicação) | TEST | G1–G6 | ✅ |
| T-071 | E2E Playwright multiusuário (UF-05/06/07/08) | TEST | G1–G6 | ✅ |
| T-072 | Script de rastreabilidade (gera o catálogo e a matriz com testes) | README | T-070 | ✅ (`scripts/traceability.mjs`) |
| **I** | **Operação** | | | |
| T-080 | Métricas customizadas, rate limiting, cabeçalhos de segurança | OBS, NFR | G1 | ✅ |
| T-081 | SPEC-DEPLOY: plataformas, custos, suspensão; README de execução | DEPLOY | — | ✅ |

## Corte de escopo em caso de restrição
A prioridade de entrega é: G1 → G2 → H (E2E) → G4 → G5 → G6 → G3 (convites). Os itens não entregues ficam marcados aqui e na matriz de rastreabilidade.
