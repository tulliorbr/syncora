using Shouldly;
using Syncora.Domain;

namespace Syncora.Domain.Tests;

public class ConflictDetectorTests
{
    // Task at version 7: title last changed at 6, position at 7, others at 1.
    private static readonly TaskFieldVersions Current = new(Title: 6, Description: 1, Priority: 1, DueDate: 1, Position: 7);

    [Fact]
    [Trait("AC", "AC-TASK-004.1")]
    public void Different_groups_do_not_conflict() =>
        ConflictDetector.Detect(Current, baseVersion: 5, [TaskField.Priority, TaskField.Description]).ShouldBeEmpty();

    [Fact]
    [Trait("AC", "AC-TASK-004.2")]
    public void Same_group_modified_after_base_conflicts() =>
        ConflictDetector.Detect(Current, baseVersion: 5, [TaskField.Title]).ShouldBe([TaskField.Title]);

    [Fact]
    [Trait("AC", "AC-TASK-004.3")]
    public void Move_does_not_block_description_edit() =>
        ConflictDetector.Detect(Current, baseVersion: 5, [TaskField.Description]).ShouldBeEmpty();

    [Fact]
    [Trait("AC", "AC-TASK-006.2")]
    public void Title_edit_does_not_block_move_but_concurrent_move_does()
    {
        ConflictDetector.Detect(Current with { Position = 1 }, baseVersion: 5, [TaskField.Position]).ShouldBeEmpty();
        ConflictDetector.Detect(Current, baseVersion: 6, [TaskField.Position]).ShouldBe([TaskField.Position]);
    }

    [Fact]
    public void Base_equal_to_current_never_conflicts() =>
        ConflictDetector.Detect(Current, baseVersion: 7, Enum.GetValues<TaskField>()).ShouldBeEmpty();

    [Fact]
    public void With_updates_single_group()
    {
        var v = TaskFieldVersions.Initial(1).With(TaskField.Priority, 9);
        v.Priority.ShouldBe(9);
        v.Title.ShouldBe(1);
        v[TaskField.Priority].ShouldBe(9);
    }
}
