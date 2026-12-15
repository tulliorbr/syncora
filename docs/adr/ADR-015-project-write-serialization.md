# ADR-015: Serialização de escrita por projeto

**Status:** Aceito

## Contexto
O `seq` sem lacunas por projeto exige atribuição serializada. A detecção de conflito por grupo de campos exige ler e gravar a tarefa sem interferência.

## Decisão
Todo comando que altera um projeto abre a transação com `SELECT … FROM projects WHERE id = @id FOR UPDATE`, sempre como **primeiro lock** (ordem global: projetos em ordem de id → demais linhas). Dentro desse lock: valida, detecta o conflito (versões de grupo), aplica, atribui o seq, grava o evento, a atividade, as notificações e a idempotência, e faz commit. A transação é curta, sem I/O externo.

## Consequências
+ Corretude simples de provar: não há interleaving dentro de um projeto. Sem deadlocks pela ordem fixa.
+ A versão da entidade continua como guarda adicional (concurrency token do EF).
− Vazão de escrita por projeto limitada pela latência da transação (estimada em mais de 200 escritas/s por projeto, folgado para a P1). Métrica de espera de lock.
− Operações entre projetos (remover membro da org) bloqueiam os projetos em ordem de id.
