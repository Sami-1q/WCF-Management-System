using System.Globalization;
using System.Text;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Wcf.Core;
using Wcf.Infrastructure;

namespace Wcf.Api;

public static class DashboardEndpoints
{
    public static IEndpointRouteBuilder MapDashboardEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1").RequireAuthorization();

        group.MapGet("/dashboard", async (RequestAccessService access, CurrentUser current, AppDbContext db, CancellationToken ct) =>
        {
            var now = DateTimeOffset.UtcNow;
            var query = access.VisibleRequests().AsNoTracking();
            var byStatus = await query.GroupBy(x => new { x.Status.Code, x.Status.Label, x.Status.Color }).Select(x => new { x.Key.Code, x.Key.Label, x.Key.Color, Count = x.Count() }).ToArrayAsync(ct);
            var byDepartment = await query.GroupBy(x => new { x.RequestingDepartment.Id, x.RequestingDepartment.Name }).Select(x => new { x.Key.Id, x.Key.Name, Count = x.Count() }).ToArrayAsync(ct);
            var total = await query.CountAsync(ct);
            var overdue = await query.CountAsync(x => x.DueAt < now && x.CompletedAt == null && x.Status.Code != WorkflowStatusCodes.Rejected && x.Status.Code != WorkflowStatusCodes.Cancelled, ct);
            var waitingApproval = await query.CountAsync(x => x.Status.Code == WorkflowStatusCodes.PendingItApproval && (current.IsAdministrator || current.IsAuditor || x.RequiredApproverId == current.Id), ct);
            var recent = await db.ActivityEntries.AsNoTracking().Where(x => query.Select(r => r.Id).Contains(x.RequestId)).OrderByDescending(x => x.CreatedAt).Take(8).ToArrayAsync(ct);
            var recentUsers = recent.Where(x => x.ActorUserId.HasValue).Select(x => x.ActorUserId!.Value).Distinct().ToArray();
            var names = await db.Users.Where(x => recentUsers.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
            return Results.Ok(new
            {
                Total = total,
                New = byStatus.Where(x => x.Code == WorkflowStatusCodes.Submitted).Sum(x => x.Count),
                UnderReview = byStatus.Where(x => x.Code == WorkflowStatusCodes.UnderReview).Sum(x => x.Count),
                WaitingApproval = waitingApproval,
                Approved = byStatus.Where(x => x.Code == WorkflowStatusCodes.Approved).Sum(x => x.Count),
                Rejected = byStatus.Where(x => x.Code == WorkflowStatusCodes.Rejected).Sum(x => x.Count),
                Completed = byStatus.Where(x => x.Code == WorkflowStatusCodes.Completed).Sum(x => x.Count),
                Overdue = overdue,
                ByStatus = byStatus,
                ByDepartment = byDepartment,
                RecentActivity = recent.Select(x => new { x.Id, x.RequestId, x.Type, x.Description, x.CreatedAt, ActorName = x.ActorUserId.HasValue ? names.GetValueOrDefault(x.ActorUserId.Value, "Unknown user") : "System" })
            });
        });

        group.MapGet("/notifications", async (int page, int pageSize, CurrentUser current, AppDbContext db, CancellationToken ct) =>
        {
            page = Math.Max(1, page == 0 ? 1 : page);
            pageSize = Math.Clamp(pageSize == 0 ? 20 : pageSize, 1, 100);
            var query = db.Notifications.AsNoTracking().Where(x => x.RecipientUserId == current.Id);
            var total = await query.CountAsync(ct);
            var items = await query.OrderByDescending(x => x.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize).ToArrayAsync(ct);
            return Results.Ok(new PageResult<UserNotification>(items, page, pageSize, total));
        });

        group.MapGet("/notifications/unread-count", async (CurrentUser current, AppDbContext db, CancellationToken ct) =>
            Results.Ok(new { Count = await db.Notifications.CountAsync(x => x.RecipientUserId == current.Id && x.ReadAt == null, ct) }));

        group.MapPost("/notifications/{id:guid}/read", async (Guid id, CurrentUser current, AppDbContext db, CancellationToken ct) =>
        {
            var notification = await db.Notifications.SingleOrDefaultAsync(x => x.Id == id && x.RecipientUserId == current.Id, ct);
            if (notification is null) return Results.NotFound();
            notification.ReadAt ??= DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        group.MapPost("/notifications/read-all", async (CurrentUser current, AppDbContext db, CancellationToken ct) =>
        {
            var unread = await db.Notifications.Where(x => x.RecipientUserId == current.Id && x.ReadAt == null).ToArrayAsync(ct);
            foreach (var notification in unread) notification.ReadAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        group.MapGet("/reports/summary", async (RequestAccessService access, CurrentUser current, AppDbContext db, CancellationToken ct) =>
        {
            if (!await current.HasPermissionAsync(PermissionCodes.ReportsView, ct)) return Results.Forbid();
            var query = access.VisibleRequests().AsNoTracking();
            var monthly = await query.Where(x => x.CreatedAt >= DateTimeOffset.UtcNow.AddMonths(-11))
                .GroupBy(x => new { x.CreatedAt.Year, x.CreatedAt.Month })
                .Select(x => new { x.Key.Year, x.Key.Month, Count = x.Count() }).OrderBy(x => x.Year).ThenBy(x => x.Month).ToArrayAsync(ct);
            var approvals = await db.Approvals.AsNoTracking().Where(x => x.DecidedAt != null && query.Select(r => r.Id).Contains(x.RequestId)).ToArrayAsync(ct);
            return Results.Ok(new
            {
                MonthlyVolume = monthly.Select(x => new { Label = $"{CultureInfo.InvariantCulture.DateTimeFormat.GetAbbreviatedMonthName(x.Month)} {x.Year}", x.Count }),
                AverageApprovalHours = approvals.Length == 0 ? 0 : Math.Round(approvals.Average(x => (x.DecidedAt!.Value - x.RequestedAt).TotalHours), 1),
                Decisions = approvals.GroupBy(x => x.Decision).Select(x => new { Decision = x.Key.ToString(), Count = x.Count() }),
                Overdue = await query.CountAsync(x => x.DueAt < DateTimeOffset.UtcNow && x.CompletedAt == null && x.Status.Code != WorkflowStatusCodes.Rejected && x.Status.Code != WorkflowStatusCodes.Cancelled, ct)
            });
        });

        group.MapGet("/reports/export", async (string format, RequestAccessService access, CurrentUser current, AppDbContext db, CancellationToken ct) =>
        {
            if (!await current.HasPermissionAsync(PermissionCodes.ReportsExport, ct) && !current.IsAdministrator) return Results.Forbid();
            var rows = await access.VisibleRequests().AsNoTracking().Include(x => x.Status).Include(x => x.RequestingDepartment)
                .OrderByDescending(x => x.CreatedAt).Take(10000).ToArrayAsync(ct);
            if (format.Equals("xlsx", StringComparison.OrdinalIgnoreCase))
            {
                using var workbook = new XLWorkbook();
                var sheet = workbook.Worksheets.Add("Requests");
                var headers = new[]
                {
                    "Request Number / رقم الطلب", "Title / العنوان", "Description / الوصف",
                    "WCF Number / رقم نموذج الإنجاز", "Invoice Number / رقم الفاتورة",
                    "Vendor / المورد", "Amount / المبلغ", "Currency / العملة",
                    "Department / الإدارة", "Status / الحالة", "Priority / الأولوية",
                    "Submitted / تاريخ التقديم", "Due / تاريخ الاستحقاق", "Completed / تاريخ الإكمال"
                };
                var title = sheet.Range(1, 1, 1, headers.Length).Merge();
                title.Value = "WORKFLOW SERVICE DESK — REQUEST REPORT / تقرير طلبات مكتب سير العمل";
                title.Style.Fill.BackgroundColor = XLColor.FromHtml("#103A6C");
                title.Style.Font.FontColor = XLColor.White;
                title.Style.Font.Bold = true;
                title.Style.Font.FontSize = 16;
                title.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Left;
                sheet.Row(1).Height = 28;
                var subtitle = sheet.Range(2, 1, 2, headers.Length).Merge();
                subtitle.Value = $"Controlled WCF and invoice report / تقرير نماذج الإنجاز والفواتير • {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm} UTC";
                subtitle.Style.Font.FontColor = XLColor.FromHtml("#44546F");
                subtitle.Style.Font.Italic = true;
                for (var col = 0; col < headers.Length; col++) sheet.Cell(4, col + 1).Value = headers[col];
                for (var row = 0; row < rows.Length; row++)
                {
                    var request = rows[row];
                    var values = new object?[]
                    {
                        request.RequestNumber, request.Title, request.Description, request.WcfNumber,
                        request.InvoiceNumber, request.VendorName, request.Amount, request.Currency,
                        request.RequestingDepartment.Name, request.Status.Label, request.Priority.ToString(),
                        request.SubmittedAt, request.DueAt, request.CompletedAt
                    };
                    for (var col = 0; col < values.Length; col++) sheet.Cell(row + 5, col + 1).Value = XLCellValue.FromObject(values[col]);
                }
                var header = sheet.Range(4, 1, 4, headers.Length);
                header.Style.Fill.BackgroundColor = XLColor.FromHtml("#22CBD4");
                header.Style.Font.FontColor = XLColor.FromHtml("#082B52");
                header.Style.Font.Bold = true;
                sheet.Range(4, 1, Math.Max(4, rows.Length + 4), headers.Length).SetAutoFilter();
                sheet.SheetView.FreezeRows(4);
                sheet.Columns().AdjustToContents(5, 40);
                using var stream = new MemoryStream();
                workbook.SaveAs(stream);
                return Results.File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"workflow-service-desk-report-{DateTime.UtcNow:yyyyMMdd}.xlsx");
            }
            var builder = new StringBuilder();
            builder.AppendLine(string.Join(',', new[]
            {
                "Request Number / رقم الطلب", "Title / العنوان", "Description / الوصف",
                "WCF Number / رقم نموذج الإنجاز", "Invoice Number / رقم الفاتورة",
                "Vendor / المورد", "Amount / المبلغ", "Currency / العملة",
                "Department / الإدارة", "Status / الحالة", "Priority / الأولوية",
                "Submitted / تاريخ التقديم", "Due / تاريخ الاستحقاق", "Completed / تاريخ الإكمال"
            }.Select(Csv)));
            foreach (var row in rows)
                builder.AppendLine(string.Join(',', new[]
                {
                    row.RequestNumber, row.Title, row.Description, row.WcfNumber, row.InvoiceNumber,
                    row.VendorName, row.Amount.ToString(CultureInfo.InvariantCulture), row.Currency,
                    row.RequestingDepartment.Name, row.Status.Label, row.Priority.ToString(),
                    row.SubmittedAt?.ToString("O"), row.DueAt?.ToString("O"), row.CompletedAt?.ToString("O")
                }.Select(Csv)));
            return Results.File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(builder.ToString())).ToArray(), "text/csv", $"workflow-service-desk-report-{DateTime.UtcNow:yyyyMMdd}.csv");
        });

        group.MapGet("/audit-logs", async (string? search, int page, int pageSize, CurrentUser current, AppDbContext db, CancellationToken ct) =>
        {
            if (!current.IsAdministrator && !await current.HasPermissionAsync(PermissionCodes.AuditView, ct)) return Results.Forbid();
            page = Math.Max(1, page == 0 ? 1 : page);
            pageSize = Math.Clamp(pageSize == 0 ? 25 : pageSize, 1, 100);
            var query = db.AuditEntries.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(search)) query = query.Where(x => EF.Functions.ILike(x.Action, $"%{search}%") || EF.Functions.ILike(x.EntityType, $"%{search}%") || (x.EntityId != null && EF.Functions.ILike(x.EntityId, $"%{search}%")));
            var total = await query.CountAsync(ct);
            var entries = await query.OrderByDescending(x => x.CreatedAt).Skip((page - 1) * pageSize).Take(pageSize).ToArrayAsync(ct);
            var userIds = entries.Where(x => x.ActorUserId.HasValue).Select(x => x.ActorUserId!.Value).Distinct().ToArray();
            var names = await db.Users.Where(x => userIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.DisplayName, ct);
            var items = entries.Select(x => new { x.Id, x.ActorUserId, ActorName = x.ActorUserId.HasValue ? names.GetValueOrDefault(x.ActorUserId.Value, "Unknown user") : "System", x.Action, x.EntityType, x.EntityId, x.BeforeJson, x.AfterJson, x.CreatedAt, x.IpAddress, x.UserAgent, x.CorrelationId }).ToArray();
            return Results.Ok(new PageResult<object>(items, page, pageSize, total));
        });

        return app;
    }

    private static string Csv(string? value) => $"\"{(value ?? string.Empty).Replace("\"", "\"\"")}\"";
}
