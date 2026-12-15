# ADR-011: Observabilidade

**Status:** Aceito

## Decisão
OpenTelemetry .NET (traces, métricas, logs) via OTLP para o **Aspire Dashboard** (container `mcr.microsoft.com/dotnet/aspire-dashboard`) no Compose. Logs JSON no console. `ActivitySource` e `Meter` próprios (`Syncora`). Redaction de cookies, `Authorization` e `X-XSRF-TOKEN`. Health checks `/health/live` e `/health/ready`. Detalhes em SPEC-OBS.
