# ADR-007: Sem Redis no MVP

**Status:** Aceito

## Decisão
Instância única: grupos SignalR em memória, presença em memória atrás de `IPresenceStore`, e outbox no próprio PostgreSQL.

## Evolução para N instâncias (documentada, não implementada no MVP)
1. Backplane `AddStackExchangeRedis` (ou Azure SignalR Service).
2. `RedisPresenceStore` (hash por projeto, TTL por conexão).
3. `ConnectionRegistry` (usado na revogação) passa a operar via backplane: `Clients.User(id)` + `Groups.RemoveFromGroupAsync`, executado em cada nó por mensagem de controle.
4. Dispatcher do outbox com `pg_try_advisory_lock` (um nó ativo por vez, para preservar a ordem por projeto), e o sinal in-process é substituído por `LISTEN/NOTIFY` (conexão direta, sem PgBouncer em modo transaction).
5. Sticky sessions só se houver fallback para long polling.

## Consequências
+ Menos uma peça para rodar localmente e no plano gratuito.
− Reiniciar a instância zera a presença (reconstruída pelos re-joins).
