# ADR-009: Idempotency-Key por comando

**Status:** Aceito

## Decisão
- Header `Idempotency-Key` (UUID) obrigatório em mutações de domínio. A tabela `idempotency_keys(user_id, key)` guarda `request_hash` (SHA-256 de método + rota + corpo), `status_code`, `response_body` e `created_at`.
- Consulta antes de executar: mesma chave e mesmo hash → replay da resposta. Mesma chave com hash diferente → 422 `IDEMPOTENCY_KEY_REUSED`.
- A chave é **inserida na mesma transação do comando**. Corrida entre duas requisições com a mesma chave: uma faz commit e a outra viola a unicidade, faz rollback e devolve o replay da resposta gravada.
- A chave vira o `commandId` dos eventos (eco para o cliente originador).
- Limpeza de chaves com mais de 24h por job periódico.

## Consequências
+ Retries seguros depois de perda de conexão (UF-08).
