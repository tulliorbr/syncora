# ADR-006: Ordenação por rank fracionário

**Status:** Aceito

## Decisão
`rank` é uma string base-62 com chaves fracionárias (`Rank.Between(a, b)`). Mover altera só a linha do item. O servidor calcula o rank a partir dos vizinhos informados (`beforeId`/`afterId`), com fallback por âncora (BR-TASK-023). Com chave acima de 32 caracteres, a coluna é rebalanceada (`ColumnTasksRebalanced`). Desempate determinístico por `(rank, id)`. A coluna `rank` usa collation `"C"` (ordem binária), para a ordenação do banco coincidir com a ordinal do .NET e do JS.

## Consequências
+ Eventos pequenos e superfície de conflito mínima.
− Rebalance ocasional.
