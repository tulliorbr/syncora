# ADR-010: Estado no frontend

**Status:** Aceito

## Decisão
- **TanStack Query** é o cache do estado remoto. O snapshot do quadro (`['board', id]`) contém colunas, tarefas e `seq`.
- **Eventos** aplicados por um reducer puro (`applyEvent(snapshot, event)`) via `setQueryData`: descarta `seq <= lastAppliedSeq`, aplica a entidade só se `resource.version > cached.version`, bufferiza lacunas por 2 s e depois faz catch-up (410 → refetch do snapshot).
- **Mutações otimistas:** `onMutate` aplica o patch e registra a operação pendente (`commandId`). Em sucesso ou eco, ela fica sincronizada. `409` abre o diálogo de conflito. Outros erros → rollback e estado "falhou" com repetir (mesma chave).
- **Zustand** só para: estado da conexão, presença e viewers, e o registro de operações pendentes ou falhas. É estado transversal e não-remoto.
- **UI:** Tailwind CSS v4 + primitivos Radix (Dialog, DropdownMenu, Popover, Tooltip) no estilo shadcn, `sonner` para toasts, **dnd-kit** (sensores de teclado e anúncios ARIA). Formulários com React Hook Form + Zod.
- **Cliente SignalR** encapsulado em `RealtimeClient` (interface), permitindo mock nos testes.
