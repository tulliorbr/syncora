using Shouldly;
using Syncora.Domain;

namespace Syncora.Domain.Tests;

public class EffectiveRoleTests
{
    [Theory]
    [Trait("AC", "AC-AUTH-010.4")]
    [InlineData(OrgRole.Owner, null, ProjectRole.ProjectAdmin)]
    [InlineData(OrgRole.Admin, ProjectRole.Viewer, ProjectRole.ProjectAdmin)]
    [InlineData(OrgRole.Member, ProjectRole.Editor, ProjectRole.Editor)]
    [InlineData(OrgRole.Member, null, null)]
    [InlineData(null, ProjectRole.Editor, null)]
    public void Resolves_effective_role(OrgRole? org, ProjectRole? project, ProjectRole? expected) =>
        EffectiveRole.Resolve(org, project).ShouldBe(expected);

    [Fact]
    public void Satisfies_respects_ordering()
    {
        ((ProjectRole?)ProjectRole.Editor).Satisfies(ProjectRole.Viewer).ShouldBeTrue();
        ((ProjectRole?)ProjectRole.Viewer).Satisfies(ProjectRole.Editor).ShouldBeFalse();
        ((ProjectRole?)null).Satisfies(ProjectRole.Viewer).ShouldBeFalse();
    }

    [Fact]
    [Trait("AC", "AC-ORG-005.1")]
    public void Admin_cannot_manage_owners() 
    {
        EffectiveRole.CanManageMember(OrgRole.Admin, OrgRole.Owner).ShouldBeFalse();
        EffectiveRole.CanManageMember(OrgRole.Admin, OrgRole.Member).ShouldBeTrue();
        EffectiveRole.CanAssignOrgRole(OrgRole.Admin, OrgRole.Owner).ShouldBeFalse();
        EffectiveRole.CanAssignOrgRole(OrgRole.Owner, OrgRole.Owner).ShouldBeTrue();
    }
}

public class MentionParserTests
{
    [Fact]
    [Trait("AC", "AC-CMT-002.1")]
    public void Parses_distinct_mentions_in_order()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        var ids = MentionParser.Parse($"Oi @[Ana]({a}) e @[Bruno]({b}), de novo @[Ana]({a}). email@x.com @[bad](123)");
        ids.ShouldBe([a, b]);
    }

    [Fact]
    public void Caps_mentions() =>
        MentionParser.Parse(string.Join(' ', Enumerable.Range(0, 30).Select(_ => $"@[X]({Guid.NewGuid()})"))).Count.ShouldBe(MentionParser.MaxMentions);
}

public class NotificationRulesTests
{
    private static readonly Guid Actor = Guid.NewGuid(), Bruno = Guid.NewGuid(), Carla = Guid.NewGuid(), Outsider = Guid.NewGuid();

    [Fact]
    [Trait("AC", "AC-NOTIF-001.3")]
    public void Mention_wins_over_comment_on_assigned_task()
    {
        var r = NotificationRules.Resolve(Actor,
            [(Bruno, NotificationType.CommentOnAssignedTask), (Bruno, NotificationType.Mentioned), (Carla, NotificationType.CommentOnAssignedTask)],
            _ => true);
        r[Bruno].ShouldBe(NotificationType.Mentioned);
        r[Carla].ShouldBe(NotificationType.CommentOnAssignedTask);
    }

    [Fact]
    [Trait("AC", "AC-NOTIF-001.2")]
    public void Actor_and_non_members_are_excluded()
    {
        var r = NotificationRules.Resolve(Actor,
            [(Actor, NotificationType.TaskAssigned), (Outsider, NotificationType.Mentioned)],
            id => id != Outsider);
        r.ShouldBeEmpty();
    }
}

public class ProjectKeyTests
{
    [Theory]
    [InlineData("Syncora", "SYN")]
    [InlineData("Projeto Álpha", "PA")]
    [InlineData("App", "APP")]
    [InlineData("x", "XPR")]
    public void Suggests_valid_keys(string name, string expected)
    {
        var key = ProjectKey.Suggest(name);
        key.ShouldBe(expected);
        ProjectKey.IsValid(key).ShouldBeTrue();
    }

    [Theory]
    [InlineData("SYN", true)]
    [InlineData("S", false)]
    [InlineData("1AB", false)]
    [InlineData("ABCDEFGHIJK", false)]
    [InlineData("syn", false)]
    public void Validates_keys(string key, bool valid) => ProjectKey.IsValid(key).ShouldBe(valid);
}
