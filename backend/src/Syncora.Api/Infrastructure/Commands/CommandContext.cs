using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Syncora.Api.Infrastructure.Access;
using Syncora.Api.Infrastructure.Http;
using Syncora.Api.Infrastructure.Persistence;
using Syncora.Domain;

namespace Syncora.Api.Infrastructure.Commands;

public sealed record Actor(Guid? UserId, string DisplayName)
{
    public static readonly Actor System = new(null, "Sistema");
}

/// <summary>
/// Unit of work for one command (SPEC-CONC §2.1). Locks projects (always first, in id order), assigns gap-free
/// per-project sequence numbers and stages events, activity and notifications to be written in the same transaction.
/// </summary>
public sealed class CommandContext(AppDbContext db, ProjectAccess access, Actor actor, DateTimeOffset now, string? commandId)
{
    private readonly Dictionary<Guid, Project> _locked = [];
    private readonly List<Func<IServiceProvider, Task>> _afterCommit = [];

    public AppDbContext Db { get; } = db;
    public ProjectAccess Access { get; } = access;
    public Actor Actor { get; } = actor;
    public Guid UserId => Actor.UserId ?? throw new InvalidOperationException("System actor has no user id.");
    public DateTimeOffset Now { get; } = now;
    public string? CommandId { get; } = commandId;
    public IReadOnlyList<Func<IServiceProvider, Task>> AfterCommitActions => _afterCommit;
    public Guid? PrimaryProjectId { get; private set; }

    public async Task<Project> LockProjectAsync(Guid projectId)
    {
        if (_locked.TryGetValue(projectId, out var cached)) return cached;
        if (_locked.Count > 0 && _locked.Keys.Max() > projectId)
            throw new InvalidOperationException("Projects must be locked in ascending id order (ADR-015).");
        var project = await Db.Projects.FromSqlInterpolated($"SELECT * FROM projects WHERE id = {projectId} FOR UPDATE").SingleOrDefaultAsync()
                      ?? throw ApiProblem.NotFound("Projeto");
        _locked[projectId] = project;
        PrimaryProjectId ??= projectId;
        return project;
    }

    /// <summary>Locks the project, checks the effective role (from the DB) and that the project is writable.</summary>
    public async Task<(Project Project, ProjectRole Role)> AuthorizeAsync(Guid projectId, ProjectRole min, bool allowArchived = false)
    {
        var project = await LockProjectAsync(projectId);
        var role = await Access.RequireAsync(UserId, projectId, min);
        if (!allowArchived && project.ArchivedAt is not null)
            throw ApiProblem.Conflict("PROJECT_ARCHIVED", "O projeto está arquivado (somente leitura).");
        return (project, role);
    }

    public long CurrentSeq(Guid projectId) => _locked.TryGetValue(projectId, out var p) ? p.EventSeq : 0;

    public ProjectEvent Emit(Guid projectId, string type, string resourceType, Guid resourceId, long? resourceVersion, object payload,
        ActivitySpec? activity = null, Actor? actorOverride = null)
    {
        if (!_locked.TryGetValue(projectId, out var project))
            throw new InvalidOperationException("Events can only be emitted for locked projects.");
        var actor = actorOverride ?? Actor;
        project.EventSeq++;
        var evt = new ProjectEvent
        {
            ProjectId = projectId,
            Seq = project.EventSeq,
            EventId = Guid.CreateVersion7(),
            Type = type,
            ActorId = actor.UserId,
            ActorName = actor.DisplayName,
            ResourceType = resourceType,
            ResourceId = resourceId,
            ResourceVersion = resourceVersion,
            CommandId = CommandId,
            CorrelationId = Activity.Current?.Id,
            Payload = Json.Serialize(payload),
            OccurredAt = Now,
            NextAttemptAt = Now,
        };
        Db.ProjectEvents.Add(evt);
        if (activity is not null)
        {
            Db.ActivityEntries.Add(new ActivityEntry
            {
                Id = Guid.CreateVersion7(),
                ProjectId = projectId,
                TaskId = activity.TaskId,
                EventId = evt.EventId,
                ActorId = actor.UserId,
                ActorName = actor.DisplayName,
                Kind = activity.Kind,
                Data = Json.Serialize(activity.Data ?? new { }),
                OccurredAt = Now,
            });
        }
        return evt;
    }

    public void Notify(ProjectEvent source, IReadOnlyDictionary<Guid, NotificationType> recipients, object data)
    {
        foreach (var (userId, type) in recipients)
        {
            Db.Notifications.Add(new Notification
            {
                Id = Guid.CreateVersion7(),
                UserId = userId,
                ProjectId = source.ProjectId,
                Type = type,
                EventId = source.EventId,
                Data = Json.Serialize(data),
                CreatedAt = Now,
            });
        }
    }

    public void AfterCommit(Func<IServiceProvider, Task> action) => _afterCommit.Add(action);
}

public sealed record ActivitySpec(string Kind, Guid? TaskId, object? Data = null);
