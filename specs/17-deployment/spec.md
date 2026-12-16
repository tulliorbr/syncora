# SPEC-DEPLOY: Implantação

| Campo | Valor |
|---|---|
| ID | SPEC-DEPLOY |
| Status | Aprovada (Fase I). **Nenhum deploy real foi feito**: exige conta e pode ter custo, então fica para decisão do responsável. |
| Depende de | Q3 (deploy de demonstração com custo zero), ADR-004, ADR-005, ADR-011, ADR-014, NFR-PORT-*, NFR-SEC-* |
| Última atualização | 2026-12-16 |

## 1. Artefato

Uma única imagem de container (`Dockerfile` na raiz, multi-stage):

1. `node:24-alpine` compila a SPA.
2. `dotnet/sdk:10.0` publica a API com a SPA em `wwwroot` (mesma origem, ADR-014).
3. `dotnet/aspnet:10.0` executa como usuário não-root, na porta 8080, com `HEALTHCHECK` pelo próprio binário (`dotnet Syncora.Api.dll --healthcheck`, sem `curl` na imagem).

As migrations são aplicadas no startup (`Database:MigrateOnStartup=true`). Com **uma instância** isso é seguro. Com várias, use um job de migração separado (`dotnet ef database update` ou um bundle) e desligue a flag.

## 2. Restrições que a plataforma precisa atender

| Restrição | Motivo |
|---|---|
| **WebSockets** de longa duração (ou, no mínimo, Server-Sent Events/long polling) | SignalR (ADR-004). O cliente cai para long polling se o proxy bloquear WS, com latência maior. |
| **Uma instância** da API | Presença e registro de conexões em memória, sem backplane (ADR-005, B-05). Escalar exige um backplane (Redis ou Azure SignalR) e mover presença e rate limiting para um armazenamento compartilhado. Esse trabalho é pós-MVP. |
| PostgreSQL 15+ com a extensão `unaccent` | Busca FTS (FR-SRCH-004). A migration cria `unaccent` e a função `immutable_unaccent`. O usuário precisa de permissão para `CREATE EXTENSION`, ou a extensão deve vir pré-instalada. |
| TLS terminado na borda | Cookies `__Host-` exigem HTTPS (`Security:SecureCookies=true`, o padrão fora de Development). |
| Afinidade não necessária | Uma instância só. |

## 3. Configuração (variáveis de ambiente)

| Variável | Valor em produção | Observação |
|---|---|---|
| `ConnectionStrings__Default` | string do Postgres gerenciado com `SSL Mode=Require` | Segredo da plataforma; nunca no repositório. |
| `ASPNETCORE_ENVIRONMENT` | `Production` | |
| `Proxy__TrustForwardedHeaders` | `true` **somente** atrás do proxy da plataforma | Sem isso, IP e esquema reais não chegam à API. Com isso num serviço exposto diretamente, qualquer cliente forja `X-Forwarded-For` e burla o rate limit por IP. Por isso o padrão é `false`, coberto por `EdgeSecurityTests`. `ForwardLimit=1`: só o último salto é considerado. |
| `Proxy__ForwardLimit` | `1` (padrão); `2` se a plataforma tiver dois proxies na frente | Quantos saltos de `X-Forwarded-For` são confiáveis. Se todos os visitantes compartilharem o mesmo limite de login, o IP visto é o do proxy interno da plataforma. |
| `Security__AllowedOrigins__0` | vazio (mesma origem) | Só se a SPA for servida de outro domínio. |
| `OTEL_EXPORTER_OTLP_ENDPOINT` / `OTEL_EXPORTER_OTLP_HEADERS` | coletor OTLP do provedor de observabilidade | Opcional. Sem a variável, os logs JSON vão para o stdout da plataforma. |
| `RateLimiting__Enabled` | `true` | `false` apenas em testes. |
| `Admin__Enabled` | `false` | O replay de dead-letter fica desligado por padrão. |

As chaves de Data Protection (cookies e antiforgery) ficam no próprio Postgres (`data_protection_keys`). Por isso as sessões sobrevivem a restart e redeploy, o que foi verificado na Fase I reiniciando o container com a sessão aberta.

## 4. Opções de hospedagem com custo zero ou quase zero

> Planos gratuitos mudam com frequência. **Confirme limites e preços atuais antes de escolher**: esta tabela compara comportamento, não preço.

| Combinação | Como roda | Suspensão por inatividade | Observações |
|---|---|---|---|
| Container PaaS com camada gratuita ou pay-per-use (ex.: Azure Container Apps em consumo, Fly.io, Render, Koyeb) + Postgres serverless (ex.: Neon) | Imagem da seção 1 | Normalmente **sim**: escala a zero ou "dorme" após minutos sem tráfego | Opção mais barata. Verificar suporte a WebSocket e se a plataforma permite fixar 1 instância. |
| VM pequena (camada gratuita de nuvem) + `docker compose` | `docker-compose.yml` com Postgres local | Não | Sem suspensão, mas backup, TLS (ex.: Caddy na frente) e atualizações ficam por sua conta. |
| PaaS pago, instância sempre ativa + Postgres gerenciado | Imagem da seção 1 | Não | Para uso real e contínuo. |

### 4.1 Efeito da suspensão na colaboração em tempo real

O sistema foi desenhado para tolerar isso sem perder dados:

- **Cold start.** A primeira requisição após a suspensão espera o container subir e as migrations conferirem o histórico (alguns segundos). A UI mostra "Conectando…".
- **Conexões derrubadas.** Quando a instância suspende, os WebSockets caem. O cliente reconecta com backoff, entra de novo nos grupos e faz **catch-up** via `GET /events?afterSeq`. Esse caminho é coberto pelo E2E `a user who was offline catches up…` e por `RealtimeTests`.
- **Presença.** Fica em memória e é zerada no restart. Os clientes reconectados a reconstroem em segundos.
- **Outbox.** Eventos `pending` sobrevivem no Postgres e são publicados quando a instância volta (SPEC-EVT). Nada se perde.
- **Postgres serverless suspenso.** A primeira consulta acorda o banco. O `/health/ready` pode falhar nos primeiros segundos, então configure o probe de prontidão com um `start period` folgado.

### 4.2 Opção escolhida (2026-12-16)

**Render Free (Blueprint em `render.yaml`) + Neon Free.** Passo a passo, limites e motivos em [`docs/DEPLOY.md`](../../docs/DEPLOY.md). Validado localmente com os limites da instância gratuita (512 MB, 0,1 CPU, Production, atrás de proxy HTTPS): saudável em ~50 s com migração do zero, ~80 MB de RAM, cookies `__Host-` Secure/HttpOnly, cadastro, sessão e negociação do SignalR funcionando. **Não manter acordado com ping:** com a API ativa, o despachante consulta o banco continuamente e o Neon passaria das 100 CU-h gratuitas no mês.

## 5. Procedimento de deploy (runbook)

1. O CI deve estar verde: `backend`, `frontend`, `e2e`, `image` (`.github/workflows/ci.yml`).
2. Faça build e push da imagem para o registry da plataforma: `docker build -t <registry>/syncora:<sha> . && docker push …`.
3. Crie o Postgres gerenciado e habilite `unaccent`, se a plataforma exigir.
4. Configure as variáveis da seção 3 e use `/health/ready` como probe de prontidão e `/health/live` como probe de vida.
5. Faça o deploy com 1 réplica e confira os logs: migrations aplicadas e `Now listening on`.
6. Smoke test: cadastro, criar projeto, abrir o quadro em duas janelas e mover um cartão.
7. **Rollback**: volte para a imagem anterior. As migrations do MVP são aditivas. Uma migration destrutiva futura exige o padrão *expand/contract*.

## 6. Ambiente local

```bash
docker compose up --build        # http://localhost:8080  · dashboard OTel: http://localhost:18888
```

Portas configuráveis: `API_PORT`, `POSTGRES_PORT` (padrão 5544), `DASHBOARD_PORT`. O compose roda sobre HTTP em localhost e por isso desliga os cookies secure-only. Nunca exponha esse arquivo publicamente como está.

## 7. Critérios de aceite

- **AC-DEPLOY-001.1:** `docker compose up --build` sobe a stack, e o container da API fica `healthy` pelo healthcheck interno. *(Verificado na Fase I.)*
- **AC-DEPLOY-001.2:** a suíte E2E multiusuário passa contra a imagem de produção (`E2E_BASE_URL=http://localhost:8080 npx playwright test`). *(Verificado na Fase I: 7/7, e 12/12 repetindo 3× os cenários sensíveis a tempo.)*
- **AC-DEPLOY-001.3:** uma sessão autenticada continua válida depois de reiniciar o container. *(Verificado na Fase I.)*
- **AC-DEPLOY-001.4:** os logs do container não contêm cookies, tokens antiforgery, senhas nem links de convite. *(Verificado na Fase I e coberto por `EdgeSecurityTests`.)*
