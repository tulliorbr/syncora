# ADR-004: PostgreSQL + EF Core (Npgsql) com versão explícita

**Status:** Aceito

## Decisão
- PostgreSQL 17, EF Core 10 + Npgsql, migrations versionadas no repositório e aplicadas na subida (dev/test) ou por job (deploy).
- Agregados mutáveis com `version bigint`, marcado como concurrency token no EF. Tarefas também guardam a versão de cada grupo de campos (ADR-005).
- Convenção de nomes snake_case (`EFCore.NamingConventions`).
- Busca: coluna `search_vector tsvector` mantida pela aplicação (título + descrição + chave, com `unaccent` via função `immutable_unaccent`) e índice GIN.

## Consequências
+ A versão é exposta ao cliente (ETag, `baseVersion`) com semântica clara. `xmin` não é usado.
− O incremento da versão fica centralizado nos métodos do domínio.
