namespace Syncora.Domain;

public enum OrgRole { Member = 1, Admin = 2, Owner = 3 }

/// <summary>Ordered so that a higher value grants a superset of permissions.</summary>
public enum ProjectRole { Viewer = 1, Editor = 2, ProjectAdmin = 3 }

public static class EffectiveRole
{
    /// <summary>BR-AUTH-011: org Owner/Admin are implicit ProjectAdmin; Members use their project membership.</summary>
    public static ProjectRole? Resolve(OrgRole? orgRole, ProjectRole? projectRole)
    {
        if (orgRole is null) return null;
        if (orgRole is OrgRole.Owner or OrgRole.Admin) return ProjectRole.ProjectAdmin;
        return projectRole;
    }

    public static bool Satisfies(this ProjectRole? actual, ProjectRole required) => actual is not null && actual.Value >= required;

    /// <summary>BR-ORG-006 / matrix: an actor may only grant org roles up to their own; only Owners manage Owners.</summary>
    public static bool CanAssignOrgRole(OrgRole actor, OrgRole target) =>
        actor == OrgRole.Owner || (actor == OrgRole.Admin && target != OrgRole.Owner);

    public static bool CanManageMember(OrgRole actor, OrgRole member) =>
        actor == OrgRole.Owner || (actor == OrgRole.Admin && member != OrgRole.Owner);
}
