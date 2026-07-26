using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Wcf.Infrastructure;

namespace Wcf.Api;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app, bool entraEnabled, bool entraOnlyEmployees, string emergencyAdminUserName)
    {
        var group = app.MapGroup("/api/v1/auth").WithTags("Authentication");

        group.MapGet("/csrf", (HttpContext context, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(context);
            context.Response.Cookies.Append("XSRF-TOKEN", tokens.RequestToken!, new CookieOptions
            {
                HttpOnly = false,
                SameSite = SameSiteMode.Lax,
                Secure = !context.RequestServices.GetRequiredService<IWebHostEnvironment>().IsDevelopment()
            });
            return Results.Ok(new { token = tokens.RequestToken });
        }).AllowAnonymous();

        group.MapGet("/status", () => Results.Ok(new
        {
            entraEnabled,
            entraOnlyEmployees,
            emergencyLocalAdminEnabled = true
        })).AllowAnonymous();

        group.MapPost("/login", async (
            LoginRequest request,
            SignInManager<AppUser> signInManager,
            UserManager<AppUser> userManager,
            AppDbContext db,
            IHttpContextAccessor accessor,
            CancellationToken cancellationToken) =>
        {
            var identifier = request.Identifier.Trim();
            var user = identifier.Contains('@')
                ? await userManager.FindByEmailAsync(identifier)
                : await userManager.FindByNameAsync(identifier);
            if (user is null || !user.IsActive) return Results.Problem("Invalid username/email or password.", statusCode: Microsoft.AspNetCore.Http.StatusCodes.Status401Unauthorized);
            if (entraOnlyEmployees)
            {
                var isEmergencyAdministrator =
                    string.Equals(user.UserName, emergencyAdminUserName, StringComparison.OrdinalIgnoreCase) &&
                    await userManager.IsInRoleAsync(user, Wcf.Core.RoleNames.Administrator);
                if (!isEmergencyAdministrator)
                    return Results.Problem("Employees must sign in with Microsoft and company MFA.", statusCode: Microsoft.AspNetCore.Http.StatusCodes.Status403Forbidden);
            }
            var result = await signInManager.PasswordSignInAsync(user, request.Password, request.RememberMe, lockoutOnFailure: true);
            db.AuditEntries.Add(new Wcf.Core.AuditEntry
            {
                ActorUserId = result.Succeeded ? user.Id : null,
                Action = result.Succeeded ? "user.login" : "user.login_failed",
                EntityType = "User",
                EntityId = user.Id.ToString(),
                IpAddress = accessor.HttpContext?.Connection.RemoteIpAddress?.ToString(),
                UserAgent = accessor.HttpContext?.Request.Headers.UserAgent.ToString(),
                CorrelationId = accessor.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N")
            });
            await db.SaveChangesAsync(cancellationToken);
            if (result.IsLockedOut) return Results.Problem("Account temporarily locked.", statusCode: Microsoft.AspNetCore.Http.StatusCodes.Status423Locked);
            if (!result.Succeeded) return Results.Problem("Invalid username/email or password.", statusCode: Microsoft.AspNetCore.Http.StatusCodes.Status401Unauthorized);
            return Results.NoContent();
        }).AllowAnonymous().RequireRateLimiting("login");

        group.MapPost("/logout", async (SignInManager<AppUser> signInManager, AuditService audit, AppDbContext db, CancellationToken cancellationToken) =>
        {
            audit.Add("user.logout", "User", null);
            await signInManager.SignOutAsync();
            await db.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization();

        group.MapGet("/me", async (CurrentUser current, UserManager<AppUser> users, AppDbContext db, CancellationToken cancellationToken) =>
        {
            var user = await users.FindByIdAsync(current.Id.ToString());
            if (user is null || !user.IsActive) return Results.Unauthorized();
            var roles = await users.GetRolesAsync(user);
            var permissions = await current.PermissionCodesAsync(cancellationToken);
            var departments = await db.UserDepartments.Where(x => x.UserId == user.Id)
                .Select(x => new { x.DepartmentId, x.Department.Name, x.IsPrimary }).ToArrayAsync(cancellationToken);
            return Results.Ok(new { user.Id, user.Email, user.DisplayName, Roles = roles, Permissions = permissions, Departments = departments });
        }).RequireAuthorization();

        group.MapGet("/entra", (HttpContext context) =>
        {
            if (!entraEnabled) return Results.NotFound();
            return Results.Challenge(new AuthenticationProperties { RedirectUri = "/api/v1/auth/entra/complete" }, ["Entra"]);
        }).AllowAnonymous();

        group.MapGet("/entra/complete", async (HttpContext context, UserManager<AppUser> users, SignInManager<AppUser> signInManager, AppDbContext db, CancellationToken cancellationToken) =>
        {
            if (!entraEnabled) return Results.NotFound();
            var auth = await context.AuthenticateAsync(IdentityConstants.ExternalScheme);
            var email = auth.Principal?.FindFirstValue(ClaimTypes.Email) ?? auth.Principal?.FindFirstValue("preferred_username");
            var user = string.IsNullOrWhiteSpace(email) ? null : await users.FindByEmailAsync(email);
            if (user is null || !user.IsActive) return Results.Problem("This Microsoft account has not been pre-approved.", statusCode: Microsoft.AspNetCore.Http.StatusCodes.Status403Forbidden);
            await signInManager.SignInAsync(user, isPersistent: false);
            db.AuditEntries.Add(new Wcf.Core.AuditEntry
            {
                ActorUserId = user.Id,
                Action = "user.login_entra",
                EntityType = "User",
                EntityId = user.Id.ToString(),
                IpAddress = context.Connection.RemoteIpAddress?.ToString(),
                UserAgent = context.Request.Headers.UserAgent.ToString(),
                CorrelationId = context.TraceIdentifier
            });
            await db.SaveChangesAsync(cancellationToken);
            await context.SignOutAsync(IdentityConstants.ExternalScheme);
            return Results.Redirect("/");
        }).AllowAnonymous();

        return app;
    }
}
