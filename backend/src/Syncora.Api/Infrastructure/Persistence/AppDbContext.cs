using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Syncora.Api.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options), IDataProtectionKeyContext
{
    /// <summary>Data Protection keys in PostgreSQL: sessions/antiforgery survive restarts and work across instances.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<OrgMember> OrgMembers => Set<OrgMember>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();
    public DbSet<Board> Boards => Set<Board>();
    public DbSet<BoardColumn> Columns => Set<BoardColumn>();
    public DbSet<TaskItem> Tasks => Set<TaskItem>();
    public DbSet<TaskAssignee> TaskAssignees => Set<TaskAssignee>();
    public DbSet<Label> Labels => Set<Label>();
    public DbSet<TaskLabel> TaskLabels => Set<TaskLabel>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<CommentMention> CommentMentions => Set<CommentMention>();
    public DbSet<ProjectEvent> ProjectEvents => Set<ProjectEvent>();
    public DbSet<ActivityEntry> ActivityEntries => Set<ActivityEntry>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<IdempotencyRecord> IdempotencyKeys => Set<IdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);
        b.HasPostgresExtension("unaccent");

        b.Entity<AppUser>(e =>
        {
            e.ToTable("users");
            e.Property(x => x.DisplayName).HasMaxLength(80);
            e.Property(x => x.AvatarColor).HasMaxLength(7);
        });
        b.Entity<IdentityRole<Guid>>().ToTable("roles");
        b.Entity<IdentityUserRole<Guid>>().ToTable("user_roles");
        b.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        b.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        b.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
        b.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");

        b.Entity<Organization>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Slug).HasMaxLength(100);
            e.HasIndex(x => x.Slug).IsUnique();
        });

        b.Entity<OrgMember>(e =>
        {
            e.HasKey(x => new { x.OrgId, x.UserId });
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.UserId);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Org).WithMany().HasForeignKey(x => x.OrgId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Invitation>(e =>
        {
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.OrgRole).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.Property(x => x.ProjectGrants).HasColumnType("jsonb");
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => new { x.OrgId, x.Email }).IsUnique().HasFilter("accepted_at IS NULL AND revoked_at IS NULL");
            e.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrgId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Project>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Key).HasMaxLength(10);
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => new { x.OrgId, x.Key }).IsUnique();
            e.HasOne<Organization>().WithMany().HasForeignKey(x => x.OrgId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<ProjectMember>(e =>
        {
            e.HasKey(x => new { x.ProjectId, x.UserId });
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.UserId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Board>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(60);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => x.ProjectId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<BoardColumn>(e =>
        {
            e.ToTable("columns", t => t.HasCheckConstraint("ck_columns_category", "category IN ('todo','in_progress','done')"));
            e.Property(x => x.Name).HasMaxLength(50);
            e.Property(x => x.Category).HasMaxLength(20);
            e.Property(x => x.Rank).HasMaxLength(64).UseCollation("C");
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasAlternateKey(x => new { x.Id, x.BoardId });
            e.HasIndex(x => new { x.BoardId, x.Rank });
            e.HasOne<Board>().WithMany().HasForeignKey(x => x.BoardId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<TaskItem>(e =>
        {
            e.ToTable("tasks", t => t.HasCheckConstraint("ck_tasks_priority", "priority IN ('none','low','medium','high','urgent')"));
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Description).HasMaxLength(20000);
            e.Property(x => x.Priority).HasMaxLength(10);
            e.Property(x => x.Rank).HasMaxLength(64).UseCollation("C");
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => new { x.ProjectId, x.Number }).IsUnique();
            e.HasIndex(x => new { x.ColumnId, x.Rank }).HasFilter("archived_at IS NULL");
            e.HasIndex(x => x.BoardId).HasFilter("archived_at IS NULL");
            e.HasIndex(x => new { x.ProjectId, x.DueDate });
            e.Property(x => x.SearchVector)
                .HasComputedColumnSql("to_tsvector('simple', immutable_unaccent(coalesce(title, '') || ' ' || coalesce(description, '')))", stored: true);
            e.HasIndex(x => x.SearchVector).HasMethod("GIN");
            e.HasOne(x => x.Project).WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Board>().WithMany().HasForeignKey(x => x.BoardId).OnDelete(DeleteBehavior.Restrict);
            // Composite FK: the column must belong to the task's board (SPEC-CONC §2.4).
            e.HasOne<BoardColumn>().WithMany().HasForeignKey(x => new { x.ColumnId, x.BoardId })
                .HasPrincipalKey(c => new { c.Id, c.BoardId }).OnDelete(DeleteBehavior.Restrict);
            e.Ignore(x => x.FieldVersions);
            e.HasMany(x => x.Assignees).WithOne().HasForeignKey(x => x.TaskId);
            e.HasMany(x => x.Labels).WithOne().HasForeignKey(x => x.TaskId);
        });

        b.Entity<TaskAssignee>(e =>
        {
            e.HasKey(x => new { x.TaskId, x.UserId });
            e.HasIndex(x => x.UserId);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Label>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(30);
            e.Property(x => x.Color).HasMaxLength(7);
            e.HasIndex(x => x.ProjectId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<TaskLabel>(e =>
        {
            e.HasKey(x => new { x.TaskId, x.LabelId });
            e.HasOne<Label>().WithMany().HasForeignKey(x => x.LabelId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Comment>(e =>
        {
            e.Property(x => x.Body).HasMaxLength(5000);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasIndex(x => new { x.TaskId, x.CreatedAt, x.Id });
            e.HasOne<TaskItem>().WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Author).WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Mentions).WithOne().HasForeignKey(x => x.CommentId);
        });

        b.Entity<CommentMention>(e => e.HasKey(x => new { x.CommentId, x.UserId }));

        b.Entity<ProjectEvent>(e =>
        {
            e.HasKey(x => new { x.ProjectId, x.Seq });
            e.HasIndex(x => x.EventId).IsUnique();
            e.Property(x => x.Type).HasMaxLength(50);
            e.Property(x => x.ActorName).HasMaxLength(80);
            e.Property(x => x.ResourceType).HasMaxLength(20);
            e.Property(x => x.CommandId).HasMaxLength(100);
            e.Property(x => x.CorrelationId).HasMaxLength(100);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.Payload).HasColumnType("jsonb");
            e.HasIndex(x => x.NextAttemptAt).HasFilter("status = 'pending'");
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<ActivityEntry>(e =>
        {
            e.Property(x => x.Kind).HasMaxLength(40);
            e.Property(x => x.ActorName).HasMaxLength(80);
            e.Property(x => x.Data).HasColumnType("jsonb");
            e.HasIndex(x => new { x.TaskId, x.OccurredAt });
            e.HasIndex(x => new { x.ProjectId, x.OccurredAt });
        });

        b.Entity<Notification>(e =>
        {
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(40);
            e.Property(x => x.Data).HasColumnType("jsonb");
            e.HasIndex(x => new { x.EventId, x.UserId }).IsUnique();
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
        });

        b.Entity<IdempotencyRecord>(e =>
        {
            e.ToTable("idempotency_keys");
            e.HasKey(x => new { x.UserId, x.Key });
            e.Property(x => x.Key).HasMaxLength(100);
            e.Property(x => x.RequestHash).HasMaxLength(64);
            e.HasIndex(x => x.CreatedAt);
        });
    }
}
