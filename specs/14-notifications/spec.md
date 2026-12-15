# SPEC-NOTIF: Notificações

| Campo | Valor |
|---|---|
| ID | SPEC-NOTIF |
| Status | Em revisão |
| Depende de | SPEC-TASK, SPEC-ORG, ADR-008 |
| Última atualização | 2026-12-15 |

## 1. Objetivo
Avisar o usuário, em tempo real e em qualquer tela, sobre eventos que exigem a atenção dele, com um histórico persistente de notificações lidas e não lidas.

## 2. Escopo
**Dentro:** notificações in-app persistidas, push em tempo real pelo canal do usuário, contador de não lidas, marcar como lida, navegação até a origem.
**Fora (MVP):** e-mail, push do navegador (Web Push), preferências por tipo, resumo diário, lembretes de prazo agendados.

## 3. Atores
Destinatário (usuário), Sistema (gera as notificações a partir de eventos de domínio).

## 4. Requisitos funcionais
| ID | Requisito | Prior. |
|---|---|---|
| FR-NOTIF-001 | O sistema gera notificações dos tipos da §6.1 a partir de eventos de domínio. | MVP |
| FR-NOTIF-002 | A notificação é entregue em tempo real ao destinatário, em qualquer página do app e em todas as abas dele. | MVP |
| FR-NOTIF-003 | O sino no cabeçalho mostra o contador de não lidas (até "99+"). | MVP |
| FR-NOTIF-004 | A central lista as notificações (as mais recentes primeiro, paginadas, com filtro "não lidas"). | MVP |
| FR-NOTIF-005 | Ao clicar numa notificação, ela é marcada como lida e o usuário vai até a origem (tarefa ou comentário). | MVP |
| FR-NOTIF-006 | O usuário marca uma notificação ou todas como lidas. A leitura sincroniza entre as abas dele em tempo real. | MVP |
| FR-NOTIF-007 | Uma notificação nova mostra um toast discreto (não modal, com `aria-live="polite"`) que some sozinho. | MVP |
| FR-NOTIF-008 | Depois de uma reconexão, o contador e a lista são reconciliados com o servidor (sem depender dos eventos perdidos). | MVP |

## 5. NFR específicos
- A notificação chega ao destinatário em p95 < 1 s depois do commit do evento de origem (NFR-PERF-002).
- Entrega confiável: geração na mesma transação do evento de origem e publicação via outbox (NFR-REL-002).

## 6. Regras de negócio

### 6.1 Tipos e gatilhos
| Tipo | Gatilho | Destinatários |
|---|---|---|
| `Mentioned` | `CommentAdded`/`CommentEdited` com menções novas válidas | usuários mencionados |
| `TaskAssigned` | `TaskAssigneesChanged` (adição) | o novo responsável |
| `CommentOnAssignedTask` | `CommentAdded` | responsáveis pela tarefa |
| `AddedToProject` | `MemberJoinedProject` (por adição direta ou por convite) | o membro adicionado |

| ID | Regra |
|---|---|
| BR-NOTIF-001 | Ninguém é notificado pelas **próprias** ações (o ator é excluído dos destinatários). |
| BR-NOTIF-002 | **Deduplicação por evento de origem:** um mesmo evento gera no máximo 1 notificação por destinatário. Se houver mais de um tipo aplicável, vale a prioridade `Mentioned` > `TaskAssigned` > `CommentOnAssignedTask`. |
| BR-NOTIF-003 | A notificação é criada **na mesma transação** do evento de origem, com `UNIQUE(event_id, user_id)` para garantir idempotência. |
| BR-NOTIF-004 | O destinatário precisa ter papel efetivo no projeto no momento da criação. Se perder o acesso depois, as notificações daquele projeto ficam ocultas da lista e do contador, e a navegação até a origem retorna 404. |
| BR-NOTIF-005 | O conteúdo é um snapshot mínimo (ator, título da tarefa, chave, trecho de até 140 caracteres do comentário) para renderizar sem joins. A navegação sempre busca o estado atual. |
| BR-NOTIF-006 | Retenção: lidas por 90 dias, não lidas por 180 dias (job de limpeza). |
| BR-NOTIF-007 | Marcar como lida é idempotente. "Marcar todas" afeta as notificações criadas até o instante do request (`upTo` = o horário de corte do cliente), para não marcar uma que chegou depois do clique. |
| BR-NOTIF-008 | A comentário excluído antes da leitura: a notificação permanece, mas leva à tarefa com o aviso "comentário removido". |

## 7. Fluxos
- Principal: UF-10.
- **Alternativo:** destinatário offline. A notificação fica persistida e aparece no contador no próximo login ou reconexão (FR-NOTIF-008).

## 8. Critérios de aceite
- **AC-NOTIF-001.1:** *Dado* que Ana menciona Bruno num comentário, *quando* o comentário é commitado, *então* existe exatamente 1 notificação `Mentioned` para Bruno, referenciando o `eventId` de origem.
- **AC-NOTIF-001.2:** *Dado* que Ana atribui Ana mesma, *quando* a atribuição acontece, *então* nenhuma notificação é criada.
- **AC-NOTIF-001.3:** *Dado* Bruno responsável pela tarefa e mencionado num comentário nela, *quando* o comentário é postado, *então* ele recebe 1 notificação, do tipo `Mentioned`.
- **AC-NOTIF-002.1:** *Dado* Bruno com 2 abas abertas em páginas diferentes (inclusive fora do projeto), *quando* é mencionado, *então* as duas abas mostram o contador +1 e um toast.
- **AC-NOTIF-002.2:** *Dado* Carla, membro do projeto mas não mencionada, *quando* o comentário é postado, *então* Carla não recebe nenhuma notificação pelo canal do usuário.
- **AC-NOTIF-003.1:** *Dado* uma falha simulada na primeira tentativa de publicação, *quando* o retry acontece, *então* Bruno recebe a notificação exatamente uma vez (sem duplicata na UI).
- **AC-NOTIF-005.1:** *Dado* uma notificação não lida, *quando* Bruno clica nela, *então* abre a tarefa no comentário de origem e o contador diminui em todas as abas dele.
- **AC-NOTIF-006.1:** *Dado* 3 não lidas e uma 4ª que chega 1 s depois do clique em "marcar todas", *quando* o request é processado, *então* as 3 ficam lidas e a 4ª continua não lida.
- **AC-NOTIF-004.1:** *Dado* Bruno removido do projeto P, *quando* ele abre a central, *então* as notificações de P não aparecem e o contador as desconsidera.
- **AC-NOTIF-007.1:** *Dado* uma notificação nova, *quando* ela chega, *então* um toast não modal aparece numa região `aria-live="polite"`, não rouba o foco e some em cerca de 6 s (pausa no hover ou no foco).
- **AC-NOTIF-008.1:** *Dado* Bruno desconectado enquanto recebe 2 menções, *quando* ele reconecta, *então* o contador mostra +2 sem reload.

## 9. Contratos (resumo)
| Método | Rota | Notas |
|---|---|---|
| GET | `/api/notifications?unread=&cursor=&limit=` | do usuário autenticado |
| GET | `/api/notifications/unread-count` | |
| POST | `/api/notifications/{id}/read` | idempotente |
| POST | `/api/notifications/read-all` | `{ upTo: timestamp }` |

**Eventos (canal `user:{userId}`):** `NotificationCreated { notification }`, `NotificationsRead { ids? , upTo? }`. Ficam fora do seq do projeto, e a recuperação é feita por refetch (FR-NOTIF-008).

## 10. Cenários de falha
| Cenário | Comportamento |
|---|---|
| Falha ao publicar no canal do usuário | Retry do outbox. O cliente deduplica pelo `notification.id`. |
| Dead letter de uma notificação | Ela continua persistida e visível no próximo refetch. Gera métrica e alerta. |
| Volume alto (comentário que menciona 20 pessoas) | 20 linhas na transação, dentro do limite BR-CMT-002. |

## 11. Autorização
Cada usuário só lê e altera as próprias notificações (filtro por `userId` da sessão, nunca vindo de parâmetro). O id de uma notificação de outra pessoa → 404.

## 12. Estratégia de testes
| Nível | Cobertura |
|---|---|
| Unitário | Resolução de destinatários e prioridade de tipos (BR-NOTIF-001/002), tabela de casos. |
| Integração | Criação na mesma transação, unicidade `(event_id, user_id)`, `read-all` com `upTo`, ocultação após revogação. |
| Hub | Entrega em várias abas, não entrega a não destinatários, retry sem duplicata. |
| Frontend | Sino, contador, toast (a11y), reconciliação depois da reconexão. |
| E2E | UF-10. |

## 13. Dependências e riscos
- Depende de SPEC-TASK (comentários e menções), SPEC-EVT (outbox).
- Risco: ruído de notificações. Preferências por tipo ficam como evolução.

## 14. Histórico
| Data | Mudança |
|---|---|
| 2026-12-15 | Criação (Fase B) |
