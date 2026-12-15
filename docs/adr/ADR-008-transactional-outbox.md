# ADR-008: Transactional outbox + log de eventos com seq por projeto

**Status:** Aceito

## Decisão
- A tabela `project_events` é **ao mesmo tempo outbox e log de recuperação**. PK `(project_id, seq)`, `event_id` único.
- O `seq` é atribuído dentro da transação do comando, com a linha do projeto bloqueada (ADR-015): `projects.event_seq += 1`. É monotônico e **sem lacunas por projeto**.
- Na mesma transação são gravadas: a mudança de domínio, o evento, a atividade (projeção síncrona), as notificações e a chave de idempotência.
- **Dispatcher** (`BackgroundService`, mesmo processo): acordado por sinal in-process depois do commit, com polling de fallback a cada 1 s. Lê os pendentes em ordem `(project_id, seq)` com `FOR UPDATE SKIP LOCKED`, publica no grupo `project:{id}` e, em seguida, as notificações ligadas ao evento em `user:{id}`.
- Falha: `attempts += 1`, `next_attempt_at = now + min(2^attempts s, 5 min) ± jitter`. Os eventos seguintes do **mesmo projeto** param nesse ciclo (preserva a ordem). Depois de 10 tentativas: `status = dead_letter`, métrica `syncora.outbox.dead_letters` e o endpoint admin `POST /api/admin/outbox/{projectId}/{seq}/replay`.
- Recuperação: `GET /api/projects/{id}/events?afterSeq=N&limit=500`. Retenção de 30 dias. Abaixo do mínimo retido → 410.

## Semântica
SignalR é at-most-once por conexão. Com seq + catch-up + deduplicação no cliente → **at-least-once com efeito exactly-once**.

## Consequências
+ Impossível publicar sem persistir, ou persistir sem (eventualmente) publicar.
+ Detecção de lacunas no cliente.
− Escritas serializadas por projeto (ADR-015).
