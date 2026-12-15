# SPEC-PRES: Presença e Visualizadores

| Campo | Valor |
|---|---|
| ID | SPEC-PRES |
| Status | Em revisão (parte funcional, Fase B). Protocolo e armazenamento na Fase C. |
| Depende de | SPEC-AUTH, ADR-007 |
| Última atualização | 2026-12-15 |

## 1. Objetivo
Mostrar quem está online no projeto e quem está vendo um quadro ou tarefa, com dados **efêmeros**: não persistidos, expiram por desconexão ou timeout e são entregues como best-effort.

## 2. Escopo
**Dentro:** online no projeto, viewers por quadro, viewers por tarefa, deduplicação de múltiplas abas, expiração.
**Fora (MVP):** status "ausente" por inatividade, modo invisível, indicador "digitando/editando" (pós-MVP opcional), cursores ao vivo.

## 3. Atores
Qualquer membro com papel efetivo (Viewers também aparecem e veem a presença).

## 4. Requisitos funcionais
| ID | Requisito | Prior. |
|---|---|---|
| FR-PRES-001 | O cabeçalho do projeto mostra os avatares dos membros conectados ao projeto (no máximo 5 + "+N", com a lista completa num popover). | MVP |
| FR-PRES-002 | O quadro mostra quem está **vendo aquele quadro**. | MVP |
| FR-PRES-003 | O detalhe da tarefa mostra quem está com **aquela tarefa aberta**. | MVP |
| FR-PRES-004 | Um usuário com várias abas ou dispositivos aparece uma única vez. Ele sai da presença só quando a última conexão sai. | MVP |
| FR-PRES-005 | A presença expira com o disconnect (após o período de carência BR-PRES-003) ou sem heartbeat dentro do TTL. | MVP |
| FR-PRES-006 | Ao entrar (ou reentrar) no projeto, o cliente recebe o snapshot completo da presença, e depois apenas os deltas. | MVP |
| FR-PRES-007 | O próprio usuário aparece na lista ("Você"). | MVP |
| FR-PRES-008 | A presença é removida imediatamente quando o acesso é revogado. | MVP |

## 5. NFR específicos
- A atualização de presença chega aos outros clientes em p95 < 1 s depois do join ou leave efetivo (NFR-PERF-002).
- A presença não gera escrita no banco (NFR-CAP-003).

## 6. Regras de negócio
| ID | Regra |
|---|---|
| BR-PRES-001 | Heartbeat do cliente a cada 15 s. TTL de 45 s sem heartbeat → a conexão é considerada morta e removida (cobre conexões "zumbis" que não dispararam o disconnect). |
| BR-PRES-002 | A chave de presença é `(projectId, userId)`, com o conjunto de `connectionId`s. O "viewing" é `(boardId | taskId, userId)`, com o mesmo critério. |
| BR-PRES-003 | **Carência de 10 s** antes de anunciar "offline" quando a última conexão cai. Uma reconexão ou reload dentro desse intervalo não gera flicker. |
| BR-PRES-004 | Uma conexão vê no máximo 1 quadro e 1 tarefa por vez. Trocar de quadro ou tarefa substitui o anterior. |
| BR-PRES-005 | Eventos de presença **não** têm `seq`, **não** passam pelo outbox e **não** são recuperados por catch-up. A fonte da verdade é o snapshot recebido no (re)join. |
| BR-PRES-006 | Os dados expostos são apenas `userId`, `displayName` e `avatarColor`. Sem e-mail. |
| BR-PRES-007 | Os eventos são enviados somente ao grupo do projeto (ou do quadro), com as mesmas regras de isolamento dos eventos de domínio. |

## 7. Fluxos
- Principal: UF-05, passos 1 e 2.
- **Alternativo:** a aba fica em background e o navegador congela os timers. Sem heartbeat por mais de 45 s, a conexão sai da presença. Ao voltar (`visibilitychange`), o cliente reconecta e reentra (snapshot novo).
- **Alternativo:** o servidor reinicia. Toda a presença em memória se perde. Os clientes reconectam, reentram e reconstroem a presença (aceitável para dados efêmeros).

## 8. Critérios de aceite
- **AC-PRES-001.1:** *Dado* A conectada ao projeto, *quando* B entra no projeto, *então* A vê B na lista em menos de 1 s e B recebe um snapshot com A e B.
- **AC-PRES-004.1:** *Dado* B com 2 abas abertas no projeto, *quando* B fecha uma delas, *então* B continua online para A. Quando fecha a segunda, B some para A após cerca de 10 s (carência).
- **AC-PRES-005.1:** *Dado* uma conexão de B que para de enviar heartbeat sem fechar o socket (simulado), *quando* o TTL de 45 s passa, *então* B some da presença de A.
- **AC-PRES-003.1:** *Dado* que A e B abrem a tarefa T, *quando* B fecha o detalhe, *então* A deixa de ver B como "vendo esta tarefa", mas ainda o vê online no projeto.
- **AC-PRES-003.2:** *Dado* B no quadro Q1, *quando* B troca para o quadro Q2, *então* B some dos viewers de Q1 e aparece nos de Q2.
- **AC-PRES-006.1:** *Dado* que B reconecta depois de uma queda, *quando* reentra no projeto, *então* recebe o snapshot de presença atual (incluindo quem entrou durante a queda).
- **AC-PRES-007.1:** *Dado* um usuário de outro projeto, *quando* ele está conectado, *então* nunca aparece na presença de P e não recebe a presença de P.
- **AC-PRES-008.1:** *Dado* B online em P, *quando* B é removido de P, *então* B some da presença de P imediatamente (sem carência).
- **AC-PRES-005.2:** *Dado* uma reconexão de B em menos de 10 s, *quando* A observa a lista, *então* B não pisca como offline.
- **AC-PRES-002.1:** *Dado* A no quadro Q1 e B no quadro Q2 do mesmo projeto, *quando* ambos observam, *então* cada um vê o outro como online no projeto, mas não como "vendo este quadro".

## 9. Contratos
Métodos de hub (detalhados em SPEC-RT): `JoinProject` → `{ presence: [...] }`, `ViewBoard(boardId)` / `ViewTask(taskId | null)` → `{ viewers: [...] }`, `Heartbeat()`.
Eventos server → client: `PresenceChanged { projectId, joined?: user, left?: userId }`, `ViewersChanged { scope: "board"|"task", id, viewers: [...] }`.

## 10. Cenários de falha
| Cenário | Comportamento |
|---|---|
| Disconnect não detectado (rede "meio aberta") | O TTL de heartbeat remove a conexão (BR-PRES-001). |
| Reinício do servidor | Presença reconstruída pelos re-joins. Lista vazia por alguns segundos é aceitável. |
| Multi-instância (pós-MVP) | `IPresenceStore` em Redis com TTL (ADR-007). Mesmo contrato. |
| Usuário com 50 abas | Limite de 10 conexões por usuário. A 11ª é recusada com motivo `too_many_connections` (NFR-SEC-007). |

## 11. Autorização
Só quem tem papel efetivo no projeto entra no grupo e, portanto, só essas pessoas veem e aparecem na presença. `ViewBoard` e `ViewTask` validam que o recurso pertence a um projeto em que a conexão já entrou.

## 12. Estratégia de testes
| Nível | Cobertura |
|---|---|
| Unitário | `PresenceTracker` com relógio falso (`TimeProvider`): várias conexões, carência, TTL, troca de quadro. |
| Hub | AC-PRES-001.1, 004.1, 005.1 (cliente que não envia heartbeat), 007.1, 008.1, com clientes SignalR reais. |
| Frontend | Componente de avatares (5 + N, a11y com `aria-label` listando nomes), store de presença com snapshot e deltas. |
| E2E | Avatares cruzados em UF-05. |

## 13. Dependências e riscos
- Risco: timers congelados em abas em background derrubam a presença sem necessidade. Mitigação: reconexão no `visibilitychange` e TTL tolerante.

## 14. Histórico
| Data | Mudança |
|---|---|
| 2026-12-15 | Criação (Fase B) |
