using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Wcf.Core;

namespace Wcf.Infrastructure;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<UserDepartment> UserDepartments => Set<UserDepartment>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<RequestStatus> RequestStatuses => Set<RequestStatus>();
    public DbSet<WorkRequest> WorkRequests => Set<WorkRequest>();
    public DbSet<RequestAssignment> RequestAssignments => Set<RequestAssignment>();
    public DbSet<Approval> Approvals => Set<Approval>();
    public DbSet<RequestComment> RequestComments => Set<RequestComment>();
    public DbSet<CommentMention> CommentMentions => Set<CommentMention>();
    public DbSet<CommentVisibleDepartment> CommentVisibleDepartments => Set<CommentVisibleDepartment>();
    public DbSet<CommentVisibleRole> CommentVisibleRoles => Set<CommentVisibleRole>();
    public DbSet<RequestAttachment> RequestAttachments => Set<RequestAttachment>();
    public DbSet<UserNotification> Notifications => Set<UserNotification>();
    public DbSet<ActivityEntry> ActivityEntries => Set<ActivityEntry>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasPostgresExtension("pg_trgm");
        builder.HasSequence<long>("RequestNumberSequence").StartsAt(1).IncrementsBy(1);

        builder.Entity<Department>(entity =>
        {
            entity.ToTable("Departments");
            entity.HasIndex(x => x.Code).IsUnique();
            entity.Property(x => x.Code).HasMaxLength(32);
            entity.Property(x => x.Name).HasMaxLength(128);
            entity.Property(x => x.Description).HasMaxLength(500);
        });

        builder.Entity<UserDepartment>(entity =>
        {
            entity.ToTable("UserDepartments");
            entity.HasKey(x => new { x.UserId, x.DepartmentId });
            entity.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Department).WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Permission>(entity =>
        {
            entity.ToTable("Permissions");
            entity.HasIndex(x => x.Code).IsUnique();
            entity.Property(x => x.Code).HasMaxLength(80);
            entity.Property(x => x.Name).HasMaxLength(160);
        });

        builder.Entity<RolePermission>(entity =>
        {
            entity.ToTable("RolePermissions");
            entity.HasKey(x => new { x.RoleId, x.PermissionId });
            entity.HasOne<IdentityRole<Guid>>().WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Permission).WithMany().HasForeignKey(x => x.PermissionId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<RequestStatus>(entity =>
        {
            entity.ToTable("RequestStatuses");
            entity.HasIndex(x => x.Code).IsUnique();
            entity.Property(x => x.Code).HasMaxLength(64);
            entity.Property(x => x.Label).HasMaxLength(96);
            entity.Property(x => x.Color).HasMaxLength(16);
        });

        builder.Entity<WorkRequest>(entity =>
        {
            entity.ToTable("Requests");
            entity.HasIndex(x => x.RequestNumber).IsUnique();
            entity.HasIndex(x => x.WcfNumber);
            entity.HasIndex(x => x.InvoiceNumber);
            entity.HasIndex(x => new { x.StatusId, x.DueAt });
            entity.HasIndex(x => new { x.AssignedDepartmentId, x.StatusId });
            entity.HasIndex(x => new { x.RequiredApproverId, x.StatusId });
            entity.HasIndex(x => new { x.CreatedByUserId, x.CreatedAt });
            entity.Property(x => x.RequestNumber).HasMaxLength(32);
            entity.Property(x => x.WcfNumber).HasMaxLength(64);
            entity.Property(x => x.InvoiceNumber).HasMaxLength(64);
            entity.Property(x => x.VendorName).HasMaxLength(200);
            entity.Property(x => x.Amount).HasPrecision(18, 2);
            entity.Property(x => x.Currency).HasMaxLength(3).IsFixedLength();
            entity.Property(x => x.PurchaseOrderNumber).HasMaxLength(64);
            entity.Property(x => x.Title).HasMaxLength(200);
            entity.Property(x => x.Description).HasMaxLength(8000);
            entity.Property(x => x.Version).IsConcurrencyToken();
            entity.HasOne(x => x.RequestingDepartment).WithMany().HasForeignKey(x => x.RequestingDepartmentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.AssignedDepartment).WithMany().HasForeignKey(x => x.AssignedDepartmentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AppUser>().WithMany().HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AppUser>().WithMany().HasForeignKey(x => x.AssignedEmployeeId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RequiredApproverId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Status).WithMany().HasForeignKey(x => x.StatusId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<RequestAssignment>(entity =>
        {
            entity.ToTable("RequestAssignments");
            entity.HasIndex(x => new { x.RequestId, x.StartedAt });
            entity.Property(x => x.Reason).HasMaxLength(500);
            entity.HasOne<WorkRequest>().WithMany(x => x.Assignments).HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AppUser>().WithMany().HasForeignKey(x => x.AssignedToUserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AppUser>().WithMany().HasForeignKey(x => x.AssignedByUserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Department>().WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Approval>(entity =>
        {
            entity.ToTable("Approvals");
            entity.HasIndex(x => new { x.RequestId, x.RequestedAt });
            entity.Property(x => x.Comment).HasMaxLength(4000);
            entity.Property(x => x.PreviousStatusCode).HasMaxLength(64);
            entity.Property(x => x.NewStatusCode).HasMaxLength(64);
            entity.HasOne<WorkRequest>().WithMany(x => x.Approvals).HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ApproverUserId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<RequestComment>(entity =>
        {
            entity.ToTable("Comments");
            entity.HasIndex(x => new { x.RequestId, x.CreatedAt });
            entity.Property(x => x.Body).HasMaxLength(8000);
            entity.HasOne<WorkRequest>().WithMany(x => x.Comments).HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<RequestComment>().WithMany().HasForeignKey(x => x.ParentCommentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AppUser>().WithMany().HasForeignKey(x => x.AuthorUserId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CommentMention>(entity =>
        {
            entity.ToTable("CommentMentions");
            entity.HasKey(x => new { x.CommentId, x.UserId });
            entity.HasOne<RequestComment>().WithMany(x => x.Mentions).HasForeignKey(x => x.CommentId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CommentVisibleDepartment>(entity =>
        {
            entity.ToTable("CommentVisibleDepartments");
            entity.HasKey(x => new { x.CommentId, x.DepartmentId });
            entity.HasOne<RequestComment>().WithMany(x => x.VisibleDepartments).HasForeignKey(x => x.CommentId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Department>().WithMany().HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CommentVisibleRole>(entity =>
        {
            entity.ToTable("CommentVisibleRoles");
            entity.HasKey(x => new { x.CommentId, x.RoleId });
            entity.HasOne<RequestComment>().WithMany(x => x.VisibleRoles).HasForeignKey(x => x.CommentId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<IdentityRole<Guid>>().WithMany().HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<RequestAttachment>(entity =>
        {
            entity.ToTable("Attachments");
            entity.HasIndex(x => new { x.RequestId, x.CreatedAt });
            entity.Property(x => x.OriginalFileName).HasMaxLength(255);
            entity.Property(x => x.StorageKey).HasMaxLength(200);
            entity.Property(x => x.ContentType).HasMaxLength(120);
            entity.Property(x => x.Sha256).HasMaxLength(64).IsFixedLength();
            entity.HasOne<WorkRequest>().WithMany(x => x.Attachments).HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<RequestComment>().WithMany().HasForeignKey(x => x.CommentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UploadedByUserId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<UserNotification>(entity =>
        {
            entity.ToTable("Notifications");
            entity.HasIndex(x => new { x.RecipientUserId, x.ReadAt, x.CreatedAt });
            entity.Property(x => x.Type).HasMaxLength(64);
            entity.Property(x => x.Title).HasMaxLength(200);
            entity.Property(x => x.Body).HasMaxLength(1000);
            entity.HasOne<AppUser>().WithMany().HasForeignKey(x => x.RecipientUserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<WorkRequest>().WithMany().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ActivityEntry>(entity =>
        {
            entity.ToTable("ActivityEntries");
            entity.HasIndex(x => new { x.RequestId, x.CreatedAt });
            entity.Property(x => x.Type).HasMaxLength(64);
            entity.Property(x => x.Description).HasMaxLength(1000);
            entity.Property(x => x.MetadataJson).HasColumnType("jsonb");
            entity.HasOne<WorkRequest>().WithMany(x => x.ActivityEntries).HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ActorUserId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AuditEntry>(entity =>
        {
            entity.ToTable("AuditEntries");
            entity.HasIndex(x => x.CreatedAt);
            entity.HasIndex(x => x.ActorUserId);
            entity.HasIndex(x => new { x.EntityType, x.EntityId });
            entity.Property(x => x.Action).HasMaxLength(100);
            entity.Property(x => x.EntityType).HasMaxLength(100);
            entity.Property(x => x.EntityId).HasMaxLength(100);
            entity.Property(x => x.BeforeJson).HasColumnType("jsonb");
            entity.Property(x => x.AfterJson).HasColumnType("jsonb");
            entity.Property(x => x.IpAddress).HasMaxLength(64);
            entity.Property(x => x.UserAgent).HasMaxLength(500);
            entity.Property(x => x.CorrelationId).HasMaxLength(100);
            entity.HasOne<AppUser>().WithMany().HasForeignKey(x => x.ActorUserId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
