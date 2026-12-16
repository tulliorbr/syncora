# Colocando o Syncora online de graça

**Resumo:** dá para manter o Syncora online e acessível sem pagar nada. A combinação é **Render** (container Docker, plano Free) com **Neon** (PostgreSQL, plano Free). Nenhuma das duas pede cartão de crédito.

O custo zero tem um preço: **a aplicação "dorme" depois de 15 minutos sem acesso**. O primeiro visitante depois disso espera cerca de **1 minuto** enquanto ela acorda; os seguintes navegam normalmente. Para um portfólio isso costuma ser aceitável, desde que esteja avisado no README.

> Os planos gratuitos mudam com frequência. Os limites abaixo foram conferidos em dezembro de 2026; confira as páginas oficiais antes de decidir: [Render Free](https://render.com/docs/free) e [Neon Plans](https://neon.com/docs/introduction/plans).

## Por que essa combinação

| Requisito do Syncora | Render Free + Neon Free |
|---|---|
| Container Docker com .NET 10 | ✅ O Render faz o build direto do `Dockerfile` do repositório |
| WebSockets (SignalR) | ✅ Suportado. Desde fev/2026, mensagens WebSocket também contam como atividade e mantêm o serviço acordado |
| PostgreSQL com `unaccent` (busca) | ✅ Extensão suportada pelo Neon |
| HTTPS (cookies `__Host-`) | ✅ Certificado automático em `*.onrender.com` |
| 1 instância (presença em memória) | ✅ O plano Free tem exatamente uma |
| Banco que não expira | ✅ No Neon não expira. *O Postgres gratuito do Render expira em 30 dias, por isso não é usado aqui.* |

**Validado localmente** com os mesmos limites de uma instância Free (512 MB de RAM, 0,1 CPU, modo Production, atrás de proxy HTTPS): a API ficou saudável em ~50 s, criando o banco do zero, e usa ~80 MB de RAM. Cookies `Secure`/`HttpOnly`, cadastro, sessão e WebSocket funcionaram.

## Passo a passo (≈ 15 minutos)

### 1. Banco de dados no Neon

1. Crie uma conta em [neon.com](https://neon.com) (dá para entrar com o GitHub).
2. Crie um projeto chamado `syncora`, região **AWS US East 1 (N. Virginia)**, a mesma do Render.
3. Em **Connect**, desligue **Connection pooling** e copie os dados da conexão direta. As migrations precisam dela.
4. Monte a connection string no formato do .NET (Npgsql), **não** a URL `postgresql://`:

   ```
   Host=ep-xxxx-xxxx.us-east-1.aws.neon.tech;Database=neondb;Username=neondb_owner;Password=SUA_SENHA;SSL Mode=Require
   ```

As tabelas e a extensão `unaccent` são criadas sozinhas no primeiro start da API.

### 2. Aplicação no Render

1. Crie uma conta em [render.com](https://render.com) com o GitHub.
2. Clique em **New → Blueprint** e escolha o repositório `syncora`. O Render lê o arquivo [`render.yaml`](../render.yaml).
3. Quando pedir `ConnectionStrings__Default`, cole a connection string do passo 1.
4. Clique em **Apply**. O primeiro build leva ~5–8 minutos (compila o frontend e o backend).
5. Quando o status ficar **Live**, abra `https://syncora-xxxx.onrender.com`.

> Sem Blueprint: **New → Web Service → repositório → Runtime: Docker → Instance type: Free**, e crie as variáveis de [`render.yaml`](../render.yaml) à mão. Use **Health Check Path** `/health/ready`.

### 3. Dados de demonstração

Na sua máquina, com Node 22+, rode o seed apontando para a URL pública. Escolha uma senha **sua** para as contas de demonstração:

```bash
DEMO_PASSWORD='Uma-Senha-Forte-42!' node scripts/seed-demo.mjs https://syncora-xxxx.onrender.com
```

O script cria 5 contas (`ana@`, `bruno@`, `carla@`, `diego@` e `elisa@syncora.dev`), uma organização, 5 projetos, 45 tarefas, comentários com menções e notificações. Tudo passa pela API pública, com as mesmas validações e permissões da interface. Ele respeita o rate limit (espera e tenta de novo quando recebe 429). Rode **uma vez só**, porque o cadastro permite 5 contas por IP por hora.

### 4. Divulgue no README

Troque o link na seção **Demonstração** do README pela sua URL e informe a senha de demonstração que escolheu.

## Limites do plano gratuito (e o que acontece)

| Situação | O que acontece | Impacto no Syncora |
|---|---|---|
| 15 min sem acessos | O Render desliga a instância | O próximo acesso espera ~1 min (o Render mostra uma tela de carregamento). Sessões continuam válidas, porque as chaves de cookie ficam no banco |
| Instância desligada | O Neon suspende o banco após 5 min sem consultas | Nenhum custo. Os dados ficam guardados |
| Usuários conectados | WebSockets ativos mantêm a instância acordada | Colaboração ao vivo funciona normalmente durante o uso |
| 750 h/mês de instância Free (por workspace) | Passou disso, o Render suspende até o mês seguinte | Com o "dormir" automático, um portfólio fica bem abaixo disso |
| 100 CU-horas/mês e 1 GB no Neon | Passou de 1 GB, as escritas são bloqueadas | O seed ocupa poucos MB |

### Por que **não** manter acordado com um "ping" a cada 5 minutos

É tentador usar um monitor (como o UptimeRobot) para evitar o cold start, mas isso **quebra o plano gratuito do banco**. Enquanto a API está acordada, o despachante de eventos consulta o Postgres continuamente, e o Neon nunca suspende. Ligado 24 h × 31 dias, o consumo passa das 100 CU-horas gratuitas (mesmo no tamanho mínimo de compute). Deixe dormir. Se o cold start incomodar, a saída é um plano pago, a partir de ~US$ 7/mês no Render.

## Alternativa: Koyeb

O [Koyeb](https://www.koyeb.com) tem 1 web service gratuito (512 MB, 0,1 vCPU). Ele dorme só depois de **1 hora** sem tráfego e acorda em poucos segundos. Funciona com a mesma imagem Docker e o mesmo Neon: use as variáveis do `render.yaml` com **Port 8080** e **Health check** `/health/ready`. O ponto contra é que não há Blueprint, então a configuração é manual.

## Problemas comuns

| Sintoma | Causa provável | Solução |
|---|---|---|
| Deploy falha no health check | Connection string errada ou no formato URL | Use o formato `Host=...;Database=...` com `SSL Mode=Require` |
| Login funciona, mas o quadro fica "Conectando…" | `Proxy__TrustForwardedHeaders` ausente | Sem ela, a API acha que está em HTTP e recusa a origem `https://` do WebSocket |
| Vários visitantes recebem "Muitas tentativas" | O IP visto pela API é o do proxy do Render | Aumente `Proxy__ForwardLimit` para `2` |
| Primeiro acesso demora | Instância dormindo | Esperado no plano Free (ver acima) |

Detalhes de arquitetura, configuração e runbook: [`specs/17-deployment/spec.md`](../specs/17-deployment/spec.md).
