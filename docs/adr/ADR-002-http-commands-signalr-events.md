# ADR-002: Comandos via HTTP, eventos via SignalR

**Status:** Aceito

## Decisão
Todas as mutações são endpoints REST (Minimal APIs). O hub `/hubs/collab` serve só para: entrar e sair de grupos, presença e viewers, heartbeat, e push server → client de eventos, notificações e mensagens de controle.

## Consequências
+ Status HTTP semânticos (409/412/422/403/429), `Idempotency-Key`, rate limiting nativo, OpenAPI, testes simples com `HttpClient`.
+ O hub fica pequeno e fácil de autorizar.
− Um round-trip HTTP a mais que uma invocação no hub. Irrelevante com UI otimista.

## Alternativas
Mutações via `hub.InvokeAsync`: exigiria reimplementar idempotência, códigos de erro, rate limiting e documentação.
