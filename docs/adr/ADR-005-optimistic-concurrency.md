# ADR-005: Concorrência otimista com detecção por grupo de campos (sem CRDT/OT)

**Status:** Aceito (refinado na Fase B, decisão B-02)

## Contexto
No Kanban, as operações são discretas (mover, renomear, atribuir, comentar). Não há edição simultânea caractere a caractere. Uma versão única por entidade geraria falsos conflitos (um move invalidando uma edição de descrição).

## Decisão
- A entidade tem `version` (incrementada a cada mutação), usada para ordenar, gerar o ETag e descartar eventos obsoletos.
- A tarefa tem a versão da última alteração de cada grupo: `title_version`, `description_version`, `priority_version`, `due_date_version`, `position_version`.
- O cliente envia `baseVersion`. Há **conflito somente se um grupo enviado tiver `*_version > baseVersion`** → 409 `VERSION_CONFLICT` com `conflictingFields` e o estado atual.
- Responsáveis e etiquetas: operações de conjunto idempotentes, sem conflito. Comentários: append-only. Arquivar: vence edições (as edições recebem `TASK_ARCHIVED`).
- Colunas e quadros: versão única (poucos campos e baixa concorrência).
- Resolução: explícita pelo usuário (manter o meu / descartar). Sem merge automático de texto.

## Consequências
+ Conflitos só quando são reais. Duplicação de tarefa é impossível (uma linha por tarefa).
− Mais colunas e lógica, isoladas em `TaskFieldVersions` (domínio puro, testado por tabela).

## Alternativas
CRDT (Yjs) ou OT: complexidade desproporcional ao domínio. Reavaliar só se a descrição precisar de coedição.
