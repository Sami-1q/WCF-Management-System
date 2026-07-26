using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Wcf.Core;
using Wcf.Infrastructure;

namespace Wcf.Api;

public static class AdminEndpoints
{
    public static IEndpointRouteBuilder MapAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1").RequireAuthorization(policy => policy.RequireRole(RoleNames.Administrator));

        group.MapGet("/departments", async (AppDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Departments.OrderBy(x => x.Name).ToArrayAsync(ct)));

        group.MapPost("/departments", async (CreateDepartmentRequest input, AppDbContext db, AuditService audit, CancellationToken ct) =>
        {
            var code = input.Code.Trim().ToUpperInvariant();
            if (code.Length is < 2 or > 32 || string.IsNullOrWhiteSpace(input.Name)) return Validation("Code and name are required.");
            if (await db.Departments.AnyAsync(x => x.Code == code, ct)) return Results.Conflict(new { message = "Department code already exists." });
            var department = new Department { Code = code, Name = input.Name.Trim(), Description = input.Description?.Trim() };
            db.Departments.Add(department);
            audit.Add("department.create", "Department", department.Id.ToString(), after: department);
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/departments/{department.Id}", department);
        });

        group.MapPut("/departments/{id:guid}", async (Guid id, UpdateDepartmentRequest input, AppDbContext db, AuditService audit, CancellationToken ct) =>
        {
            var department = await db.Departments.FindAsync([id], ct);
            if (department is null) return Results.NotFound();
            var before = new { department.Name, department.Description, department.IsActive };
            department.Name = input.Name.Trim();
            department.Description = input.Description?.Trim();
            department.IsActive = input.IsActive;
            department.UpdatedAt = DateTimeOffset.UtcNow;
            audit.Add("department.update", "Department", id.ToString(), before, input);
            await db.SaveChangesAsync(ct);
            return Results.Ok(department);
        });

        group.MapGet("/permissions", async (AppDbContext db, CancellationToken ct) =>
            Results.Ok(await db.Permissions.OrderBy(x => x.Code).ToArrayAsync(ct)));

        group.MapGet("/roles", async (RoleManager<IdentityRole<Guid>> roles, AppDbContext db, CancellationToken ct) =>
        {
            var items = await roles.Roles.OrderBy(x => x.Name).ToArrayAsync(ct);
            var mappings = await db.RolePermissions.Include(x => x.Permission).ToArrayAsync(ct);
            return Results.Ok(items.Select(role => new
            {
                role.Id,
                role.Name,
                Permissions = mappings.Where(x => x.RoleId == role.Id).Select(x => x.Permission.Code).Order().ToArray()
            }));
        });

        group.MapPut("/roles/{id:guid}/permissions", async (Guid id, UpdateRolePermissionsRequest input, RoleManager<IdentityRole<Guid>> roles, AppDbContext db, AuditService audit, CancellationToken ct) =>
        {
            var role = await roles.FindByIdAsync(id.ToString());
            if (role is null) return Results.NotFound();
            if (role.Name == RoleNames.Administrator) return Results.Problem("The System Administrator permissions are protected.", statusCode: Microsoft.AspNetCore.Http.StatusCodes.Status400BadRequest);
            var permissionIds = await db.Permissions.Where(x => input.PermissionCodes.Contains(x.Code)).Select(x => x.Id).ToArrayAsync(ct);
            db.RolePermissions.RemoveRange(db.RolePermissions.Where(x => x.RoleId == id));
            db.RolePermissions.AddRange(permissionIds.Select(permissionId => new RolePermission { RoleId = id, PermissionId = permissionId }));
            audit.Add("role.permissions.update", "Role", id.ToString(), after: input.PermissionCodes);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        group.MapGet("/users", async (UserManager<AppUser> users, AppDbContext db, CancellationToken ct) =>
        {
            var all = await users.Users.OrderBy(x => x.DisplayName).ToArrayAsync(ct);
            var departments = await db.UserDepartments.Include(x => x.Department).ToArrayAsync(ct);
            var result = new List<object>();
            foreach (var user in all)
                result.Add(new
                {
                    user.Id,
                    user.UserName,
                    user.Email,
                    user.DisplayName,
                    user.IsActive,
                    AuthenticationMode = string.Equals(user.UserName, "admin", StringComparison.OrdinalIgnoreCase) ? "Emergency local" : "Microsoft Entra",
                    Roles = await users.GetRolesAsync(user),
                    Departments = departments.Where(x => x.UserId == user.Id).Select(x => new { x.DepartmentId, x.Department.Name, x.IsPrimary })
                });
            return Results.Ok(result);
        });

        group.MapPost("/users", async (CreateUserRequest input, UserManager<AppUser> users, RoleManager<IdentityRole<Guid>> roles, AppDbContext db, AuditService audit, CancellationToken ct) =>
        {
            if (await users.FindByEmailAsync(input.Email.Trim()) is not null) return Results.Conflict(new { message = "Email already exists." });
            if (string.IsNullOrWhiteSpace(input.DisplayName)) return Validation("Display name is required.");
            if (!new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(input.Email.Trim())) return Validation("A valid company email address is required.");
            if (input.Roles.Any(role => !RoleNames.All.Contains(role))) return Validation("One or more roles are invalid.");
            if (await db.Departments.CountAsync(x => input.DepartmentIds.Contains(x.Id) && x.IsActive, ct) != input.DepartmentIds.Distinct().Count()) return Validation("One or more departments are invalid.");
            var user = new AppUser { Email = input.Email.Trim(), UserName = input.Email.Trim(), DisplayName = input.DisplayName.Trim(), EmailConfirmed = true };
            var created = await users.CreateAsync(user);
            if (!created.Succeeded) return Results.ValidationProblem(created.Errors.ToDictionary(x => x.Code, x => new[] { x.Description }));
            if (input.Roles.Length > 0) await users.AddToRolesAsync(user, input.Roles);
            db.UserDepartments.AddRange(input.DepartmentIds.Distinct().Select((id, index) => new UserDepartment { UserId = user.Id, DepartmentId = id, IsPrimary = index == 0 }));
            audit.Add("user.create", "User", user.Id.ToString(), after: new { user.Email, user.DisplayName, input.Roles, input.DepartmentIds });
            await db.SaveChangesAsync(ct);
            return Results.Created($"/api/v1/users/{user.Id}", new { user.Id, user.Email, user.DisplayName, AuthenticationMode = "Microsoft Entra" });
        });

        group.MapPut("/users/{id:guid}", async (Guid id, UpdateUserRequest input, CurrentUser current, UserManager<AppUser> users, AppDbContext db, AuditService audit, CancellationToken ct) =>
        {
            var user = await users.FindByIdAsync(id.ToString());
            if (user is null) return Results.NotFound();
            if (!input.IsActive && id == current.Id) return Results.Problem("You cannot deactivate your own account.", statusCode: Microsoft.AspNetCore.Http.StatusCodes.Status400BadRequest);
            if (input.Roles.Any(role => !RoleNames.All.Contains(role))) return Validation("One or more roles are invalid.");
            if (await db.Departments.CountAsync(x => input.DepartmentIds.Contains(x.Id) && x.IsActive, ct) != input.DepartmentIds.Distinct().Count()) return Validation("One or more departments are invalid.");
            var email = input.Email.Trim();
            if (string.IsNullOrWhiteSpace(email) || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(email)) return Validation("A valid email address is required.");
            var duplicate = await users.FindByEmailAsync(email);
            if (duplicate is not null && duplicate.Id != id) return Results.Conflict(new { message = "Email already exists." });
            var oldRoles = await users.GetRolesAsync(user);
            var removesActiveAdministrator = user.IsActive && oldRoles.Contains(RoleNames.Administrator) &&
                (!input.IsActive || !input.Roles.Contains(RoleNames.Administrator));
            if (removesActiveAdministrator)
            {
                var adminRole = await db.Roles.SingleAsync(x => x.Name == RoleNames.Administrator, ct);
                var activeAdmins = await (from ur in db.UserRoles join u in db.Users on ur.UserId equals u.Id where ur.RoleId == adminRole.Id && u.IsActive select u.Id).CountAsync(ct);
                if (activeAdmins <= 1) return Results.Problem("The last active administrator cannot be removed.", statusCode: Microsoft.AspNetCore.Http.StatusCodes.Status400BadRequest);
            }
            var before = new { user.Email, user.DisplayName, user.IsActive, Roles = oldRoles };
            var emailChanged = !string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase);
            user.Email = email;
            user.EmailConfirmed = true;
            if (!string.Equals(user.UserName, "admin", StringComparison.OrdinalIgnoreCase)) user.UserName = email;
            user.DisplayName = input.DisplayName.Trim();
            user.IsActive = input.IsActive;
            user.UpdatedAt = DateTimeOffset.UtcNow;
            var updated = await users.UpdateAsync(user);
            if (!updated.Succeeded) return IdentityValidation(updated);
            await users.RemoveFromRolesAsync(user, oldRoles.Except(input.Roles));
            await users.AddToRolesAsync(user, input.Roles.Except(oldRoles));
            db.UserDepartments.RemoveRange(db.UserDepartments.Where(x => x.UserId == id));
            db.UserDepartments.AddRange(input.DepartmentIds.Distinct().Select((departmentId, index) => new UserDepartment { UserId = id, DepartmentId = departmentId, IsPrimary = index == 0 }));
            if (!input.IsActive || emailChanged) await users.UpdateSecurityStampAsync(user);
            audit.Add("user.update", "User", id.ToString(), before, input);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        group.MapPost("/users/{id:guid}/reset-password", async (Guid id, ResetUserPasswordRequest input, IConfiguration configuration, UserManager<AppUser> users, AppDbContext db, AuditService audit, CancellationToken ct) =>
        {
            var user = await users.FindByIdAsync(id.ToString());
            if (user is null) return Results.NotFound();
            var emergencyAdminUserName = configuration["Authentication:EmergencyAdminUserName"] ?? "admin";
            if (!string.Equals(user.UserName, emergencyAdminUserName, StringComparison.OrdinalIgnoreCase))
                return Results.Problem("Employee passwords are managed by Microsoft Entra. Only the emergency local administrator has an application password.", statusCode: Microsoft.AspNetCore.Http.StatusCodes.Status400BadRequest);
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var reset = await users.ResetPasswordAsync(user, token, input.NewPassword);
            if (!reset.Succeeded) return IdentityValidation(reset);
            audit.Add("user.password_reset", "User", id.ToString(), after: new { ResetByAdministrator = true });
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        group.MapDelete("/users/{id:guid}", async (Guid id, CurrentUser current, UserManager<AppUser> users, AppDbContext db, AuditService audit, CancellationToken ct) =>
        {
            var user = await users.FindByIdAsync(id.ToString());
            if (user is null) return Results.NotFound();
            if (id == current.Id) return Results.Problem("You cannot delete your own account.", statusCode: Microsoft.AspNetCore.Http.StatusCodes.Status400BadRequest);
            var roles = await users.GetRolesAsync(user);
            if (user.IsActive && roles.Contains(RoleNames.Administrator))
            {
                var adminRole = await db.Roles.SingleAsync(x => x.Name == RoleNames.Administrator, ct);
                var activeAdmins = await (from ur in db.UserRoles join u in db.Users on ur.UserId equals u.Id where ur.RoleId == adminRole.Id && u.IsActive select u.Id).CountAsync(ct);
                if (activeAdmins <= 1) return Results.Problem("The last active administrator cannot be deleted.", statusCode: Microsoft.AspNetCore.Http.StatusCodes.Status400BadRequest);
            }

            var hasHistory =
                await db.WorkRequests.AnyAsync(x => x.CreatedByUserId == id || x.AssignedEmployeeId == id || x.RequiredApproverId == id, ct) ||
                await db.RequestAssignments.AnyAsync(x => x.AssignedToUserId == id || x.AssignedByUserId == id, ct) ||
                await db.Approvals.AnyAsync(x => x.ApproverUserId == id, ct) ||
                await db.RequestComments.AnyAsync(x => x.AuthorUserId == id, ct) ||
                await db.CommentMentions.AnyAsync(x => x.UserId == id, ct) ||
                await db.RequestAttachments.AnyAsync(x => x.UploadedByUserId == id, ct) ||
                await db.Notifications.AnyAsync(x => x.RecipientUserId == id, ct) ||
                await db.ActivityEntries.AnyAsync(x => x.ActorUserId == id, ct) ||
                await db.AuditEntries.AnyAsync(x => x.ActorUserId == id, ct);
            if (hasHistory)
                return Results.Problem("This user has historical activity and cannot be permanently deleted. Edit the account and set it to inactive instead.", statusCode: Microsoft.AspNetCore.Http.StatusCodes.Status409Conflict);

            db.UserDepartments.RemoveRange(db.UserDepartments.Where(x => x.UserId == id));
            await db.SaveChangesAsync(ct);
            var deleted = await users.DeleteAsync(user);
            if (!deleted.Succeeded) return IdentityValidation(deleted);
            audit.Add("user.delete", "User", id.ToString(), before: new { user.Email, user.DisplayName, Roles = roles });
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        });

        group.MapGet("/statuses", async (AppDbContext db, CancellationToken ct) =>
            Results.Ok(await db.RequestStatuses.OrderBy(x => x.SortOrder).ToArrayAsync(ct)));

        group.MapPut("/statuses/{id:guid}", async (Guid id, UpdateStatusRequest input, AppDbContext db, AuditService audit, CancellationToken ct) =>
        {
            var status = await db.RequestStatuses.FindAsync([id], ct);
            if (status is null) return Results.NotFound();
            if (status.IsCore && !input.IsActive) return Results.Problem("Core workflow statuses cannot be deactivated.", statusCode: Microsoft.AspNetCore.Http.StatusCodes.Status400BadRequest);
            if (string.IsNullOrWhiteSpace(input.Label) || !System.Text.RegularExpressions.Regex.IsMatch(input.Color, "^#[0-9a-fA-F]{6}$")) return Validation("A label and six-digit hex color are required.");
            var before = new { status.Label, status.Color, status.SortOrder, status.IsActive };
            status.Label = input.Label.Trim();
            status.Color = input.Color;
            status.SortOrder = input.SortOrder;
            status.IsActive = input.IsActive;
            audit.Add("status.update", "RequestStatus", id.ToString(), before, input);
            await db.SaveChangesAsync(ct);
            return Results.Ok(status);
        });

        return app;
    }

    private static IResult Validation(string message) => Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = [message] });
    private static IResult IdentityValidation(IdentityResult result) =>
        Results.ValidationProblem(result.Errors.GroupBy(x => x.Code).ToDictionary(x => x.Key, x => x.Select(error => error.Description).ToArray()));
}
