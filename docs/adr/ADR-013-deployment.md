# ADR-013: Deploy

**Status:** Proposto (detalhado em SPEC-DEPLOY)

## Decisão
Imagem Docker única (API + SPA) em host com **WebSocket persistente e processo long-running**. Serverless/FaaS fica descartado. Recomendações e trade-offs de custo e suspensão estão em `specs/17-deployment/spec.md`. Nenhum deploy foi executado sem conta e autorização do responsável.
