# ADR-001: Monólito modular em ASP.NET Core (.NET 10 LTS)

**Status:** Aceito (2026-12-15)

## Contexto
O domínio é pequeno e coeso (organizações → projetos → quadros → tarefas), e a consistência entre a gravação de domínio e a publicação de eventos é central (ADR-008). O projeto precisa rodar localmente com custo mínimo.

## Decisão
- Um único deployable `Syncora.Api` (.NET 10 LTS, suportado até nov/2028).
- **Módulos como namespaces/pastas** dentro do projeto: `Modules/Identity`, `Organizations`, `Projects`, `Boards`, `Tasks`, `Collaboration` (comentários, atividade), `Notifications`, além de `Realtime`, `Infrastructure` e `SharedKernel`.
- **Domínio puro** (sem ASP.NET nem EF): regras de rank, detecção de conflito, papel efetivo e menções ficam em `Syncora.Domain` (projeto separado) e são testadas sem infraestrutura.
- Regras de dependência verificadas por testes de arquitetura (NetArchTest): `Syncora.Domain` não referencia ASP.NET Core, EF Core nem `Syncora.Api`.

## Consequências
+ Uma transação cobre domínio, outbox, atividade e notificações. Um deploy, uma imagem.
+ Menos boilerplate que um `.csproj` por módulo. É possível extrair módulos depois, porque as fronteiras já existem em namespaces.
− A escala é feita por instância inteira (ok para a P1).
− A disciplina de fronteiras entre módulos da API depende de revisão e de testes de arquitetura, não do compilador.

## Alternativas
- Um `.csproj` por módulo: mais isolamento e mais cerimônia. Fica adiado.
- Microserviços: descartados (custo operacional e consistência distribuída sem necessidade).
