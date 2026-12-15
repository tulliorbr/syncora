using System.Diagnostics;
using System.Text.Json;

namespace Syncora.Api.Infrastructure.Http;

/// <summary>Business/HTTP error rendered as RFC 9457 Problem Details with a stable <c>code</c> (FR-X-001).</summary>
public sealed class ApiProblem(int status, string code, string title, IReadOnlyDictionary<string, object?>? extensions = null)
    : Exception(title)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
    public string Title { get; } = title;
    public IReadOnlyDictionary<string, object?>? Extensions { get; } = extensions;

    public static ApiProblem NotFound(string what = "Recurso") => new(404, "NOT_FOUND", $"{what} não encontrado.");
    public static ApiProblem Forbidden(string title = "Você não tem permissão para esta ação.") => new(403, "FORBIDDEN", title);
    public static ApiProblem Conflict(string code, string title, IReadOnlyDictionary<string, object?>? ext = null) => new(409, code, title, ext);
    public static ApiProblem Gone(string code, string title) => new(410, code, title);
    public static ApiProblem Unprocessable(string code, string title, IReadOnlyDictionary<string, object?>? ext = null) => new(422, code, title, ext);
    public static ApiProblem BadRequest(string code, string title) => new(400, code, title);

    public static ApiProblem Validation(IDictionary<string, string[]> errors) =>
        new(422, "VALIDATION_FAILED", "Um ou mais campos são inválidos.", new Dictionary<string, object?> { ["errors"] = errors });
}

public static class ProblemWriter
{
    public static async Task WriteAsync(HttpContext ctx, int status, string code, string title, IReadOnlyDictionary<string, object?>? ext = null)
    {
        var body = new Dictionary<string, object?>
        {
            ["type"] = $"https://syncora.dev/problems/{code.ToLowerInvariant().Replace('_', '-')}",
            ["title"] = title,
            ["status"] = status,
            ["code"] = code,
            ["traceId"] = Activity.Current?.TraceId.ToString() ?? ctx.TraceIdentifier,
        };
        if (ext is not null) foreach (var (k, v) in ext) body[k] = v;
        ctx.Response.StatusCode = status;
        ctx.Response.ContentType = "application/problem+json";
        await JsonSerializer.SerializeAsync(ctx.Response.Body, body, Json.Options);
    }
}

/// <summary>Maps <see cref="ApiProblem"/> and malformed requests to Problem Details; hides internals for 500s.</summary>
public sealed class ProblemMiddleware(RequestDelegate next, ILogger<ProblemMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        try
        {
            await next(ctx);
        }
        catch (ApiProblem p) when (!ctx.Response.HasStarted)
        {
            await ProblemWriter.WriteAsync(ctx, p.Status, p.Code, p.Title, p.Extensions);
        }
        catch (BadHttpRequestException ex) when (!ctx.Response.HasStarted)
        {
            await ProblemWriter.WriteAsync(ctx, ex.StatusCode == 413 ? 413 : 400, ex.StatusCode == 413 ? "PAYLOAD_TOO_LARGE" : "BAD_REQUEST", "Requisição inválida.");
        }
        catch (JsonException) when (!ctx.Response.HasStarted)
        {
            await ProblemWriter.WriteAsync(ctx, 400, "BAD_REQUEST", "JSON inválido.");
        }
        catch (Exception ex) when (!ctx.Response.HasStarted && ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Unhandled error on {Method} {Path}", ctx.Request.Method, ctx.Request.Path);
            await ProblemWriter.WriteAsync(ctx, 500, "INTERNAL_ERROR", "Erro interno. Tente novamente.");
        }
    }
}
