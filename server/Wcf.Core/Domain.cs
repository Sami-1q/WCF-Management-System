namespace Wcf.Core;

public enum RequestType { Wcf, Invoice, Both }
public enum RequestPriority { Low, Normal, High, Urgent }
public enum ApprovalDecision { Pending, Approved, Rejected, MoreInformationRequired }
public enum CommentVisibility { Public, Internal }

public static class WorkflowStatusCodes
{
    public const string Draft = "DRAFT";
    public const string Submitted = "SUBMITTED";
    public const string UnderReview = "UNDER_REVIEW";
    public const string PendingItApproval = "PENDING_IT_APPROVAL";
    public const string PendingDepartmentApproval = "PENDING_DEPARTMENT_APPROVAL";
    public const string MoreInformationRequired = "MORE_INFORMATION_REQUIRED";
    public const string Approved = "APPROVED";
    public const string Rejected = "REJECTED";
    public const string InProgress = "IN_PROGRESS";
    public const string Completed = "COMPLETED";
    public const string Cancelled = "CANCELLED";
}

public static class RoleNames
{
    public const string Administrator = "System Administrator";
    public const string Purchasing = "Purchasing Employee";
    public const string ItEmployee = "IT Employee";
    public const string ItManager = "IT Manager";
    public const string DepartmentManager = "Department Manager";
    public const string Viewer = "Viewer";
    public const string Auditor = "Auditor";
    public static readonly string[] All = [Administrator, Purchasing, ItEmployee, ItManager, DepartmentManager, Viewer, Auditor];
}

public static class PermissionCodes
{
    public const string RequestsCreate = "requests.create";
    public const string RequestsViewDepartment = "requests.view.department";
    public const string RequestsViewAll = "requests.view.all";
    public const string RequestsAssign = "requests.assign";
    public const string RequestsApprove = "requests.approve";
    public const string RequestsComment = "requests.comment";
    public const string RequestsInternalNote = "requests.internal-note";
    public const string RequestsComplete = "requests.complete";
    public const string ReportsView = "reports.view";
    public const string ReportsExport = "reports.export";
    public const string AuditView = "audit.view";
    public const string AdminUsers = "admin.users";
    public const string AdminDepartments = "admin.departments";
    public const string AdminRoles = "admin.roles";
    public const string AdminStatuses = "admin.statuses";

    public static readonly IReadOnlyDictionary<string, string> All = new Dictionary<string, string>
    {
        [RequestsCreate] = "Create WCF and invoice requests",
        [RequestsViewDepartment] = "View requests for permitted departments",
        [RequestsViewAll] = "View all requests",
        [RequestsAssign] = "Assign and route requests",
        [RequestsApprove] = "Make approval decisions",
        [RequestsComment] = "Add request comments",
        [RequestsInternalNote] = "Add internal notes",
        [RequestsComplete] = "Start and complete approved work",
        [ReportsView] = "View reports",
        [ReportsExport] = "Export reports",
        [AuditView] = "View the audit log",
        [AdminUsers] = "Manage users",
        [AdminDepartments] = "Manage departments",
        [AdminRoles] = "Manage roles and permissions",
        [AdminStatuses] = "Manage status presentation"
    };
}

public abstract class Entity
{
    public Guid Id { get; set; } = Guid.NewGuid();
}

public sealed class Department : Entity
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class UserDepartment
{
    public Guid UserId { get; set; }
    public Guid DepartmentId { get; set; }
    public bool IsPrimary { get; set; }
    public Department Department { get; set; } = null!;
}

public sealed class Permission : Entity
{
    public required string Code { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
}

public sealed class RolePermission
{
    public Guid RoleId { get; set; }
    public Guid PermissionId { get; set; }
    public Permission Permission { get; set; } = null!;
}

public sealed class RequestStatus : Entity
{
    public required string Code { get; set; }
    public required string Label { get; set; }
    public required string Color { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsCore { get; set; } = true;
}

public sealed class WorkRequest : Entity
{
    public required string RequestNumber { get; set; }
    public RequestType RequestType { get; set; }
    public string? WcfNumber { get; set; }
    public string? InvoiceNumber { get; set; }
    public required string VendorName { get; set; }
    public decimal Amount { get; set; }
    public required string Currency { get; set; }
    public string? PurchaseOrderNumber { get; set; }
    public required string Title { get; set; }
    public required string Description { get; set; }
    public Guid RequestingDepartmentId { get; set; }
    public Department RequestingDepartment { get; set; } = null!;
    public Guid AssignedDepartmentId { get; set; }
    public Department AssignedDepartment { get; set; } = null!;
    public Guid CreatedByUserId { get; set; }
    public Guid? AssignedEmployeeId { get; set; }
    public Guid? RequiredApproverId { get; set; }
    public Guid StatusId { get; set; }
    public RequestStatus Status { get; set; } = null!;
    public RequestPriority Priority { get; set; } = RequestPriority.Normal;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SubmittedAt { get; set; }
    public DateTimeOffset? DueAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public long Version { get; set; } = 1;
    public List<RequestAssignment> Assignments { get; set; } = [];
    public List<Approval> Approvals { get; set; } = [];
    public List<RequestComment> Comments { get; set; } = [];
    public List<RequestAttachment> Attachments { get; set; } = [];
    public List<ActivityEntry> ActivityEntries { get; set; } = [];
}

public sealed class RequestAssignment : Entity
{
    public Guid RequestId { get; set; }
    public Guid AssignedToUserId { get; set; }
    public Guid AssignedByUserId { get; set; }
    public Guid DepartmentId { get; set; }
    public string? Reason { get; set; }
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? EndedAt { get; set; }
}

public sealed class Approval : Entity
{
    public Guid RequestId { get; set; }
    public Guid ApproverUserId { get; set; }
    public ApprovalDecision Decision { get; set; } = ApprovalDecision.Pending;
    public string? Comment { get; set; }
    public required string PreviousStatusCode { get; set; }
    public string? NewStatusCode { get; set; }
    public DateTimeOffset RequestedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? DecidedAt { get; set; }
}

public sealed class RequestComment : Entity
{
    public Guid RequestId { get; set; }
    public Guid? ParentCommentId { get; set; }
    public Guid AuthorUserId { get; set; }
    public required string Body { get; set; }
    public CommentVisibility Visibility { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<CommentMention> Mentions { get; set; } = [];
    public List<CommentVisibleDepartment> VisibleDepartments { get; set; } = [];
    public List<CommentVisibleRole> VisibleRoles { get; set; } = [];
}

public sealed class CommentMention
{
    public Guid CommentId { get; set; }
    public Guid UserId { get; set; }
}

public sealed class CommentVisibleDepartment
{
    public Guid CommentId { get; set; }
    public Guid DepartmentId { get; set; }
}

public sealed class CommentVisibleRole
{
    public Guid CommentId { get; set; }
    public Guid RoleId { get; set; }
}

public sealed class RequestAttachment : Entity
{
    public Guid RequestId { get; set; }
    public Guid? CommentId { get; set; }
    public Guid UploadedByUserId { get; set; }
    public required string OriginalFileName { get; set; }
    public required string StorageKey { get; set; }
    public required string ContentType { get; set; }
    public long Size { get; set; }
    public required string Sha256 { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class UserNotification : Entity
{
    public Guid RecipientUserId { get; set; }
    public Guid? RequestId { get; set; }
    public required string Type { get; set; }
    public required string Title { get; set; }
    public required string Body { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReadAt { get; set; }
}

public sealed class ActivityEntry : Entity
{
    public Guid RequestId { get; set; }
    public Guid? ActorUserId { get; set; }
    public required string Type { get; set; }
    public required string Description { get; set; }
    public string? MetadataJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class AuditEntry : Entity
{
    public Guid? ActorUserId { get; set; }
    public required string Action { get; set; }
    public required string EntityType { get; set; }
    public string? EntityId { get; set; }
    public string? BeforeJson { get; set; }
    public string? AfterJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public required string CorrelationId { get; set; }
}

public sealed record StoredFile(string StorageKey, long Size, string Sha256);
public sealed record FileScanResult(bool IsClean, string? ThreatName = null);
public sealed record ExternalNotificationMessage(
    string RecipientEmail,
    string RecipientDisplayName,
    string Type,
    string Title,
    string Body,
    string? RequestUrl);

public interface IFileStorage
{
    Task<StoredFile> SaveAsync(Stream content, string extension, CancellationToken cancellationToken);
    Task<Stream> OpenReadAsync(string storageKey, CancellationToken cancellationToken);
    Task DeleteAsync(string storageKey, CancellationToken cancellationToken);
}

public interface IFileScanner
{
    Task<FileScanResult> ScanAsync(Stream content, CancellationToken cancellationToken);
}

public interface INotificationChannel
{
    string Name { get; }
    bool IsEnabled { get; }
    Task SendAsync(ExternalNotificationMessage message, CancellationToken cancellationToken);
}

public interface IWorkflowService
{
    bool CanTransition(string from, string to);
    IReadOnlyCollection<string> AllowedTransitions(string from);
}

public sealed class WorkflowService : IWorkflowService
{
    private static readonly IReadOnlyDictionary<string, string[]> Transitions = new Dictionary<string, string[]>
    {
        [WorkflowStatusCodes.Draft] = [WorkflowStatusCodes.Submitted, WorkflowStatusCodes.Cancelled],
        [WorkflowStatusCodes.Submitted] = [WorkflowStatusCodes.UnderReview, WorkflowStatusCodes.Cancelled],
        [WorkflowStatusCodes.UnderReview] = [WorkflowStatusCodes.PendingItApproval, WorkflowStatusCodes.Cancelled],
        [WorkflowStatusCodes.PendingItApproval] = [WorkflowStatusCodes.Approved, WorkflowStatusCodes.Rejected, WorkflowStatusCodes.MoreInformationRequired],
        [WorkflowStatusCodes.MoreInformationRequired] = [WorkflowStatusCodes.UnderReview, WorkflowStatusCodes.Cancelled],
        [WorkflowStatusCodes.Approved] = [WorkflowStatusCodes.InProgress, WorkflowStatusCodes.Cancelled],
        [WorkflowStatusCodes.InProgress] = [WorkflowStatusCodes.Completed, WorkflowStatusCodes.Cancelled],
        [WorkflowStatusCodes.Rejected] = [],
        [WorkflowStatusCodes.Completed] = [],
        [WorkflowStatusCodes.Cancelled] = []
    };

    public bool CanTransition(string from, string to) =>
        Transitions.TryGetValue(from, out var values) && values.Contains(to, StringComparer.Ordinal);

    public IReadOnlyCollection<string> AllowedTransitions(string from) =>
        Transitions.TryGetValue(from, out var values) ? values : [];
}
