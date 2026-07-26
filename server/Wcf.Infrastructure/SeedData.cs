using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Wcf.Core;

namespace Wcf.Infrastructure;

public static class SeedData
{
    private static readonly (string Code, string Label, string Color, int Order)[] Statuses =
    [
        (WorkflowStatusCodes.Draft, "Draft", "#64748b", 10),
        (WorkflowStatusCodes.Submitted, "Submitted", "#2563eb", 20),
        (WorkflowStatusCodes.UnderReview, "Under Review", "#7c3aed", 30),
        (WorkflowStatusCodes.PendingItApproval, "Pending IT Approval", "#d97706", 40),
        (WorkflowStatusCodes.PendingDepartmentApproval, "Pending Department Approval", "#b45309", 50),
        (WorkflowStatusCodes.MoreInformationRequired, "More Information Required", "#ea580c", 60),
        (WorkflowStatusCodes.Approved, "Approved", "#059669", 70),
        (WorkflowStatusCodes.Rejected, "Rejected", "#dc2626", 80),
        (WorkflowStatusCodes.InProgress, "In Progress", "#0891b2", 90),
        (WorkflowStatusCodes.Completed, "Completed", "#16a34a", 100),
        (WorkflowStatusCodes.Cancelled, "Cancelled", "#475569", 110)
    ];

    private static readonly IReadOnlyDictionary<string, string[]> RolePermissions = new Dictionary<string, string[]>
    {
        [RoleNames.Administrator] = PermissionCodes.All.Keys.ToArray(),
        [RoleNames.Purchasing] = [PermissionCodes.RequestsCreate, PermissionCodes.RequestsViewDepartment, PermissionCodes.RequestsComment],
        [RoleNames.ItEmployee] = [PermissionCodes.RequestsViewDepartment, PermissionCodes.RequestsAssign, PermissionCodes.RequestsComment, PermissionCodes.RequestsInternalNote, PermissionCodes.RequestsComplete, PermissionCodes.ReportsView],
        [RoleNames.ItManager] = [PermissionCodes.RequestsViewDepartment, PermissionCodes.RequestsApprove, PermissionCodes.RequestsComment, PermissionCodes.RequestsInternalNote, PermissionCodes.ReportsView],
        [RoleNames.DepartmentManager] = [PermissionCodes.RequestsViewDepartment, PermissionCodes.RequestsComment, PermissionCodes.ReportsView],
        [RoleNames.Viewer] = [PermissionCodes.RequestsViewDepartment],
        [RoleNames.Auditor] = [PermissionCodes.RequestsViewAll, PermissionCodes.ReportsView, PermissionCodes.ReportsExport, PermissionCodes.AuditView]
    };

    public static async Task InitializeAsync(
        AppDbContext db,
        RoleManager<IdentityRole<Guid>> roleManager,
        UserManager<AppUser> userManager,
        string? demoPassword,
        bool seedDemoUsers,
        bool disableDemoUsers = false)
    {
        if (db.Database.IsRelational() && db.Database.GetMigrations().Any())
            await db.Database.MigrateAsync();
        else
            await db.Database.EnsureCreatedAsync();

        foreach (var roleName in RoleNames.All)
            if (!await roleManager.RoleExistsAsync(roleName))
                await roleManager.CreateAsync(new IdentityRole<Guid>(roleName));

        foreach (var pair in PermissionCodes.All)
        {
            if (!await db.Permissions.AnyAsync(x => x.Code == pair.Key))
                db.Permissions.Add(new Permission { Code = pair.Key, Name = pair.Value, Description = pair.Value });
        }

        foreach (var status in Statuses)
        {
            if (!await db.RequestStatuses.AnyAsync(x => x.Code == status.Code))
                db.RequestStatuses.Add(new RequestStatus { Code = status.Code, Label = status.Label, Color = status.Color, SortOrder = status.Order, IsCore = true });
        }

        var purchasing = await db.Departments.FirstOrDefaultAsync(x => x.Code == "PUR");
        if (purchasing is null)
        {
            purchasing = new Department { Code = "PUR", Name = "Purchasing", Description = "Purchasing and procurement" };
            db.Departments.Add(purchasing);
        }
        var it = await db.Departments.FirstOrDefaultAsync(x => x.Code == "IT");
        if (it is null)
        {
            it = new Department { Code = "IT", Name = "Information Technology", Description = "IT review and approvals" };
            db.Departments.Add(it);
        }
        await db.SaveChangesAsync();

        var permissions = await db.Permissions.ToDictionaryAsync(x => x.Code);
        foreach (var roleMap in RolePermissions)
        {
            var role = await roleManager.FindByNameAsync(roleMap.Key) ?? throw new InvalidOperationException("Seeded role missing.");
            foreach (var code in roleMap.Value)
                if (!await db.RolePermissions.AnyAsync(x => x.RoleId == role.Id && x.PermissionId == permissions[code].Id))
                    db.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permissions[code].Id });
        }
        await db.SaveChangesAsync();

        if (disableDemoUsers)
        {
            var demoEmails = new[]
            {
                "purchasing@example.invalid", "it.employee@example.invalid", "it.manager@example.invalid",
                "department.manager@example.invalid", "viewer@example.invalid", "auditor@example.invalid"
            };
            var existingDemos = await db.Users.Where(x => demoEmails.Contains(x.Email!)).ToArrayAsync();
            foreach (var demo in existingDemos)
            {
                demo.IsActive = false;
                demo.UpdatedAt = DateTimeOffset.UtcNow;
                await userManager.UpdateSecurityStampAsync(demo);
            }
            await db.SaveChangesAsync();
        }

        if (!seedDemoUsers || string.IsNullOrWhiteSpace(demoPassword)) return;

        var demos = new[]
        {
            ("admin@example.invalid", "admin", "System Administrator", RoleNames.Administrator, it.Id),
            ("purchasing@example.invalid", "purchasing@example.invalid", "Purchasing Employee", RoleNames.Purchasing, purchasing.Id),
            ("it.employee@example.invalid", "it.employee@example.invalid", "IT Employee", RoleNames.ItEmployee, it.Id),
            ("it.manager@example.invalid", "it.manager@example.invalid", "IT Manager", RoleNames.ItManager, it.Id),
            ("department.manager@example.invalid", "department.manager@example.invalid", "Department Manager", RoleNames.DepartmentManager, purchasing.Id),
            ("viewer@example.invalid", "viewer@example.invalid", "Department Viewer", RoleNames.Viewer, purchasing.Id),
            ("auditor@example.invalid", "auditor@example.invalid", "Company Auditor", RoleNames.Auditor, it.Id)
        };

        foreach (var demo in demos)
        {
            var user = await userManager.FindByEmailAsync(demo.Item1);
            if (user is null)
            {
                user = new AppUser { UserName = demo.Item2, Email = demo.Item1, EmailConfirmed = true, DisplayName = demo.Item3 };
                var result = await userManager.CreateAsync(user, demoPassword);
                if (!result.Succeeded) throw new InvalidOperationException(string.Join("; ", result.Errors.Select(x => x.Description)));
            }
            else if (!string.Equals(user.UserName, demo.Item2, StringComparison.OrdinalIgnoreCase))
            {
                var renamed = await userManager.SetUserNameAsync(user, demo.Item2);
                if (!renamed.Succeeded) throw new InvalidOperationException(string.Join("; ", renamed.Errors.Select(x => x.Description)));
            }
            if (!await userManager.IsInRoleAsync(user, demo.Item4)) await userManager.AddToRoleAsync(user, demo.Item4);
            if (!await db.UserDepartments.AnyAsync(x => x.UserId == user.Id && x.DepartmentId == demo.Item5))
                db.UserDepartments.Add(new UserDepartment { UserId = user.Id, DepartmentId = demo.Item5, IsPrimary = true });
        }
        await db.SaveChangesAsync();
    }
}
