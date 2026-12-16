# Matriz de Rastreabilidade

> **Gerada** por `node scripts/traceability.mjs` — não editar à mão. FR → spec → AC → tarefas do plano (pela tag de spec) → testes que citam o FR/AC (inclusive intervalos como `FR-SRCH-004..006`).
> "Implementado" sem teste direto significa que a cobertura vem de testes por spec (seção abaixo) ou por fluxo E2E, sem citação explícita do ID.

| FR | Spec | Critérios de aceite | Tarefas | Testes que citam | Status |
|---|---|---|---|---|---|
| FR-X-001 | SPEC-FR | — | — | — | Especificado |
| FR-X-002 | SPEC-FR | — | — | — | Especificado |
| FR-X-003 | SPEC-FR | — | — | — | Especificado |
| FR-X-004 | SPEC-FR | — | — | `api.test.ts` | Testado (tarefa parcial) |
| FR-X-005 | SPEC-FR | — | — | — | Especificado |
| FR-X-006 | SPEC-FR | — | — | — | Especificado |
| FR-X-007 | SPEC-FR | — | — | — | Especificado |
| FR-X-008 | SPEC-FR | — | — | — | Especificado |
| FR-X-009 | SPEC-FR | — | — | — | Especificado |
| FR-X-010 | SPEC-FR | — | — | — | Especificado |
| FR-X-011 | SPEC-FR | — | — | — | Especificado |
| FR-AUTH-001 | SPEC-AUTH | AC-AUTH-001.1, AC-AUTH-001.2 | T-010✅ T-012✅ T-030🟡 T-032✅ | `SignupPage.test.tsx` | Testado (tarefa parcial) |
| FR-AUTH-002 | SPEC-AUTH | AC-AUTH-002.1 | T-010✅ T-012✅ T-030🟡 T-032✅ | — | Parcial |
| FR-AUTH-003 | SPEC-AUTH | AC-AUTH-003.1 | T-010✅ T-012✅ T-030🟡 T-032✅ | `PasswordPolicyApiTests.cs`, `PasswordPolicyTests.cs` | Testado (tarefa parcial) |
| FR-AUTH-004 | SPEC-AUTH | AC-AUTH-004.1, AC-AUTH-004.2 | T-010✅ T-012✅ T-030🟡 T-032✅ | — | Parcial |
| FR-AUTH-005 | SPEC-AUTH | AC-AUTH-005.1 | T-010✅ T-012✅ T-030🟡 T-032✅ | — | Parcial |
| FR-AUTH-006 | SPEC-AUTH | AC-AUTH-006.1 | T-010✅ T-012✅ T-030🟡 T-032✅ | — | Parcial |
| FR-AUTH-007 | SPEC-AUTH | AC-AUTH-007.1 | T-010✅ T-012✅ T-030🟡 T-032✅ | — | Parcial |
| FR-AUTH-008 | SPEC-AUTH | AC-AUTH-008.1 | T-010✅ T-012✅ T-030🟡 T-032✅ | — | Parcial |
| FR-AUTH-009 | SPEC-AUTH | AC-AUTH-009.1 | T-010✅ T-012✅ T-030🟡 T-032✅ | — | Parcial |
| FR-AUTH-010 | SPEC-AUTH | AC-AUTH-010.1, AC-AUTH-010.2, AC-AUTH-010.3, AC-AUTH-010.4 | T-010✅ T-012✅ T-030🟡 T-032✅ | `RolesAndRulesTests.cs` | Testado (tarefa parcial) |
| FR-AUTH-011 | SPEC-AUTH | AC-AUTH-011.1, AC-AUTH-011.2 | T-010✅ T-012✅ T-030🟡 T-032✅ | — | Parcial |
| FR-AUTH-012 | SPEC-AUTH | AC-AUTH-012.1 | T-010✅ T-012✅ T-030🟡 T-032✅ | — | Parcial |
| FR-ORG-001 | SPEC-ORG | AC-ORG-001.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-ORG-002 | SPEC-ORG | AC-ORG-002.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-ORG-003 | SPEC-ORG | AC-ORG-003.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-ORG-004 | SPEC-ORG | AC-ORG-004.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-ORG-005 | SPEC-ORG | AC-ORG-005.1 | T-016✅ T-030🟡 T-031🟡 | `RolesAndRulesTests.cs` | Testado (tarefa parcial) |
| FR-ORG-006 | SPEC-ORG | AC-ORG-006.1, AC-ORG-006.2 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-ORG-007 | SPEC-ORG | AC-ORG-007.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-ORG-008 | SPEC-ORG | AC-ORG-008.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-ORG-009 | SPEC-ORG | AC-ORG-009.1, AC-ORG-009.2, AC-ORG-009.3 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-ORG-010 | SPEC-ORG | AC-ORG-010.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-ORG-011 | SPEC-ORG | AC-ORG-011.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-ORG-012 | SPEC-ORG | AC-ORG-012.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-PROJ-001 | SPEC-ORG | AC-PROJ-001.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-PROJ-002 | SPEC-ORG | AC-PROJ-002.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-PROJ-003 | SPEC-ORG | AC-PROJ-003.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-PROJ-004 | SPEC-ORG | AC-PROJ-004.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-PROJ-005 | SPEC-ORG | AC-PROJ-005.1, AC-PROJ-005.2 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-PROJ-006 | SPEC-ORG | AC-PROJ-006.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-PROJ-007 | SPEC-ORG | AC-PROJ-007.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-PROJ-008 | SPEC-ORG | AC-PROJ-008.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-PROJ-009 | SPEC-ORG | AC-PROJ-009.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-PROJ-010 | SPEC-ORG | AC-PROJ-010.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-PROJ-011 | SPEC-ORG | AC-PROJ-011.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-PROJ-012 | SPEC-ORG | AC-PROJ-012.1 | T-016✅ T-030🟡 T-031🟡 | — | Parcial |
| FR-BOARD-001 | SPEC-BOARD | AC-BOARD-001.1 | T-016✅ T-040🟡 | — | Parcial |
| FR-BOARD-002 | SPEC-BOARD | AC-BOARD-002.1 | T-016✅ T-040🟡 | — | Parcial |
| FR-BOARD-003 | SPEC-BOARD | AC-BOARD-003.1 | T-016✅ T-040🟡 | — | Parcial |
| FR-BOARD-004 | SPEC-BOARD | AC-BOARD-004.1 | T-016✅ T-040🟡 | — | Parcial |
| FR-BOARD-005 | SPEC-BOARD | AC-BOARD-005.1 | T-016✅ T-040🟡 | — | Parcial |
| FR-BOARD-006 | SPEC-BOARD | AC-BOARD-006.1, AC-BOARD-006.2 | T-016✅ T-040🟡 | — | Parcial |
| FR-COL-001 | SPEC-BOARD | AC-COL-001.1, AC-COL-001.2 | T-016✅ T-040🟡 | — | Parcial |
| FR-COL-002 | SPEC-BOARD | AC-COL-002.1 | T-016✅ T-040🟡 | — | Parcial |
| FR-COL-003 | SPEC-BOARD | AC-COL-003.1, AC-COL-003.2, AC-COL-003.3 | T-016✅ T-040🟡 | `RankTests.cs` | Testado (tarefa parcial) |
| FR-COL-004 | SPEC-BOARD | AC-COL-004.1 | T-016✅ T-040🟡 | — | Parcial |
| FR-COL-005 | SPEC-BOARD | AC-COL-005.1 | T-016✅ T-040🟡 | — | Parcial |
| FR-COL-006 | SPEC-BOARD | AC-COL-006.1, AC-COL-006.2 | T-016✅ T-040🟡 | — | Parcial |
| FR-COL-007 | SPEC-BOARD | AC-COL-007.1 | T-016✅ T-040🟡 | — | Parcial |
| FR-COL-008 | SPEC-BOARD | AC-COL-008.1 | T-016✅ T-040🟡 | — | Parcial |
| FR-TASK-001 | SPEC-TASK | AC-TASK-001.1, AC-TASK-001.2 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-TASK-002 | SPEC-TASK | AC-TASK-002.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-TASK-003 | SPEC-TASK | AC-TASK-003.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-TASK-004 | SPEC-TASK | AC-TASK-004.1, AC-TASK-004.2, AC-TASK-004.3, AC-TASK-004.4, AC-TASK-004.5 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | `ConflictDetectorTests.cs` | Testado (tarefa parcial) |
| FR-TASK-005 | SPEC-TASK | AC-TASK-005.1, AC-TASK-005.2, AC-TASK-005.3 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-TASK-006 | SPEC-TASK | AC-TASK-006.1, AC-TASK-006.2, AC-TASK-006.3, AC-TASK-006.4, AC-TASK-006.5, AC-TASK-006.6 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | `ConflictDetectorTests.cs` | Testado (tarefa parcial) |
| FR-TASK-007 | SPEC-TASK | AC-TASK-007.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-TASK-008 | SPEC-TASK | AC-TASK-008.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-TASK-009 | SPEC-TASK | AC-TASK-009.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-TASK-010 | SPEC-TASK | AC-TASK-010.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-TASK-011 | SPEC-TASK | AC-TASK-011.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-TASK-012 | SPEC-TASK | AC-TASK-012.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-TASK-013 | SPEC-TASK | AC-TASK-013.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-TASK-014 | SPEC-TASK | AC-TASK-014.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-TASK-015 | SPEC-TASK | AC-TASK-015.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-CMT-001 | SPEC-TASK | AC-CMT-001.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-CMT-002 | SPEC-TASK | AC-CMT-002.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | `RolesAndRulesTests.cs` | Testado (tarefa parcial) |
| FR-CMT-003 | SPEC-TASK | AC-CMT-003.1, AC-CMT-003.2 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-CMT-004 | SPEC-TASK | AC-CMT-004.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-CMT-005 | SPEC-TASK | AC-CMT-005.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-CMT-006 | SPEC-TASK | AC-CMT-006.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-ACT-001 | SPEC-TASK | AC-ACT-001.1, AC-ACT-001.2 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-ACT-002 | SPEC-TASK | AC-ACT-002.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-ACT-003 | SPEC-TASK | AC-ACT-003.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-ACT-004 | SPEC-TASK | AC-ACT-004.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-SRCH-001 | SPEC-TASK | AC-SRCH-001.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-SRCH-002 | SPEC-TASK | AC-SRCH-002.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-SRCH-003 | SPEC-TASK | AC-SRCH-003.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | — | Parcial |
| FR-SRCH-004 | SPEC-TASK | AC-SRCH-004.1, AC-SRCH-004.2, AC-SRCH-004.3 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | `SearchTests.cs` | Testado (tarefa parcial) |
| FR-SRCH-005 | SPEC-TASK | AC-SRCH-005.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | `SearchTests.cs` | Testado (tarefa parcial) |
| FR-SRCH-006 | SPEC-TASK | AC-SRCH-006.1 | T-016✅ T-017✅ T-041🟡 T-042🟡 T-050🟡 | `SearchTests.cs` | Testado (tarefa parcial) |
| FR-RT-001 | SPEC-FR | AC-RT-001.1 | — | — | Especificado |
| FR-RT-002 | SPEC-FR | AC-RT-002.1 | — | — | Especificado |
| FR-RT-003 | SPEC-FR | AC-RT-003.1 | — | — | Especificado |
| FR-RT-004 | SPEC-FR | AC-RT-004.1 | — | — | Especificado |
| FR-RT-005 | SPEC-FR | AC-RT-005.1 | — | `sequencer.test.ts` | Testado (tarefa parcial) |
| FR-RT-006 | SPEC-FR | AC-RT-006.1 | — | `sequencer.test.ts` | Testado (tarefa parcial) |
| FR-RT-007 | SPEC-FR | AC-RT-007.1 | — | `sequencer.test.ts` | Testado (tarefa parcial) |
| FR-RT-008 | SPEC-FR | AC-RT-008.1, AC-RT-008.2, AC-RT-008.3 | — | — | Especificado |
| FR-RT-009 | SPEC-FR | AC-RT-009.1 | — | — | Especificado |
| FR-RT-010 | SPEC-FR | AC-RT-010.1 | — | — | Especificado |
| FR-RT-011 | SPEC-FR | AC-RT-011.1 | — | — | Especificado |
| FR-RT-012 | SPEC-FR | AC-RT-012.1 | — | — | Especificado |
| FR-RT-013 | SPEC-FR | AC-RT-013.1 | — | — | Especificado |
| FR-RT-014 | SPEC-FR | AC-RT-014.1 | — | — | Especificado |
| FR-RT-015 | SPEC-FR | AC-RT-015.1 | — | — | Especificado |
| FR-RT-016 | SPEC-FR | AC-RT-016.1 | — | — | Especificado |
| FR-PRES-001 | SPEC-PRES | AC-PRES-001.1 | T-060✅ | — | Implementado |
| FR-PRES-002 | SPEC-PRES | AC-PRES-002.1 | T-060✅ | — | Implementado |
| FR-PRES-003 | SPEC-PRES | AC-PRES-003.1, AC-PRES-003.2 | T-060✅ | — | Implementado |
| FR-PRES-004 | SPEC-PRES | AC-PRES-004.1 | T-060✅ | — | Implementado |
| FR-PRES-005 | SPEC-PRES | AC-PRES-005.1, AC-PRES-005.2 | T-060✅ | — | Implementado |
| FR-PRES-006 | SPEC-PRES | AC-PRES-006.1 | T-060✅ | — | Implementado |
| FR-PRES-007 | SPEC-PRES | AC-PRES-007.1 | T-060✅ | — | Implementado |
| FR-PRES-008 | SPEC-PRES | AC-PRES-008.1 | T-060✅ | — | Implementado |
| FR-NOTIF-001 | SPEC-NOTIF | AC-NOTIF-001.1, AC-NOTIF-001.2, AC-NOTIF-001.3 | T-051✅ | `RolesAndRulesTests.cs` | Implementado e testado |
| FR-NOTIF-002 | SPEC-NOTIF | AC-NOTIF-002.1, AC-NOTIF-002.2 | T-051✅ | — | Implementado |
| FR-NOTIF-003 | SPEC-NOTIF | AC-NOTIF-003.1 | T-051✅ | — | Implementado |
| FR-NOTIF-004 | SPEC-NOTIF | AC-NOTIF-004.1 | T-051✅ | — | Implementado |
| FR-NOTIF-005 | SPEC-NOTIF | AC-NOTIF-005.1 | T-051✅ | — | Implementado |
| FR-NOTIF-006 | SPEC-NOTIF | AC-NOTIF-006.1 | T-051✅ | — | Implementado |
| FR-NOTIF-007 | SPEC-NOTIF | AC-NOTIF-007.1 | T-051✅ | — | Implementado |
| FR-NOTIF-008 | SPEC-NOTIF | AC-NOTIF-008.1 | T-051✅ | — | Implementado |

## Resumo

- Especificado: 23
- Testado (tarefa parcial): 15
- Parcial: 70
- Implementado: 15
- Implementado e testado: 1

## Cobertura por spec (arquivos de teste que citam a spec)

| Spec | Testes |
|---|---|
| SPEC-AUTH | `backend/tests/Syncora.Api.Tests/AuthorizationTests.cs` |
| SPEC-CONC | `backend/tests/Syncora.Api.Tests/ConcurrencyTests.cs` |
| SPEC-EVT | `backend/tests/Syncora.Api.Tests/Infrastructure/SyncoraFactory.cs`<br>`backend/tests/Syncora.Api.Tests/OutboxTests.cs` |
| SPEC-PRES | `frontend/e2e/collaboration.spec.ts` |
| SPEC-RT | `backend/tests/Syncora.Api.Tests/ContractAndArchitectureTests.cs`<br>`backend/tests/Syncora.Api.Tests/RealtimeTests.cs` |
| SPEC-TEST | `backend/tests/Syncora.Api.Tests/Infrastructure/TestUser.cs`<br>`frontend/e2e/collaboration.spec.ts` |
