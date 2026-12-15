using Syncora.Api.Infrastructure.Commands;
using Syncora.Api.Modules.Boards;
using Syncora.Api.Modules.Collaboration;
using Syncora.Api.Modules.Notifications;
using Syncora.Api.Modules.Organizations;
using Syncora.Api.Modules.Projects;
using Syncora.Api.Modules.Tasks;

namespace Syncora.Api.Modules;

public static class ModuleEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        // Mutations on domain resources require Idempotency-Key (FR-X-002); org-level ones accept it.
        var domain = api.MapGroup("").AddEndpointFilter(new IdempotencyFilter(required: true));
        var optional = api.MapGroup("").AddEndpointFilter(new IdempotencyFilter(required: false));

        OrganizationEndpoints.Map(optional);
        InvitationEndpoints.Map(optional);
        ProjectEndpoints.Map(domain);
        BoardEndpoints.Map(domain);
        TaskEndpoints.Map(domain);
        CommentEndpoints.Map(domain);
        NotificationEndpoints.Map(optional);
        AdminEndpoints.Map(api);
    }
}
