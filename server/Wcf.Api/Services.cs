using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Wcf.Core;
using Wcf.Infrastructure;

namespace Wcf.Api;

public sealed class CurrentUser(IHttpContextAccessor accessor, AppDbContext db)
{
    public ClaimsPrincipal Principal => accessor.HttpContext?.User ?? new ClaimsPrincipal();
    public Guid Id => Guid.TryParse(Principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : Guid.Empty;
    public bool IsInRole(string role) => Principal.IsInRole(role);
    public bool IsAdministrator => IsInRole(RoleNames.Administrator);
    public bool IsAuditor => IsInRole(RoleNames.Auditor);

    public async Task<Guid[]> DepartmentIdsAsync(CancellationToken cancellationToken = default) =>
        await db.UserDepartments.Where(x => x.UserId == Id).Select(x => x.DepartmentId).ToArrayAsync(cancellationToken);

    public async Task<string[]> PermissionCodesAsync(CancellationToken cancellationToken = default)
    {
        if (IsAdministrator) return PermissionCodes.All.Keys.ToArray();
        return await (
            from ur in db.UserRoles
            join rp in db.RolePermissions on ur.RoleId equals rp.RoleId
            join p in db.Permissions on rp.PermissionId equals p.Id
            where ur.UserId == Id
            select p.Code).Distinct().ToArrayAsync(cancellationToken);
    }

    public async Task<bool> HasPermissionAsync(string permission, CancellationToken cancellationToken = default) =>
        IsAdministrator || (await PermissionCodesAsync(cancellationToken)).Contains(permission, StringComparer.Ordinal);
}

public sealed class RequestAccessService(AppDbContext db, CurrentUser current)
{
    public IQueryable<WorkRequest> VisibleRequests()
    {
        var query = db.WorkRequests.AsQueryable();
        if (current.IsAdministrator || current.IsAuditor) return query;
        var userId = current.Id;
        var departments = db.UserDepartments.Where(x => x.UserId == userId).Select(x => x.DepartmentId);
        return query.Where(x =>
            x.CreatedByUserId == userId ||
            (x.Status.Code != WorkflowStatusCodes.Draft &&
             (departments.Contains(x.RequestingDepartmentId) || departments.Contains(x.AssignedDepartmentId))));
    }

    public Task<bool> CanViewAsync(Guid requestId, CancellationToken cancellationToken = default) =>
        VisibleRequests().AnyAsync(x => x.Id == requestId, cancellationToken);

    public async Task<bool> CanViewInternalCommentAsync(RequestComment comment, CancellationToken cancellationToken = default)
    {
        if (comment.Visibility == CommentVisibility.Public || current.IsAdministrator || current.IsAuditor || comment.AuthorUserId == current.Id) return true;
        var departmentIds = await current.DepartmentIdsAsync(cancellationToken);
        if (comment.VisibleDepartments.Any(x => departmentIds.Contains(x.DepartmentId))) return true;
        var roleIds = await db.UserRoles.Where(x => x.UserId == current.Id).Select(x => x.RoleId).ToArrayAsync(cancellationToken);
        return comment.VisibleRoles.Any(x => roleIds.Contains(x.RoleId));
    }
}

public sealed class AuditService(AppDbContext db, CurrentUser current, IHttpContextAccessor accessor)
{
    public void Add(string action, string entityType, string? entityId, object? before = null, object? after = null)
    {
        var context = accessor.HttpContext;
        db.AuditEntries.Add(new AuditEntry
        {
            ActorUserId = current.Id == Guid.Empty ? null : current.Id,
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            BeforeJson = before is null ? null : JsonSerializer.Serialize(before),
            AfterJson = after is null ? null : JsonSerializer.Serialize(after),
            IpAddress = context?.Connection.RemoteIpAddress?.ToString(),
            UserAgent = context?.Request.Headers.UserAgent.ToString(),
            CorrelationId = context?.TraceIdentifier ?? Guid.NewGuid().ToString("N")
        });
    }
}

public sealed class NotificationHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var id = Context.UserIdentifier;
        if (!string.IsNullOrWhiteSpace(id)) await Groups.AddToGroupAsync(Context.ConnectionId, $"user:{id}");
        await base.OnConnectedAsync();
    }
}

public sealed class NotificationService(
    AppDbContext db,
    IHubContext<NotificationHub> hub,
    IEnumerable<INotificationChannel> channels,
    IConfiguration configuration,
    ILogger<NotificationService> logger)
{
    private static readonly string[] ExternalTypes =
    [
        "request.assigned", "approval.required", "approval.approve", "approval.reject",
        "approval.more-information", "request.overdue", "request.completed"
    ];

    public UserNotification Add(Guid recipientUserId, Guid? requestId, string type, string title, string body)
    {
        var notification = new UserNotification
        {
            RecipientUserId = recipientUserId,
            RequestId = requestId,
            Type = type,
            Title = title,
            Body = body
        };
        db.Notifications.Add(notification);
        return notification;
    }

    public async Task PublishAsync(UserNotification notification, CancellationToken cancellationToken = default)
    {
        await hub.Clients.Group($"user:{notification.RecipientUserId}").SendAsync("notification", new
        {
            notification.Id,
            notification.RequestId,
            notification.Type,
            notification.Title,
            notification.Body,
            notification.CreatedAt
        }, cancellationToken);

        if (!ExternalTypes.Contains(notification.Type, StringComparer.Ordinal)) return;
        var managerRoleNames = new[] { RoleNames.ItManager, RoleNames.DepartmentManager };
        var isManager = await (
            from userRole in db.UserRoles
            join role in db.Roles on userRole.RoleId equals role.Id
            where userRole.UserId == notification.RecipientUserId && managerRoleNames.Contains(role.Name!)
            select userRole.UserId).AnyAsync(cancellationToken);
        if (isManager && configuration.GetValue("Notifications:ManagerDigest:Enabled", true)) return;

        var recipient = await db.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Id == notification.RecipientUserId, cancellationToken);
        if (recipient?.Email is null) return;
        var baseUrl = configuration["PublicUrl"]?.TrimEnd('/');
        var requestUrl = notification.RequestId.HasValue && !string.IsNullOrWhiteSpace(baseUrl)
            ? $"{baseUrl}/requests/{notification.RequestId}"
            : baseUrl;
        var message = new ExternalNotificationMessage(
            recipient.Email,
            recipient.DisplayName,
            notification.Type,
            notification.Title,
            notification.Body,
            requestUrl);
        foreach (var channel in channels.Where(channel => channel.IsEnabled))
        {
            try { await channel.SendAsync(message, cancellationToken); }
            catch (Exception exception) { logger.LogError(exception, "{Channel} delivery failed for notification {NotificationId}.", channel.Name, notification.Id); }
        }
    }
}

public static class RequestMapping
{
    public static object Summary(WorkRequest request) => new
    {
        request.Id,
        request.RequestNumber,
        request.RequestType,
        request.WcfNumber,
        request.InvoiceNumber,
        request.VendorName,
        request.Amount,
        request.Currency,
        request.Title,
        request.Priority,
        Status = new { request.Status.Id, request.Status.Code, request.Status.Label, request.Status.Color },
        RequestingDepartment = new { request.RequestingDepartment.Id, request.RequestingDepartment.Name },
        AssignedDepartment = new { request.AssignedDepartment.Id, request.AssignedDepartment.Name },
        request.CreatedByUserId,
        request.AssignedEmployeeId,
        request.RequiredApproverId,
        request.CreatedAt,
        request.SubmittedAt,
        request.DueAt,
        request.CompletedAt,
        IsOverdue = request.DueAt < DateTimeOffset.UtcNow && request.CompletedAt == null && request.Status.Code != WorkflowStatusCodes.Rejected && request.Status.Code != WorkflowStatusCodes.Cancelled,
        request.Version
    };

    public static object Detail(WorkRequest request, IReadOnlyDictionary<Guid, string> userNames) => new
    {
        Summary = Summary(request),
        request.Description,
        request.PurchaseOrderNumber,
        CreatorName = userNames.GetValueOrDefault(request.CreatedByUserId, "Unknown user"),
        AssignedEmployeeName = request.AssignedEmployeeId is null ? null : userNames.GetValueOrDefault(request.AssignedEmployeeId.Value, "Unknown user"),
        RequiredApproverName = request.RequiredApproverId is null ? null : userNames.GetValueOrDefault(request.RequiredApproverId.Value, "Unknown user"),
        Approvals = request.Approvals.OrderByDescending(x => x.RequestedAt).Select(x => new
        {
            x.Id,
            x.ApproverUserId,
            ApproverName = userNames.GetValueOrDefault(x.ApproverUserId, "Unknown user"),
            x.Decision,
            x.Comment,
            x.PreviousStatusCode,
            x.NewStatusCode,
            x.RequestedAt,
            x.DecidedAt
        }),
        Attachments = request.Attachments.OrderByDescending(x => x.CreatedAt).Select(x => new
        {
            x.Id, x.OriginalFileName, x.ContentType, x.Size, x.UploadedByUserId, UploaderName = userNames.GetValueOrDefault(x.UploadedByUserId, "Unknown user"), x.CreatedAt
        })
    };
}
