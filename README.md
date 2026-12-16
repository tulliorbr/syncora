<div align="center">

# Syncora

**Colaboração em tempo real para times: projetos, quadros Kanban e tarefas que se atualizam na tela de todo mundo, sem recarregar.**

[![CI](https://github.com/tulliorbr/syncora/actions/workflows/ci.yml/badge.svg)](https://github.com/tulliorbr/syncora/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![React 19](https://img.shields.io/badge/React-19-61DAFB?logo=react&logoColor=black)
![TypeScript](https://img.shields.io/badge/TypeScript-strict-3178C6?logo=typescript&logoColor=white)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-4169E1?logo=postgresql&logoColor=white)
![SignalR](https://img.shields.io/badge/SignalR-WebSockets-7B2FBE)
[![Licença MIT](https://img.shields.io/badge/licen%C3%A7a-MIT-green)](LICENSE)

![Quadro Kanban do Syncora](docs/screenshots/04-board.png)

</div>

## Demonstração

> 🌐 **Online:** _adicione aqui a URL após o deploy (ver [docs/DEPLOY.md](docs/DEPLOY.md))_
> A versão gratuita "dorme" após 15 min sem acesso, então o primeiro carregamento pode levar ~1 minuto.

Contas de demonstração: `ana@syncora.dev`, `bruno@syncora.dev`, `carla@syncora.dev`, `diego@syncora.dev` e `elisa@syncora.dev` (senha local: `Demo@12345`). Para ver o tempo real, abra **duas janelas** (uma anônima), entre com contas diferentes e mova um cartão.

## O que ele faz

| | |
|---|---|
| ⚡ **Tempo real** | Criar, mover e editar tarefas, comentar e mencionar aparece para todos na hora, via WebSockets |
| 👀 **Presença** | Quem está online no projeto e quem está vendo a mesma tarefa que você |
| 🤝 **Conflitos tratados** | Duas pessoas editando o mesmo campo? Ninguém perde nada: quem salvou por último vê as duas versões e escolhe. Campos diferentes se mesclam sozinhos |
| 📴 **Offline e reconexão** | Caiu a rede? Ao voltar, o quadro busca só o que perdeu, na ordem certa |
| 🔔 **Notificações** | Menções `@pessoa`, atribuições e comentários nas suas tarefas, ao vivo |
| 🔐 **Permissões** | Organizações, projetos e papéis (Admin, Editor, Leitor). Perdeu o acesso? A tela bloqueia na hora |
| 🔎 **Busca** | Texto completo com acentos ignorados, filtros por responsável, etiqueta, prioridade e prazo |

## Telas

| Login | Cadastro com senha forte |
|---|---|
| ![Login](docs/screenshots/01-login.png) | ![Cadastro](docs/screenshots/02-signup.png) |
| **Projetos** | **Tarefa com comentários e menções** |
| ![Projetos](docs/screenshots/03-projects.png) | ![Tarefa](docs/screenshots/05-task.png) |
| **Notificações ao vivo** | **Conflito de edição: nada é sobrescrito** |
| ![Notificações](docs/screenshots/06-notifications.png) | ![Conflito](docs/screenshots/08-conflict.png) |

**Duas pessoas no mesmo quadro**: a presença mostra Ana e Bruno online, e o que um faz aparece para o outro.

![Tempo real](docs/screenshots/07-realtime.png)

## Destaques de engenharia

O difícil em colaboração em tempo real não é enviar mensagens: é **garantir que todos vejam o mesmo estado, mesmo com falhas, concorrência e reconexões**. Foi aí que o projeto investiu.

- **Outbox transacional.** A alteração e o evento que a anuncia são gravados na mesma transação. Nenhum evento se perde se o processo cair, e nenhum evento sai de uma alteração desfeita. ([ADR-008](docs/adr/ADR-008-transactional-outbox.md))
- **Sequência sem lacunas por projeto.** Cada evento tem um número. O cliente detecta buracos, segura os eventos fora de ordem e busca o que falta (`GET /events?afterSeq=`). Se ficou muito para trás, recarrega o quadro. ([SPEC-EVT](specs/13-event-delivery/spec.md))
- **Concorrência otimista por grupo de campos.** Edições simultâneas em campos diferentes se mesclam; no mesmo campo, retornam 409 com a versão atual e quem alterou. A interface **nunca mostra como salvo algo que o servidor rejeitou**. ([ADR-005](docs/adr/ADR-005-optimistic-concurrency.md))
- **Idempotência.** Toda mutação leva uma `Idempotency-Key`, então retentativas de rede não duplicam tarefas nem comentários. ([ADR-009](docs/adr/ADR-009-idempotency-keys.md))
- **Ordenação por rank fracionário (base62).** Mover um cartão altera uma linha, não a coluna inteira. Há rebalanceamento automático e um *golden file* compartilhado entre C# e TypeScript garante que os dois geram ranks idênticos. ([ADR-006](docs/adr/ADR-006-fractional-ranking.md))
- **Segurança em cada operação.**
  - Autorização no servidor em todo comando e antes de entrar em grupos do SignalR. `project_id` vindo do cliente nunca é confiado.
  - Cookies `__Host-` HttpOnly, CSRF, verificação de Origin no WebSocket, rate limiting, política de senha forte.
  - Tokens nunca vão para os logs.
- **Observabilidade.** OpenTelemetry (traces, métricas e logs) com correlation ID do request até o evento entregue, visível no Aspire Dashboard.

### Arquitetura

```mermaid
flowchart LR
  subgraph Browser["Navegador (React + TS)"]
    UI[Quadro / Tarefas] --> Q[TanStack Query]
    UI --> RT[Sequenciador de eventos]
  end
  Q -- "HTTP: comandos + Idempotency-Key" --> API
  RT <-- "SignalR: eventos com seq" --> HUB
  subgraph Server["ASP.NET Core (.NET 10) · monólito modular"]
    API[Minimal APIs] --> DOM[Regras de domínio]
    DOM --> DB[(PostgreSQL)]
    DB -- "outbox (mesma transação)" --> DISP[Despachante]
    DISP --> HUB[Hub SignalR]
  end
  Server -. OTLP .-> OBS[Aspire Dashboard]
```

## Stack

| Camada | Tecnologias |
|---|---|
| Frontend | React 19, TypeScript (strict), Vite, TanStack Query, Zustand, React Hook Form + Zod, Radix UI, dnd-kit, Tailwind CSS 4 |
| Backend | ASP.NET Core (.NET 10 LTS) Minimal APIs, SignalR, ASP.NET Identity, EF Core 10 |
| Dados | PostgreSQL 17 (FTS com `unaccent`, JSONB, row locks, `SKIP LOCKED`) |
| Qualidade | xUnit + Testcontainers, NetArchTest, Vitest + Testing Library, Playwright (E2E com 2 navegadores) |
| Operação | Docker multi-stage (não-root), Docker Compose, GitHub Actions, OpenTelemetry + Aspire Dashboard |

## Rodando localmente

Requer Docker.

```bash
docker compose up --build                 # app em http://localhost:8080 · telemetria em http://localhost:18888
node scripts/seed-demo.mjs                # (opcional) popula com 5 contas, 5 projetos e 45 tarefas
```

<details>
<summary>Modo desenvolvimento (hot reload)</summary>

```bash
docker compose up -d postgres                       # Postgres em localhost:5544
cd backend && dotnet run --project src/Syncora.Api  # API em http://localhost:5080
cd frontend && npm ci && npm run dev                # SPA em http://localhost:5173
```

Portas configuráveis por variável: `API_PORT`, `POSTGRES_PORT`, `DASHBOARD_PORT`.
</details>

## Testes

| Suíte | Comando | Cobre |
|---|---|---|
| Domínio | `cd backend && dotnet test tests/Syncora.Domain.Tests` | Ranks, papéis, conflitos por campo, menções, política de senha |
| API + tempo real | `cd backend && dotnet test tests/Syncora.Api.Tests` | Postgres real (Testcontainers): permissões, isolamento entre organizações, corridas de idempotência, outbox (ordem, retry, dead-letter), catch-up, presença, revogação ao vivo, busca, segurança de borda |
| Frontend | `cd frontend && npm test` | Sequenciador, reducer do quadro, camada otimista, cliente HTTP, formulários |
| E2E multiusuário | `cd frontend && npm run build && npx playwright test` | **Dois navegadores independentes**: propagação ao vivo, presença, conflito, offline e catch-up, menções, revogação |

## Como foi construído

Com **Spec-Driven Development**: cada comportamento nasce numa spec com critérios de aceite, vira tarefa no plano, código e teste. A rastreabilidade é gerada automaticamente.

- [`specs/`](specs/README.md): discovery, requisitos funcionais e não funcionais, arquitetura, protocolo de tempo real, concorrência, entrega de eventos, testes e deploy.
- [`docs/adr/`](docs/adr): 15 decisões de arquitetura, com alternativas e trade-offs.
- [`specs/plan.md`](specs/plan.md): plano incremental com o status honesto de cada tarefa.
- [`specs/traceability.md`](specs/traceability.md): matriz requisito → spec → tarefa → teste.

## Deploy gratuito

Render (container) + Neon (PostgreSQL), ambos no plano gratuito, com Blueprint pronto em [`render.yaml`](render.yaml). Passo a passo e limites em **[docs/DEPLOY.md](docs/DEPLOY.md)**.

## Licença

Distribuído sob a licença [MIT](LICENSE).
