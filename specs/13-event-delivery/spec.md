# SPEC-EVT: Entrega de Eventos e Recuperação

| Campo | Valor |
|---|---|
| ID | SPEC-EVT |
| Status | Aprovada (Fase D) |
| Depende de | ADR-008, SPEC-RT |
| Última atualização | 2026-12-15 |

## 1. Pipeline
```
Comando (tx) ─INSERT project_events(status=pending)─▶ COMMIT ─signal─▶ OutboxDispatcher
OutboxDispatcher: loop {
  espera sinal ou 1 s
  SELECT * FROM project_events WHERE status='pending' AND next_attempt_at<=now()
    ORDER BY project_id, seq LIMIT 200 FOR UPDATE SKIP LOCKED   (numa transação curta)
  para cada projeto, em ordem de seq:
     se um evento anterior do projeto falhou neste ciclo → pula (preserva a ordem)
     publish(event) → Group(project:p).SendAsync("event", envelope)
     notificações do evento → Clients.User(u).SendAsync("notification", dto)
     ok   → status=published, published_at=now
     erro → attempts++, next_attempt_at=now+backoff(attempts), last_error
            attempts ≥ 10 → status=dead_letter (métrica + log de erro)
  COMMIT
}
```
**Backoff:** `min(2^attempts, 300) s × (0.8..1.2)`.
**Replay administrativo:** `POST /api/admin/outbox/{projectId}/{seq}/replay` (só disponível com `Admin:Enabled=true`, usado em operação) volta `status=pending, attempts=0`.

## 2. Garantias
| Garantia | Mecanismo |
|---|---|
| Atomicidade domínio ↔ evento | mesma transação |
| Ordem por projeto | `seq` + dispatcher que respeita a ordem (um evento só sai se não houver evento anterior `pending` do mesmo projeto, inclusive em backoff) + cliente que aplica em ordem. Um evento em `dead_letter` **não** bloqueia os seguintes: o cliente vê a lacuna de `seq` e recupera via `GET /events` (que serve o log independentemente do status de publicação). |
| Sem perda | evento persistido; retry; catch-up por seq no cliente |
| Sem duplicação efetiva | deduplicação por seq no cliente; notificações deduplicadas por id |
| Sobrevive a restart | os pendentes são lidos na subida |

## 3. Recuperação no cliente
Algoritmo (por projeto aberto):
```
state: lastAppliedSeq L, buffer B (ordenado por seq), recovering: bool
onEvent(e):
  if e.seq <= L: drop
  B.add(e); drain()
drain():
  while B.min.seq == L+1: apply(B.popMin()); L++
  if B not empty and not recovering: schedule gapTimer(2s) → recover()
recover():
  recovering = true
  loop: GET events?afterSeq=L → aplica cada um com seq == L+1 (o restante entra em B) ; até hasMore=false
  410 → refetch do snapshot → L = snapshot.seq ; B.dropWhere(seq <= L)
  recovering=false; drain()
onReconnected(): JoinProject → currentSeq S; if S > L → recover()
```

## 4. Cenários de falha e testes
| Cenário | Teste |
|---|---|
| Publisher falha 3 vezes e depois funciona | integração: `FaultyPublisher`; o evento é entregue uma vez, `attempts=3`, a ordem é preservada |
| Publisher sempre falha | dead_letter depois de 10 tentativas (backoff acelerado no teste via opções) |
| Crash antes do commit | nenhum evento existe (rollback) |
| Crash depois do commit e antes da publicação | ao reiniciar o host, o evento é publicado |
| Cliente perde o evento N | hub: o cliente vê N+1 e recupera N via HTTP |
| Retenção expirada | 410 → snapshot |

## 5. Critérios de aceite
- **AC-EVT-001:** cada commit de comando com mudança efetiva gera exatamente os eventos especificados, com seq consecutivos.
- **AC-EVT-002:** com uma falha injetada no evento seq=5 do projeto P, os eventos 6+ de P não são publicados antes do 5. Eventos de outro projeto Q seguem normalmente.
- **AC-EVT-003:** depois de 10 falhas, `status=dead_letter` e a métrica é incrementada.
- **AC-EVT-004:** um evento pendente no momento do shutdown é publicado depois do restart.
- **AC-EVT-005:** `GET /events?afterSeq=` retorna os eventos em ordem, paginados, idênticos (mesmo `eventId`) aos publicados ao vivo.

## 6. Histórico
| Data | Mudança |
|---|---|
| 2026-12-15 | Criação (Fase D) |
