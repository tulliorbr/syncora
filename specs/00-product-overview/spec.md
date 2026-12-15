# SPEC-PRD: Visão do Produto

| Campo | Valor |
|---|---|
| ID | SPEC-PRD |
| Status | Em revisão |
| Depende de | SPEC-DISC |
| Última atualização | 2026-12-15 |

## 1. Objetivo

O Syncora é uma plataforma de colaboração para equipes que combina **projetos, quadros Kanban e tarefas** com atualização em tempo real. Quem está conectado ao mesmo projeto vê as mudanças dos colegas em menos de um segundo, sem recarregar a página. Quedas de rede, reconexões e edições simultâneas são tratadas de forma correta e **transparente**.

### 1.1 Objetivos de produto
- **O1:** reduzir a dessincronização em equipe: todos veem o mesmo quadro.
- **O2:** nunca dar ao usuário a falsa impressão de que algo foi salvo.
- **O3:** tornar visível quem está trabalhando no quê (presença).

### 1.2 Objetivos técnicos (demonstração)
Comunicação bidirecional via SignalR, modelagem e publicação de eventos (outbox), concorrência otimista, estado otimista no frontend, reconexão com recuperação e testes multi-cliente.

### 1.3 Métricas de sucesso (verificáveis em teste)
| Métrica | Alvo |
|---|---|
| Propagação de uma alteração até outro cliente (local) | p95 < 300 ms |
| Eventos perdidos após reconexão (teste de caos) | 0 |
| Alterações rejeitadas exibidas como salvas | 0 (verificado em E2E) |
| Cenário E2E multiusuário no CI | 100% verde, sem retry |

## 2. Escopo

### 2.1 MVP
Identidade (cadastro, login, logout), organizações e membros, convites, papéis, projetos, quadros, colunas, tarefas (campos completos, exceto anexos), comentários com menções, histórico de atividades, busca e filtros, presença, viewers, notificações in-app, indicador de conexão, reconexão com recuperação.

### 2.2 Fora do MVP
Anexos (G7 opcional), e-mail transacional real, SSO/OIDC, edição colaborativa por caractere, offline completo, app mobile, automações, campos customizados, swimlanes, relatórios, billing, exclusão de conta (LGPD: ver NFR-PRIV), notificações push do navegador e lembretes de prazo agendados.

## 3. Personas

| Persona | Necessidade | Papel típico |
|---|---|---|
| **Ana, tech lead** | Organizar o trabalho do time e acompanhar o andamento em tempo real | Org Owner / ProjectAdmin |
| **Bruno, desenvolvedor** | Mover as próprias tarefas, comentar e ser avisado quando mencionado | Editor |
| **Carla, stakeholder** | Acompanhar o progresso sem alterar nada | Viewer |

## 4. Glossário

| Termo | Definição |
|---|---|
| Organização (Org) | Tenant. Agrupa usuários e projetos. Um usuário pode pertencer a várias. |
| Projeto | Unidade de colaboração e de **isolamento de eventos** dentro de uma org. Tem uma chave curta (ex.: `SYN`). |
| Quadro (Board) | Visão Kanban de um projeto. Um projeto pode ter vários. |
| Coluna | Etapa do quadro. Tem uma **categoria** (`todo`, `in_progress`, `done`) que define o status das tarefas nela. |
| Tarefa | Item de trabalho. Pertence a exatamente uma coluna. Identificada por `CHAVE-N` (ex.: `SYN-42`). |
| Status | Derivado da categoria da coluna onde a tarefa está. Não é editado separadamente. |
| Arquivar | Remoção lógica e reversível. O item sai das visões padrão. |
| Presença | Indicação efêmera de que um usuário está conectado ao projeto (ou vendo um quadro ou tarefa). |
| Evento | Fato de domínio já persistido (ex.: `TaskMoved`), publicado aos clientes do projeto. |
| Seq | Número sequencial, sem lacunas, dos eventos de um projeto. Permite detectar perda e recuperar. |
| Versão | Contador por entidade, usado em concorrência otimista. |
| Conflito | Tentativa de alterar uma entidade a partir de uma versão obsoleta. |
| Mutação otimista | Alteração aplicada na UI antes da confirmação do servidor e revertida se for rejeitada. |

## 5. Princípios de produto
1. **Servidor é a fonte da verdade.** O cliente propõe e o servidor decide.
2. **Honestidade de estado.** Pendente, sincronizado, falhou e conflito são estados visíveis.
3. **Conflitos são explícitos**, nunca uma sobrescrita silenciosa (exceto em operações comutativas).
4. **Acessível por padrão:** tudo que se faz com o mouse também se faz pelo teclado.

## 6. Histórico
| Data | Mudança |
|---|---|
| 2026-12-15 | Criação (Fase B) |
