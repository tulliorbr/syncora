# Specs do Syncora (Spec-Driven Development)

As specs são a **fonte de verdade** do comportamento esperado. O código e os testes derivam delas, e qualquer mudança de comportamento começa por uma mudança de spec.

## Fluxo

```
spec.md (o quê / por quê)  →  plan (como, Fase C/D/E)  →  tasks.md (T-NNN)  →  código  →  testes (citam AC)
```

## Ciclo de vida de uma spec

`Rascunho` → `Em revisão` → `Aprovada` → `Implementando` → `Implementada` (todos os ACs com teste passando) → `Obsoleta`

Mudanças em spec `Aprovada` ou posterior precisam de uma entrada no **Histórico** da própria spec.

## Convenções de ID

| Artefato | Formato | Exemplo |
|---|---|---|
| Spec | `SPEC-<ÁREA>` | `SPEC-TASK` |
| Requisito funcional | `FR-<ÁREA>-NNN` | `FR-TASK-012` |
| Requisito não funcional | `NFR-<CAT>-NNN` | `NFR-PERF-002` |
| Regra de negócio | `BR-<ÁREA>-NNN` | `BR-COL-003` |
| Critério de aceite | `AC-<ÁREA>-NNN.n` (n-ésimo AC do requisito) | `AC-TASK-012.2` |
| Fluxo de usuário | `UF-NN` | `UF-07` |
| Tarefa de implementação | `T-NNN` | `T-041` |
| Decisão arquitetural | `ADR-NNN` | `ADR-005` |

**Áreas funcionais:** `AUTH`, `ORG`, `PROJ`, `BOARD`, `COL`, `TASK`, `CMT`, `ACT`, `SRCH`, `RT`, `PRES`, `NOTIF`, `X` (transversal).
**Categorias NFR:** `PERF`, `CAP`, `REL`, `SEC`, `PRIV`, `A11Y`, `UX`, `OBS`, `MAINT`, `PORT`, `COMP`.

## Rastreabilidade

- Testes referenciam ACs: no .NET com `[Trait("AC", "AC-TASK-012.2")]`, no Vitest e no Playwright com o ID no nome do teste (`test('AC-TASK-012.2 …')`).
- Commits e PRs citam `T-NNN` e, quando aplicável, `FR-…`.
- `traceability.md` contém a matriz **requisito → spec → tarefa → código → teste**. A partir da Fase F ela será **gerada por script** (varredura de IDs em specs, testes e histórico git), e o CI falha se um FR `Aprovado` com AC não tiver teste quando a spec estiver `Implementada`.

## Mapa

| Pasta | ID | Status |
|---|---|---|
| [00-discovery](00-discovery/discovery.md) | SPEC-DISC | Aprovada |
| [00-product-overview](00-product-overview/spec.md) | SPEC-PRD | Em revisão |
| [01-user-flows](01-user-flows/spec.md) | SPEC-FLOW | Em revisão |
| [02-functional-requirements](02-functional-requirements/spec.md) | SPEC-FR | Em revisão |
| [03-non-functional-requirements](03-non-functional-requirements/spec.md) | SPEC-NFR | Em revisão |
| 04-architecture | SPEC-ARCH | Fase C |
| 05-data-model | SPEC-DATA | Fase C |
| [06-authentication-and-authorization](06-authentication-and-authorization/spec.md) | SPEC-AUTH | Em revisão |
| [07-organizations-and-projects](07-organizations-and-projects/spec.md) | SPEC-ORG | Em revisão |
| [08-boards-and-columns](08-boards-and-columns/spec.md) | SPEC-BOARD | Em revisão |
| [09-tasks-and-comments](09-tasks-and-comments/spec.md) | SPEC-TASK | Em revisão |
| 10-realtime-protocol | SPEC-RT | Fase C (FRs de tempo real já estão em SPEC-FR §4) |
| [11-presence](11-presence/spec.md) | SPEC-PRES | Em revisão (parte funcional) |
| 12-concurrency | SPEC-CONC | Fase D |
| 13-event-delivery | SPEC-EVT | Fase D |
| [14-notifications](14-notifications/spec.md) | SPEC-NOTIF | Em revisão |
| 15-observability | SPEC-OBS | Fase C |
| 16-testing | SPEC-TEST | Fase D |
| 17-deployment | SPEC-DEPLOY | Fase E/I |

Template: [_templates/spec-template.md](_templates/spec-template.md)
