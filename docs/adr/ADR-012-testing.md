# ADR-012: Estratégia de testes

**Status:** Aceito

| Camada | Ferramentas |
|---|---|
| Domínio | xUnit v3 + Shouldly |
| Integração e API | `WebApplicationFactory` + Testcontainers (PostgreSQL 17) + Respawn |
| Hub | `Microsoft.AspNetCore.SignalR.Client` conectado ao TestServer (vários clientes reais, cookies distintos) |
| Arquitetura | NetArchTest.eNhancedEdition |
| Frontend | Vitest + React Testing Library + jsdom |
| E2E | Playwright, com **dois `browser.newContext()`** (sessões isoladas), contra a API servindo a SPA |

Rastreabilidade: `[Trait("AC","AC-…")]` no .NET e o ID no título do teste no Vitest e no Playwright. Detalhes em SPEC-TEST.
