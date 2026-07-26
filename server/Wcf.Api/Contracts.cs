using Wcf.Core;

namespace Wcf.Api;

public sealed record LoginRequest(string Identifier, string Password, bool RememberMe = false);
public sealed record CreateDepartmentRequest(string Code, string Name, string? Description);
public sealed record UpdateDepartmentRequest(string Name, string? Description, bool IsActive);
public sealed record CreateUserRequest(string Email, string DisplayName, string? Password, Guid[] DepartmentIds, string[] Roles);
public sealed record UpdateUserRequest(string Email, string DisplayName, bool IsActive, Guid[] DepartmentIds, string[] Roles);
public sealed record ResetUserPasswordRequest(string NewPassword);
public sealed record UpdateStatusRequest(string Label, string Color, int SortOrder, bool IsActive);
public sealed record UpdateRolePermissionsRequest(string[] PermissionCodes);

public sealed record CreateWorkRequest(
    RequestType RequestType,
    string? WcfNumber,
    string? InvoiceNumber,
    string VendorName,
    decimal Amount,
    string Currency,
    string? PurchaseOrderNumber,
    string Title,
    string Description,
    Guid RequestingDepartmentId,
    RequestPriority Priority,
    DateTimeOffset? DueAt);

public sealed record UpdateWorkRequest(
    string? WcfNumber,
    string? InvoiceNumber,
    string VendorName,
    decimal Amount,
    string Currency,
    string? PurchaseOrderNumber,
    string Title,
    string Description,
    RequestPriority Priority,
    DateTimeOffset? DueAt,
    long Version);

public sealed record AssignmentRequest(Guid UserId, string? Reason, long Version);
public sealed record ApprovalRequest(Guid ApproverUserId, string? Comment, long Version);
public sealed record DecisionRequest(string? Comment, long Version);
public sealed record TransitionRequest(long Version);
public sealed record CommentRequest(string Body, Guid? ParentCommentId, CommentVisibility Visibility, Guid[]? MentionUserIds, Guid[]? VisibleDepartmentIds, Guid[]? VisibleRoleIds);

public sealed record PageResult<T>(IReadOnlyCollection<T> Items, int Page, int PageSize, int Total);
