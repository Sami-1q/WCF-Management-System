using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Wcf.Core;
using Wcf.Infrastructure;

namespace Wcf.Api;

public static class RequestEndpoints
{
    private static readonly HashSet<string> TerminalStatuses = [WorkflowStatusCodes.Rejected, WorkflowStatusCodes.Completed, WorkflowStatusCodes.Cancelled];
    private static readonly Dictionary<string, (string[] ContentTypes, byte[][] Signatures)> AllowedFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = (["application/pdf"], ["%PDF"u8.ToArray()]),
        [".png"] = (["image/png"], [new byte[] { 0x89, 0x50, 0x4E, 0x47 }]),
        [".jpg"] = (["image/jpeg"], [new byte[] { 0xFF, 0xD8, 0xFF }]),
        [".jpeg"] = (["image/jpeg"], [new byte[] { 0xFF, 0xD8, 0xFF }]),
        [".docx"] = (["application/vnd.openxmlformats-officedocument.wordprocessingml.document", "application/zip", "application/octet-stream"], [new byte[] { 0x50, 0x4B, 0x03, 0x04 }]),
        [".xlsx"] = (["application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "application/zip", "application/octet-stream"], [new byte[] { 0x50, 0x4B, 0x03, 0x04 }])
    };

    public static IEndpointRouteBuilder MapRequestEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/requests").RequireAuthorization().WithTags("Requests");

        app.MapGet("/api/v1/lookups", async (AppDbContext db, CancellationToken ct) =>
        {
            var managerRole = await db.Roles.SingleAsync(x => x.Name == RoleNames.ItManager, ct);
            var employeeRole = await db.Roles.SingleAsync(x => x.Name == RoleNames.ItEmployee, ct);
            var managers = await (from user in db.Users
                                  join ur in db.UserRoles on user.Id equals ur.UserId
                                  where ur.RoleId == managerRole.Id && user.IsActive
                                  orderby user.DisplayName
                                  select new { user.Id, user.DisplayName, user.Email }).ToArrayAsync(ct);
            var employees = await (from user in db.Users
                                   join ur in db.UserRoles on user.Id equals ur.UserId
                                   where ur.RoleId == employeeRole.Id && user.IsActive
                                   orderby user.DisplayName
                                   select new { user.Id, user.DisplayName, user.Email }).ToArrayAsync(ct);
            return Results.Ok(new
            {
                Departments = await db.Departments.Where(x => x.IsActive).OrderBy(x => x.Name).Select(x => new { x.Id, x.Code, x.Name }).ToArrayAsync(ct),
                Statuses = await db.RequestStatuses.Where(x => x.IsActive).OrderBy(x => x.SortOrder).Select(x => new { x.Id, x.Code, x.Label, x.Color }).ToArrayAsync(ct),
                ItManagers = managers,
                ItEmployees = employees,
                Users = await db.Users.Where(x => x.IsActive).OrderBy(x => x.DisplayName).Select(x => new { x.Id, x.DisplayName, x.Email }).ToArrayAsync(ct),
                Roles = await db.Roles.OrderBy(x => x.Name).Select(x => new { x.Id, x.Name }).ToArrayAsync(ct)
            });
        }).RequireAuthorization().WithTags("Lookups");

        group.MapGet("/", async (
            string? search, string? status, string? priority, Guid? departmentId, Guid? approverId,
            DateTimeOffset? submittedFrom, DateTimeOffset? submittedTo, DateTimeOffset? dueFrom, DateTimeOffset? dueTo,
            decimal? amountMin, decimal? amountMax, int page, int pageSize,
            RequestAccessService access, AppDbContext db, CancellationToken ct) =>
        {
            page = Math.Max(1, page == 0 ? 1 : page);
            pageSize = Math.Clamp(pageSize == 0 ? 20 : pageSize, 1, 100);
            IQueryable<WorkRequest> query = access.VisibleRequests().AsNoTracking()
                .Include(x => x.Status).Include(x => x.RequestingDepartment).Include(x => x.AssignedDepartment);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                query = query.Where(x => EF.Functions.ILike(x.RequestNumber, $"%{term}%") ||
                    (x.WcfNumber != null && EF.Functions.ILike(x.WcfNumber, $"%{term}%")) ||
                    (x.InvoiceNumber != null && EF.Functions.ILike(x.InvoiceNumber, $"%{term}%")) ||
                    EF.Functions.ILike(x.VendorName, $"%{term}%") || EF.Functions.ILike(x.Title, $"%{term}%"));
            }
            if (!string.IsNullOrWhiteSpace(status)) query = query.Where(x => x.Status.Code == status);
            if (Enum.TryParse<RequestPriority>(priority, true, out var parsedPriority)) query = query.Where(x => x.Priority == parsedPriority);
            if (departmentId.HasValue) query = query.Where(x => x.RequestingDepartmentId == departmentId || x.AssignedDepartmentId == departmentId);
            if (approverId.HasValue) query = query.Where(x => x.RequiredApproverId == approverId);
            if (submittedFrom.HasValue) query = query.Where(x => x.SubmittedAt >= submittedFrom);
            if (submittedTo.HasValue) query = query.Where(x => x.SubmittedAt <= submittedTo);
            if (dueFrom.HasValue) query = query.Where(x => x.DueAt >= dueFrom);
            if (dueTo.HasValue) query = query.Where(x => x.DueAt <= dueTo);
            if (amountMin.HasValue) query = query.Where(x => x.Amount >= amountMin);
            if (amountMax.HasValue) query = query.Where(x => x.Amount <= amountMax);
            var total = await query.CountAsync(ct);
            var items = await query.OrderByDescending(x => x.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize).ToArrayAsync(ct);
            return Results.Ok(new PageResult<object>(items.Select(RequestMapping.Summary).ToArray(), page, pageSize, total));
        });

        group.MapPost("/", async (CreateWorkRequest input, CurrentUser current, AppDbContext db, RequestNumberGenerator numbers, AuditService audit, CancellationToken ct) =>
        {
            if (!current.IsAdministrator && !current.IsInRole(RoleNames.Purchasing)) return Results.Forbid();
            var validation = Validate(input);
            if (validation is not null) return validation;
            var allowedDepartments = await current.DepartmentIdsAsync(ct);
            if (!current.IsAdministrator && !allowedDepartments.Contains(input.RequestingDepartmentId)) return Results.Forbid();
            var requestingDepartment = await db.Departments.SingleOrDefaultAsync(x => x.Id == input.RequestingDepartmentId && x.IsActive, ct);
            var itDepartment = await db.Departments.SingleAsync(x => x.Code == "IT" && x.IsActive, ct);
            var draft = await Status(db, WorkflowStatusCodes.Draft, ct);
            if (requestingDepartment is null) return ValidationProblem("Requesting department is invalid.");
            var id = Guid.NewGuid();
            var request = new WorkRequest
            {
                Id = id,
                RequestNumber = await numbers.NextAsync(ct),
                RequestType = input.RequestType,
                WcfNumber = Clean(input.WcfNumber),
                InvoiceNumber = Clean(input.InvoiceNumber),
                VendorName = input.VendorName.Trim(),
                Amount = input.Amount,
                Currency = input.Currency.Trim().ToUpperInvariant(),
                PurchaseOrderNumber = Clean(input.PurchaseOrderNumber),
                Title = input.Title.Trim(),
                Description = input.Description.Trim(),
                RequestingDepartmentId = requestingDepartment.Id,
                AssignedDepartmentId = itDepartment.Id,
                CreatedByUserId = current.Id,
                StatusId = draft.Id,
                Status = draft,
                Priority = input.Priority,
                DueAt = input.DueAt?.ToUniversalTime()
            };
            db.WorkRequests.Add(request);
            AddActivity(db, request.Id, current.Id, "request.created", "Request created as a draft.");
            audit.Add("request.create", "Request", request.Id.ToString(), after: new { request.RequestNumber, request.Title, Status = draft.Code });
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/requests/{request.Id}", RequestMapping.Summary(request));
        });

        group.MapGet("/{id:guid}", async (Guid id, RequestAccessService access, AppDbContext db, CancellationToken ct) =>
        {
            if (!await access.CanViewAsync(id, ct)) return Results.NotFound();
            var request = await db.WorkRequests.AsNoTracking()
                .Include(x => x.Status).Include(x => x.RequestingDepartment).Include(x => x.AssignedDepartment)
                .Include(x => x.Approvals).Include(x => x.Attachments)
                .SingleAsync(x => x.Id == id, ct);
            var ids = new[] { request.CreatedByUserId, request.AssignedEmployeeId, request.RequiredApproverId }
                .Where(x => x.HasValue).Select(x => x!.Value)
                .Concat(request.Approvals.Select(x => x.ApproverUserId)).Concat(request.Attachments.Select(x => x.UploadedByUserId)).Distinct().ToArray();
            var names = await db.Users.Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
            return Results.Ok(RequestMapping.Detail(request, names));
        });

        group.MapPut("/{id:guid}", async (Guid id, UpdateWorkRequest input, CurrentUser current, AppDbContext db, AuditService audit, CancellationToken ct) =>
        {
            var request = await Load(db, id, ct);
            if (request is null) return Results.NotFound();
            if (request.CreatedByUserId != current.Id && !current.IsAdministrator) return Results.Forbid();
            if (request.Status.Code != WorkflowStatusCodes.Draft && request.Status.Code != WorkflowStatusCodes.MoreInformationRequired) return Results.Problem("Only drafts or requests awaiting information can be edited.", statusCode: 409);
            if (request.Version != input.Version) return ConflictVersion(request.Version);
            if (input.Amount <= 0 || string.IsNullOrWhiteSpace(input.VendorName) || string.IsNullOrWhiteSpace(input.Title)) return ValidationProblem("Vendor, amount, and title are required.");
            var before = new { request.Title, request.Amount, request.Version };
            request.WcfNumber = Clean(input.WcfNumber);
            request.InvoiceNumber = Clean(input.InvoiceNumber);
            request.VendorName = input.VendorName.Trim();
            request.Amount = input.Amount;
            request.Currency = input.Currency.Trim().ToUpperInvariant();
            request.PurchaseOrderNumber = Clean(input.PurchaseOrderNumber);
            request.Title = input.Title.Trim();
            request.Description = input.Description.Trim();
            request.Priority = input.Priority;
            request.DueAt = input.DueAt?.ToUniversalTime();
            Touch(request);
            AddActivity(db, id, current.Id, "request.updated", "Request information updated.");
            audit.Add("request.update", "Request", id.ToString(), before, new { request.Title, request.Amount, request.Version });
            await Save(db, ct);
            return Results.Ok(RequestMapping.Summary(request));
        });

        group.MapPost("/{id:guid}/submit", async (Guid id, TransitionRequest input, CurrentUser current, AppDbContext db, AuditService audit, NotificationService notifications, CancellationToken ct) =>
        {
            var request = await Load(db, id, ct);
            if (request is null) return Results.NotFound();
            if (request.CreatedByUserId != current.Id && !current.IsAdministrator) return Results.Forbid();
            if (request.Version != input.Version) return ConflictVersion(request.Version);
            var result = await Transition(db, request, WorkflowStatusCodes.Submitted, current.Id, audit, "request.submitted", "Request submitted to IT.", ct);
            if (result is not null) return result;
            request.SubmittedAt = DateTimeOffset.UtcNow;
            var recipients = await UsersInRole(db, RoleNames.ItEmployee, request.AssignedDepartmentId, ct);
            var notes = recipients.Select(userId => notifications.Add(userId, request.Id, "request.submitted", "New request submitted", $"{request.RequestNumber} is ready for IT review.")).ToArray();
            await Save(db, ct);
            foreach (var note in notes) await notifications.PublishAsync(note, ct);
            return Results.Ok(RequestMapping.Summary(request));
        });

        group.MapPost("/{id:guid}/claim", async (Guid id, TransitionRequest input, CurrentUser current, AppDbContext db, AuditService audit, NotificationService notifications, CancellationToken ct) =>
        {
            if (!current.IsAdministrator && !current.IsInRole(RoleNames.ItEmployee)) return Results.Forbid();
            var request = await Load(db, id, ct);
            if (request is null) return Results.NotFound();
            if (request.Version != input.Version) return ConflictVersion(request.Version);
            var departments = await current.DepartmentIdsAsync(ct);
            if (!current.IsAdministrator && !departments.Contains(request.AssignedDepartmentId)) return Results.Forbid();
            var result = await Transition(db, request, WorkflowStatusCodes.UnderReview, current.Id, audit, "request.claimed", "Request claimed for IT review.", ct);
            if (result is not null) return result;
            await CloseAssignments(db, request.Id, ct);
            request.AssignedEmployeeId = current.Id;
            db.RequestAssignments.Add(new RequestAssignment { RequestId = id, AssignedToUserId = current.Id, AssignedByUserId = current.Id, DepartmentId = request.AssignedDepartmentId, Reason = "Claimed" });
            var note = notifications.Add(request.CreatedByUserId, id, "request.review", "Request under review", $"{request.RequestNumber} is now under IT review.");
            await Save(db, ct);
            await notifications.PublishAsync(note, ct);
            return Results.Ok(RequestMapping.Summary(request));
        });

        group.MapPost("/{id:guid}/assign", async (Guid id, AssignmentRequest input, CurrentUser current, AppDbContext db, AuditService audit, NotificationService notifications, CancellationToken ct) =>
        {
            if (!await current.HasPermissionAsync(PermissionCodes.RequestsAssign, ct)) return Results.Forbid();
            var request = await Load(db, id, ct);
            if (request is null) return Results.NotFound();
            if (request.Version != input.Version) return ConflictVersion(request.Version);
            if (TerminalStatuses.Contains(request.Status.Code)) return Results.Problem("A terminal request cannot be reassigned.", statusCode: 409);
            var employeeRole = await db.Roles.SingleAsync(x => x.Name == RoleNames.ItEmployee, ct);
            var validEmployee = await db.Users.AnyAsync(x => x.Id == input.UserId && x.IsActive, ct)
                && await db.UserRoles.AnyAsync(x => x.UserId == input.UserId && x.RoleId == employeeRole.Id, ct)
                && await db.UserDepartments.AnyAsync(x => x.UserId == input.UserId && x.DepartmentId == request.AssignedDepartmentId, ct);
            if (!validEmployee) return ValidationProblem("The selected user is not an active IT employee in the assigned department.");
            await CloseAssignments(db, request.Id, ct);
            request.AssignedEmployeeId = input.UserId;
            if (request.Status.Code == WorkflowStatusCodes.Submitted) request.Status = await Status(db, WorkflowStatusCodes.UnderReview, ct);
            request.StatusId = request.Status.Id;
            db.RequestAssignments.Add(new RequestAssignment { RequestId = id, AssignedToUserId = input.UserId, AssignedByUserId = current.Id, DepartmentId = request.AssignedDepartmentId, Reason = Clean(input.Reason) });
            Touch(request);
            AddActivity(db, id, current.Id, "request.assigned", "Request assigned to an IT employee.");
            audit.Add("request.assign", "Request", id.ToString(), after: new { input.UserId, input.Reason });
            var note = notifications.Add(input.UserId, id, "request.assigned", "Request assigned to you", $"{request.RequestNumber} has been assigned to you.");
            await Save(db, ct);
            await notifications.PublishAsync(note, ct);
            return Results.Ok(RequestMapping.Summary(request));
        });

        group.MapPost("/{id:guid}/request-approval", async (Guid id, ApprovalRequest input, CurrentUser current, AppDbContext db, AuditService audit, NotificationService notifications, CancellationToken ct) =>
        {
            if (!current.IsAdministrator && !current.IsInRole(RoleNames.ItEmployee)) return Results.Forbid();
            var request = await Load(db, id, ct);
            if (request is null) return Results.NotFound();
            if (request.AssignedEmployeeId != current.Id && !current.IsAdministrator) return Results.Forbid();
            if (request.Version != input.Version) return ConflictVersion(request.Version);
            var role = await db.Roles.SingleAsync(x => x.Name == RoleNames.ItManager, ct);
            var validApprover = await db.Users.AnyAsync(x => x.Id == input.ApproverUserId && x.IsActive, ct)
                && await db.UserRoles.AnyAsync(x => x.UserId == input.ApproverUserId && x.RoleId == role.Id, ct)
                && await db.UserDepartments.AnyAsync(x => x.UserId == input.ApproverUserId && x.DepartmentId == request.AssignedDepartmentId, ct);
            if (!validApprover) return ValidationProblem("The selected approver is not an active IT Manager in this department.");
            var previous = request.Status.Code;
            var result = await Transition(db, request, WorkflowStatusCodes.PendingItApproval, current.Id, audit, "approval.requested", "IT Manager approval requested.", ct);
            if (result is not null) return result;
            request.RequiredApproverId = input.ApproverUserId;
            db.Approvals.Add(new Approval { RequestId = id, ApproverUserId = input.ApproverUserId, Comment = Clean(input.Comment), PreviousStatusCode = previous });
            var note = notifications.Add(input.ApproverUserId, id, "approval.required", "Approval required", $"{request.RequestNumber} requires your decision.");
            await Save(db, ct);
            await notifications.PublishAsync(note, ct);
            return Results.Ok(RequestMapping.Summary(request));
        });

        group.MapPost("/{id:guid}/approvals/{decision}", async (Guid id, string decision, DecisionRequest input, CurrentUser current, AppDbContext db, AuditService audit, NotificationService notifications, CancellationToken ct) =>
        {
            var request = await Load(db, id, ct);
            if (request is null) return Results.NotFound();
            if (request.RequiredApproverId != current.Id && !current.IsAdministrator) return Results.Forbid();
            if (request.Version != input.Version) return ConflictVersion(request.Version);
            if (request.Status.Code != WorkflowStatusCodes.PendingItApproval) return Results.Problem("This request is not waiting for approval.", statusCode: 409);
            var approval = await db.Approvals.Where(x => x.RequestId == id && x.Decision == ApprovalDecision.Pending).OrderByDescending(x => x.RequestedAt).FirstOrDefaultAsync(ct);
            if (approval is null) return Results.Problem("No pending approval record was found.", statusCode: 409);
            var (target, approvalDecision, description, notificationTitle) = decision.ToLowerInvariant() switch
            {
                "approve" => (WorkflowStatusCodes.Approved, ApprovalDecision.Approved, "Request approved by IT Manager.", "Request approved"),
                "reject" => (WorkflowStatusCodes.Rejected, ApprovalDecision.Rejected, "Request rejected by IT Manager.", "Request rejected"),
                "more-information" => (WorkflowStatusCodes.MoreInformationRequired, ApprovalDecision.MoreInformationRequired, "IT Manager requested more information.", "More information required"),
                _ => (string.Empty, ApprovalDecision.Pending, string.Empty, string.Empty)
            };
            if (string.IsNullOrEmpty(target)) return Results.NotFound();
            if (approvalDecision != ApprovalDecision.Approved && string.IsNullOrWhiteSpace(input.Comment)) return ValidationProblem("A comment is required for rejection or information requests.");
            var result = await Transition(db, request, target, current.Id, audit, $"approval.{decision}", description, ct);
            if (result is not null) return result;
            approval.Decision = approvalDecision;
            approval.Comment = Clean(input.Comment);
            approval.DecidedAt = DateTimeOffset.UtcNow;
            approval.NewStatusCode = target;
            var recipients = new[] { request.CreatedByUserId, request.AssignedEmployeeId }.Where(x => x.HasValue).Select(x => x!.Value).Distinct();
            var notes = recipients.Select(userId => notifications.Add(userId, id, $"approval.{decision}", notificationTitle, $"{request.RequestNumber}: {description}")).ToArray();
            await Save(db, ct);
            foreach (var note in notes) await notifications.PublishAsync(note, ct);
            return Results.Ok(RequestMapping.Summary(request));
        });

        group.MapPost("/{id:guid}/information-supplied", async (Guid id, TransitionRequest input, CurrentUser current, AppDbContext db, AuditService audit, NotificationService notifications, CancellationToken ct) =>
        {
            var request = await Load(db, id, ct);
            if (request is null) return Results.NotFound();
            if (request.CreatedByUserId != current.Id && !current.IsAdministrator) return Results.Forbid();
            if (request.Version != input.Version) return ConflictVersion(request.Version);
            var result = await Transition(db, request, WorkflowStatusCodes.UnderReview, current.Id, audit, "request.information_supplied", "Requested information supplied; returned to IT review.", ct);
            if (result is not null) return result;
            if (request.AssignedEmployeeId.HasValue)
            {
                var note = notifications.Add(request.AssignedEmployeeId.Value, id, "request.information_supplied", "Information supplied", $"{request.RequestNumber} is ready for review again.");
                await Save(db, ct);
                await notifications.PublishAsync(note, ct);
            }
            else await Save(db, ct);
            return Results.Ok(RequestMapping.Summary(request));
        });

        group.MapPost("/{id:guid}/start", async (Guid id, TransitionRequest input, CurrentUser current, AppDbContext db, AuditService audit, CancellationToken ct) =>
        {
            if (!await current.HasPermissionAsync(PermissionCodes.RequestsComplete, ct)) return Results.Forbid();
            return await SimpleTransition(id, input.Version, WorkflowStatusCodes.InProgress, "request.started", "Approved work started.", current, db, audit, ct);
        });

        group.MapPost("/{id:guid}/complete", async (Guid id, TransitionRequest input, CurrentUser current, AppDbContext db, AuditService audit, NotificationService notifications, CancellationToken ct) =>
        {
            if (!await current.HasPermissionAsync(PermissionCodes.RequestsComplete, ct)) return Results.Forbid();
            var request = await Load(db, id, ct);
            if (request is null) return Results.NotFound();
            if (request.Version != input.Version) return ConflictVersion(request.Version);
            var result = await Transition(db, request, WorkflowStatusCodes.Completed, current.Id, audit, "request.completed", "Request completed.", ct);
            if (result is not null) return result;
            request.CompletedAt = DateTimeOffset.UtcNow;
            var note = notifications.Add(request.CreatedByUserId, id, "request.completed", "Request completed", $"{request.RequestNumber} has been completed.");
            await Save(db, ct);
            await notifications.PublishAsync(note, ct);
            return Results.Ok(RequestMapping.Summary(request));
        });

        group.MapPost("/{id:guid}/cancel", async (Guid id, TransitionRequest input, CurrentUser current, AppDbContext db, AuditService audit, CancellationToken ct) =>
        {
            var request = await Load(db, id, ct);
            if (request is null) return Results.NotFound();
            if (request.CreatedByUserId != current.Id && !current.IsAdministrator) return Results.Forbid();
            if (request.Version != input.Version) return ConflictVersion(request.Version);
            return await SimpleTransition(id, input.Version, WorkflowStatusCodes.Cancelled, "request.cancelled", "Request cancelled.", current, db, audit, ct, request);
        });

        group.MapGet("/{id:guid}/comments", async (Guid id, RequestAccessService access, CurrentUser current, AppDbContext db, CancellationToken ct) =>
        {
            if (!await access.CanViewAsync(id, ct)) return Results.NotFound();
            var comments = await db.RequestComments.AsNoTracking().Where(x => x.RequestId == id)
                .Include(x => x.Mentions).Include(x => x.VisibleDepartments).Include(x => x.VisibleRoles)
                .OrderBy(x => x.CreatedAt).ToArrayAsync(ct);
            var visible = new List<RequestComment>();
            foreach (var comment in comments) if (await access.CanViewInternalCommentAsync(comment, ct)) visible.Add(comment);
            var userIds = visible.Select(x => x.AuthorUserId).Concat(visible.SelectMany(x => x.Mentions.Select(m => m.UserId))).Distinct().ToArray();
            var names = await db.Users.Where(x => userIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
            return Results.Ok(visible.Select(x => new
            {
                x.Id, x.ParentCommentId, x.AuthorUserId, AuthorName = names.GetValueOrDefault(x.AuthorUserId, "Unknown user"), x.Body, x.Visibility, x.CreatedAt,
                Mentions = x.Mentions.Select(m => new { m.UserId, Name = names.GetValueOrDefault(m.UserId, "Unknown user") }),
                VisibleDepartmentIds = x.VisibleDepartments.Select(d => d.DepartmentId), VisibleRoleIds = x.VisibleRoles.Select(r => r.RoleId)
            }));
        });

        group.MapPost("/{id:guid}/comments", async (Guid id, CommentRequest input, CurrentUser current, RequestAccessService access, AppDbContext db, AuditService audit, NotificationService notifications, CancellationToken ct) =>
        {
            if (!await access.CanViewAsync(id, ct)) return Results.NotFound();
            if (!await current.HasPermissionAsync(PermissionCodes.RequestsComment, ct) && !current.IsAdministrator) return Results.Forbid();
            if (string.IsNullOrWhiteSpace(input.Body) || input.Body.Trim().Length > 8000) return ValidationProblem("Comment text is required and must be under 8,000 characters.");
            if (input.ParentCommentId.HasValue && !await db.RequestComments.AnyAsync(x => x.Id == input.ParentCommentId && x.RequestId == id, ct)) return ValidationProblem("The parent comment is invalid.");
            if (input.Visibility == CommentVisibility.Internal && !await current.HasPermissionAsync(PermissionCodes.RequestsInternalNote, ct)) return Results.Forbid();
            var departmentIds = input.VisibleDepartmentIds?.Distinct().ToArray() ?? [];
            var roleIds = input.VisibleRoleIds?.Distinct().ToArray() ?? [];
            if (input.Visibility == CommentVisibility.Internal && departmentIds.Length == 0 && roleIds.Length == 0)
                departmentIds = await current.DepartmentIdsAsync(ct);
            var comment = new RequestComment { RequestId = id, ParentCommentId = input.ParentCommentId, AuthorUserId = current.Id, Body = input.Body.Trim(), Visibility = input.Visibility };
            comment.Mentions.AddRange((input.MentionUserIds ?? []).Distinct().Select(userId => new CommentMention { UserId = userId }));
            comment.VisibleDepartments.AddRange(departmentIds.Select(departmentId => new CommentVisibleDepartment { DepartmentId = departmentId }));
            comment.VisibleRoles.AddRange(roleIds.Select(roleId => new CommentVisibleRole { RoleId = roleId }));
            db.RequestComments.Add(comment);
            AddActivity(db, id, current.Id, input.Visibility == CommentVisibility.Internal ? "comment.internal" : "comment.added", input.Visibility == CommentVisibility.Internal ? "Internal note added." : "Comment added.");
            audit.Add("comment.create", "Comment", comment.Id.ToString(), after: new { comment.RequestId, comment.Visibility });
            var request = await db.WorkRequests.AsNoTracking().SingleAsync(x => x.Id == id, ct);
            var recipients = (input.MentionUserIds ?? []).Concat([request.CreatedByUserId]).Where(x => x != current.Id).Distinct();
            var notes = recipients.Select(userId => notifications.Add(userId, id, "comment.added", "New request comment", $"A comment was added to {request.RequestNumber}.")).ToArray();
            await Save(db, ct);
            foreach (var note in notes) await notifications.PublishAsync(note, ct);
            return Results.Created($"/api/v1/requests/{id}/comments/{comment.Id}", new { comment.Id, comment.CreatedAt });
        });

        group.MapPost("/{id:guid}/attachments", async (Guid id, IFormFile file, CurrentUser current, RequestAccessService access, AppDbContext db, IFileStorage storage, IFileScanner scanner, AuditService audit, CancellationToken ct) =>
        {
            if (!await access.CanViewAsync(id, ct)) return Results.NotFound();
            if (file.Length == 0 || file.Length > 20 * 1024 * 1024) return ValidationProblem("Files must be between 1 byte and 20 MB.");
            var existingSize = await db.RequestAttachments.Where(x => x.RequestId == id).SumAsync(x => (long?)x.Size, ct) ?? 0;
            if (existingSize + file.Length > 100 * 1024 * 1024) return ValidationProblem("The request attachment limit is 100 MB.");
            var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!AllowedFiles.TryGetValue(extension, out var rule) || !rule.ContentTypes.Contains(file.ContentType, StringComparer.OrdinalIgnoreCase)) return ValidationProblem("This file type is not allowed.");
            await using var stream = file.OpenReadStream();
            var header = new byte[8];
            var read = await stream.ReadAsync(header, ct);
            stream.Position = 0;
            if (!rule.Signatures.Any(signature => read >= signature.Length && header.AsSpan(0, signature.Length).SequenceEqual(signature))) return ValidationProblem("The file content does not match its extension.");
            var scan = await scanner.ScanAsync(stream, ct);
            stream.Position = 0;
            if (!scan.IsClean) return ValidationProblem($"The upload was blocked by antivirus scanning{(string.IsNullOrWhiteSpace(scan.ThreatName) ? "." : $": {scan.ThreatName}.")}");
            var stored = await storage.SaveAsync(stream, extension, ct);
            var attachment = new RequestAttachment
            {
                RequestId = id,
                UploadedByUserId = current.Id,
                OriginalFileName = Path.GetFileName(file.FileName),
                StorageKey = stored.StorageKey,
                ContentType = file.ContentType,
                Size = stored.Size,
                Sha256 = stored.Sha256
            };
            db.RequestAttachments.Add(attachment);
            AddActivity(db, id, current.Id, "attachment.uploaded", $"Attachment uploaded: {attachment.OriginalFileName}");
            audit.Add("attachment.upload", "Attachment", attachment.Id.ToString(), after: new { attachment.RequestId, attachment.OriginalFileName, attachment.Size, attachment.Sha256 });
            await Save(db, ct);
            return Results.Created($"/api/v1/requests/{id}/attachments/{attachment.Id}", new { attachment.Id, attachment.OriginalFileName, attachment.Size, attachment.CreatedAt });
        }).DisableAntiforgery();

        group.MapGet("/{id:guid}/attachments/{attachmentId:guid}", async (Guid id, Guid attachmentId, RequestAccessService access, AppDbContext db, IFileStorage storage, CancellationToken ct) =>
        {
            if (!await access.CanViewAsync(id, ct)) return Results.NotFound();
            var attachment = await db.RequestAttachments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == attachmentId && x.RequestId == id, ct);
            if (attachment is null) return Results.NotFound();
            var stream = await storage.OpenReadAsync(attachment.StorageKey, ct);
            return Results.File(stream, attachment.ContentType, attachment.OriginalFileName, enableRangeProcessing: true);
        });

        group.MapDelete("/{id:guid}/attachments/{attachmentId:guid}", async (Guid id, Guid attachmentId, CurrentUser current, AppDbContext db, IFileStorage storage, AuditService audit, CancellationToken ct) =>
        {
            var request = await Load(db, id, ct);
            if (request is null) return Results.NotFound();
            var attachment = await db.RequestAttachments.SingleOrDefaultAsync(x => x.Id == attachmentId && x.RequestId == id, ct);
            if (attachment is null) return Results.NotFound();
            if ((request.Status.Code != WorkflowStatusCodes.Draft && request.Status.Code != WorkflowStatusCodes.MoreInformationRequired) ||
                (attachment.UploadedByUserId != current.Id && !current.IsAdministrator)) return Results.Forbid();
            db.RequestAttachments.Remove(attachment);
            audit.Add("attachment.delete", "Attachment", attachment.Id.ToString(), before: new { attachment.RequestId, attachment.OriginalFileName });
            await Save(db, ct);
            await storage.DeleteAsync(attachment.StorageKey, ct);
            return Results.NoContent();
        });

        group.MapGet("/{id:guid}/timeline", async (Guid id, RequestAccessService access, AppDbContext db, CancellationToken ct) =>
        {
            if (!await access.CanViewAsync(id, ct)) return Results.NotFound();
            var entries = await db.ActivityEntries.AsNoTracking().Where(x => x.RequestId == id).OrderByDescending(x => x.CreatedAt).ToArrayAsync(ct);
            var userIds = entries.Where(x => x.ActorUserId.HasValue).Select(x => x.ActorUserId!.Value).Distinct().ToArray();
            var names = await db.Users.Where(x => userIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
            return Results.Ok(entries.Select(x => new { x.Id, x.Type, x.Description, x.CreatedAt, x.ActorUserId, ActorName = x.ActorUserId.HasValue ? names.GetValueOrDefault(x.ActorUserId.Value, "Unknown user") : "System" }));
        });

        return app;
    }

    private static IResult? Validate(CreateWorkRequest input)
    {
        if (string.IsNullOrWhiteSpace(input.VendorName) || string.IsNullOrWhiteSpace(input.Title) || string.IsNullOrWhiteSpace(input.Description)) return ValidationProblem("Vendor, title, and description are required.");
        if (input.Amount <= 0) return ValidationProblem("Amount must be greater than zero.");
        if (input.Currency.Trim().Length != 3) return ValidationProblem("Currency must be a three-letter ISO code.");
        if (input.RequestType is RequestType.Wcf or RequestType.Both && string.IsNullOrWhiteSpace(input.WcfNumber)) return ValidationProblem("WCF number is required for this request type.");
        if (input.RequestType is RequestType.Invoice or RequestType.Both && string.IsNullOrWhiteSpace(input.InvoiceNumber)) return ValidationProblem("Invoice number is required for this request type.");
        return null;
    }

    private static async Task<WorkRequest?> Load(AppDbContext db, Guid id, CancellationToken ct) =>
        await db.WorkRequests.Include(x => x.Status).Include(x => x.RequestingDepartment).Include(x => x.AssignedDepartment).SingleOrDefaultAsync(x => x.Id == id, ct);

    private static async Task<RequestStatus> Status(AppDbContext db, string code, CancellationToken ct) =>
        await db.RequestStatuses.SingleAsync(x => x.Code == code, ct);

    private static async Task<IResult?> Transition(AppDbContext db, WorkRequest request, string target, Guid actor, AuditService audit, string action, string description, CancellationToken ct)
    {
        var workflow = new WorkflowService();
        var previous = request.Status.Code;
        if (!workflow.CanTransition(previous, target)) return Results.Problem($"Transition from {previous} to {target} is not allowed.", statusCode: 409);
        request.Status = await Status(db, target, ct);
        request.StatusId = request.Status.Id;
        Touch(request);
        AddActivity(db, request.Id, actor, action, description);
        audit.Add(action, "Request", request.Id.ToString(), before: new { Status = previous }, after: new { Status = target, request.Version });
        return null;
    }

    private static async Task<IResult> SimpleTransition(Guid id, long version, string target, string action, string description, CurrentUser current, AppDbContext db, AuditService audit, CancellationToken ct, WorkRequest? loaded = null)
    {
        var request = loaded ?? await Load(db, id, ct);
        if (request is null) return Results.NotFound();
        if (request.Version != version) return ConflictVersion(request.Version);
        var result = await Transition(db, request, target, current.Id, audit, action, description, ct);
        if (result is not null) return result;
        await Save(db, ct);
        return Results.Ok(RequestMapping.Summary(request));
    }

    private static void AddActivity(AppDbContext db, Guid requestId, Guid? actor, string type, string description) =>
        db.ActivityEntries.Add(new ActivityEntry { RequestId = requestId, ActorUserId = actor, Type = type, Description = description });

    private static void Touch(WorkRequest request)
    {
        request.UpdatedAt = DateTimeOffset.UtcNow;
        request.Version++;
    }

    private static async Task Save(AppDbContext db, CancellationToken ct)
    {
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new BadHttpRequestException("The request was updated by another user.", Microsoft.AspNetCore.Http.StatusCodes.Status409Conflict); }
    }

    private static async Task CloseAssignments(AppDbContext db, Guid requestId, CancellationToken ct)
    {
        var active = await db.RequestAssignments.Where(x => x.RequestId == requestId && x.EndedAt == null).ToArrayAsync(ct);
        foreach (var assignment in active) assignment.EndedAt = DateTimeOffset.UtcNow;
    }

    private static async Task<Guid[]> UsersInRole(AppDbContext db, string roleName, Guid departmentId, CancellationToken ct)
    {
        var role = await db.Roles.SingleAsync(x => x.Name == roleName, ct);
        return await (from user in db.Users
                      join ur in db.UserRoles on user.Id equals ur.UserId
                      join ud in db.UserDepartments on user.Id equals ud.UserId
                      where user.IsActive && ur.RoleId == role.Id && ud.DepartmentId == departmentId
                      select user.Id).Distinct().ToArrayAsync(ct);
    }

    private static IResult ConflictVersion(long version) => Results.Conflict(new { message = "This request changed since it was opened. Refresh and try again.", currentVersion = version });
    private static IResult ValidationProblem(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = [message] });
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
