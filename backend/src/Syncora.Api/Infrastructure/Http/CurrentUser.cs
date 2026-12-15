using System.Security.Claims;

namespace Syncora.Api.Infrastructure.Http;

public sealed class CurrentUser(IHttpContextAccessor accessor)
{
    public const string DisplayNameClaim = "display_name";

    private ClaimsPrincipal Principal => accessor.HttpContext?.User ?? new ClaimsPrincipal();

    public bool IsAuthenticated => Principal.Identity?.IsAuthenticated == true;

    public Guid Id => Guid.TryParse(Principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
        ? id
        : throw new ApiProblem(401, "UNAUTHENTICATED", "Autenticação necessária.");

    public string DisplayName => Principal.FindFirstValue(DisplayNameClaim) ?? Principal.Identity?.Name ?? "";

    public static Guid IdOf(ClaimsPrincipal p) => Guid.Parse(p.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
