# ADR-014: SPA servida pela API (mesma origem)

**Status:** Aceito

## Decisão
Em produção e no E2E, o build do Vite é copiado para `wwwroot` e servido pela API (`UseStaticFiles` + `MapFallbackToFile("index.html")`). Em dev, o Vite (`:5173`) faz proxy de `/api` e `/hubs` (com WebSocket) para a API (`:5080`).

## Consequências
+ Cookie same-origin sem CORS. Um container só para deploy.
− O frontend não fica num CDN separado (aceitável no MVP).
