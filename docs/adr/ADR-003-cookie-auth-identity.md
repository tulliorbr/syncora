# ADR-003: ASP.NET Core Identity + cookie HttpOnly same-origin

**Status:** Aceito

## Decisão
- `AddIdentityCore<AppUser>` + EF stores + `SignInManager` + cookie de autenticação.
- Cookie HttpOnly, SameSite=Lax, Secure fora de dev. Nome `__Host-syncora` em HTTPS e `syncora.auth` em HTTP local (o prefixo `__Host-` exige Secure).
- CSRF: `IAntiforgery` com cookie `XSRF-TOKEN` legível pela SPA e header `X-XSRF-TOKEN`, validado por um endpoint filter em todas as mutações. Validação de `Origin` no handshake do hub.
- O `SecurityStampValidator` revalida a cada 1 min. A troca de senha encerra as conexões de hub do usuário (o cliente reconecta com o cookie novo; as outras sessões falham com 401).
- 401/403 em JSON (sem redirect para página de login).

## Consequências
+ O WebSocket recebe o cookie no handshake (sem token em query string, sem risco de vazamento em logs de proxy).
+ Nenhum token em `localStorage`.
− Exige mesma origem (ADR-014) e defesa CSRF.

## Alternativas
JWT bearer (token em query string no WebSocket). OIDC com Keycloak (mais infraestrutura; fica como evolução).
