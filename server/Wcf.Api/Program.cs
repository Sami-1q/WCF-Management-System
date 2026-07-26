using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Wcf.Api;
using Wcf.Core;
using Wcf.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("ConnectionStrings:Default is required.");

var databaseProvider = builder.Configuration["Database:Provider"] ?? "Postgres";
builder.Services.AddDbContext<AppDbContext>(options =>
{
    if (databaseProvider.Equals("InMemory", StringComparison.OrdinalIgnoreCase))
        options.UseInMemoryDatabase("wcf-browser-qa");
    else
        options.UseNpgsql(connectionString);
});
builder.Services.AddIdentity<AppUser, IdentityRole<Guid>>(options =>
{
    options.Password.RequiredLength = 12;
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.User.RequireUniqueEmail = true;
})
.AddEntityFrameworkStores<AppDbContext>()
.AddDefaultTokenProviders();

builder.Services.Configure<SecurityStampValidatorOptions>(options =>
    options.ValidationInterval = TimeSpan.Zero);

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "wcf.session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.SlidingExpiration = true;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = Microsoft.AspNetCore.Http.StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = Microsoft.AspNetCore.Http.StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});

var entraEnabled = builder.Configuration.GetValue<bool>("Entra:Enabled");
var entraOnlyEmployees = builder.Configuration.GetValue("Authentication:EntraOnlyEmployees", true);
var emergencyAdminUserName = builder.Configuration["Authentication:EmergencyAdminUserName"] ?? "admin";
if (builder.Environment.IsProduction())
{
    var productionProblems = new List<string>();
    if (!entraEnabled) productionProblems.Add("Entra:Enabled must be true.");
    if (!entraOnlyEmployees) productionProblems.Add("Authentication:EntraOnlyEmployees must be true.");
    if (builder.Configuration.GetValue("Seed:DemoUsers", false)) productionProblems.Add("Seed:DemoUsers must be false.");
    if (!builder.Configuration.GetValue("Seed:DisableDemoUsers", true)) productionProblems.Add("Seed:DisableDemoUsers must be true.");
    if (!builder.Configuration.GetValue<bool>("Antivirus:Enabled")) productionProblems.Add("Antivirus:Enabled must be true.");
    if (!Uri.TryCreate(builder.Configuration["PublicUrl"], UriKind.Absolute, out var publicUrl) || publicUrl.Scheme != Uri.UriSchemeHttps)
        productionProblems.Add("PublicUrl must be an absolute HTTPS address.");
    if (connectionString.Contains("REPLACE_WITH", StringComparison.OrdinalIgnoreCase) ||
        connectionString.Contains("CHANGE_ME", StringComparison.OrdinalIgnoreCase))
        productionProblems.Add("A placeholder database password cannot be used.");
    foreach (var key in new[] { "Entra:TenantId", "Entra:ClientId", "Entra:ClientSecret", "DataProtection:KeyPath" })
        if (string.IsNullOrWhiteSpace(builder.Configuration[key])) productionProblems.Add($"{key} is required.");
    if (productionProblems.Count > 0)
        throw new InvalidOperationException($"Unsafe production configuration: {string.Join(" ", productionProblems)}");
}
if (entraEnabled)
{
    builder.Services.AddAuthentication().AddOpenIdConnect("Entra", options =>
    {
        options.SignInScheme = IdentityConstants.ExternalScheme;
        options.Authority = $"https://login.microsoftonline.com/{builder.Configuration["Entra:TenantId"]}/v2.0";
        options.ClientId = builder.Configuration["Entra:ClientId"] ?? string.Empty;
        options.ClientSecret = builder.Configuration["Entra:ClientSecret"] ?? string.Empty;
        options.ResponseType = "code";
        options.SaveTokens = false;
        options.GetClaimsFromUserInfoEndpoint = true;
        options.Scope.Add("email");
        options.TokenValidationParameters = new TokenValidationParameters { NameClaimType = "name", RoleClaimType = "roles" };
        options.Events = new OpenIdConnectEvents
        {
            OnTokenValidated = async context =>
            {
                if (builder.Configuration.GetValue<bool>("Entra:RequireMfaClaim"))
                {
                    var methods = context.Principal?.FindAll("amr").Select(claim => claim.Value).ToArray() ?? [];
                    if (!methods.Contains("mfa", StringComparer.OrdinalIgnoreCase))
                    {
                        context.Fail("Company MFA was not confirmed by Microsoft Entra.");
                        return;
                    }
                }
                var email = context.Principal?.FindFirstValue(ClaimTypes.Email)
                    ?? context.Principal?.FindFirstValue("preferred_username");
                var users = context.HttpContext.RequestServices.GetRequiredService<UserManager<AppUser>>();
                var user = string.IsNullOrWhiteSpace(email) ? null : await users.FindByEmailAsync(email);
                if (user is null || !user.IsActive) context.Fail("This Microsoft account has not been pre-approved.");
            },
            OnRemoteFailure = context =>
            {
                context.HandleResponse();
                var message = context.Failure?.Message.Contains("pre-approved", StringComparison.OrdinalIgnoreCase) == true
                    ? "Your Microsoft account is valid, but it has not been added as an active Workflow Service Desk user. Ask an administrator to add your exact company email."
                    : context.Failure?.Message.Contains("MFA", StringComparison.OrdinalIgnoreCase) == true
                        ? "Microsoft Entra did not confirm company MFA for this sign-in. Contact your Microsoft 365 administrator."
                    : "Microsoft sign-in could not be completed. Check the Entra configuration and try again.";
                context.Response.Redirect($"/?entraError={Uri.EscapeDataString(message)}");
                return Task.CompletedTask;
            }
        };
    });
}

builder.Services.AddAntiforgery(options => options.HeaderName = "X-XSRF-TOKEN");
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("WorkflowServiceDesk");
if (builder.Configuration.GetValue<bool>("DataProtection:Ephemeral"))
    dataProtection.UseEphemeralDataProtectionProvider();
else if (!string.IsNullOrWhiteSpace(builder.Configuration["DataProtection:KeyPath"]))
{
    var keyPath = builder.Configuration["DataProtection:KeyPath"]!;
    Directory.CreateDirectory(keyPath);
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keyPath));
}
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddSignalR();
builder.Services.AddHealthChecks();
builder.Services.AddHttpClient("external-notifications", client => client.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = Microsoft.AspNetCore.Http.StatusCodes.Status429TooManyRequests;
    options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<CurrentUser>();
builder.Services.AddScoped<RequestAccessService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddSingleton<INotificationChannel, GraphEmailNotificationChannel>();
builder.Services.AddSingleton<INotificationChannel, TeamsWorkflowNotificationChannel>();
builder.Services.AddHostedService<ManagerDigestService>();
builder.Services.AddHostedService<OverdueNotificationService>();
builder.Services.AddScoped<RequestNumberGenerator>();
builder.Services.AddSingleton<IWorkflowService, WorkflowService>();
var fileRoot = builder.Configuration["FileStorage:RootPath"] ?? "../../storage";
builder.Services.AddSingleton<IFileStorage>(_ => new LocalFileStorage(fileRoot));
if (builder.Configuration.GetValue<bool>("Antivirus:Enabled"))
{
    var antivirusHost = builder.Configuration["Antivirus:Host"] ?? "antivirus";
    var antivirusPort = builder.Configuration.GetValue("Antivirus:Port", 3310);
    builder.Services.AddSingleton<IFileScanner>(_ => new ClamAvFileScanner(antivirusHost, antivirusPort));
}
else
{
    builder.Services.AddSingleton<IFileScanner, NoOpFileScanner>();
}

var app = builder.Build();
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api") &&
        (HttpMethods.IsPost(context.Request.Method) ||
         HttpMethods.IsPut(context.Request.Method) ||
         HttpMethods.IsPatch(context.Request.Method) ||
         HttpMethods.IsDelete(context.Request.Method)))
    {
        if (!context.Request.Path.StartsWithSegments("/api/v1/auth/entra"))
        {
            var antiforgery = context.RequestServices.GetRequiredService<Microsoft.AspNetCore.Antiforgery.IAntiforgery>();
            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (Microsoft.AspNetCore.Antiforgery.AntiforgeryValidationException)
            {
                context.Response.StatusCode = Microsoft.AspNetCore.Http.StatusCodes.Status400BadRequest;
                await context.Response.WriteAsJsonAsync(new Microsoft.AspNetCore.Mvc.ProblemDetails
                {
                    Status = Microsoft.AspNetCore.Http.StatusCodes.Status400BadRequest,
                    Title = "Invalid antiforgery token",
                    Detail = "Refresh the page and try the action again."
                });
                return;
            }
        }
    }
    await next();
});

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.MapHealthChecks("/health");
app.MapHub<NotificationHub>("/hubs/notifications").RequireAuthorization();
app.MapAuthEndpoints(entraEnabled, entraOnlyEmployees, emergencyAdminUserName);
app.MapAdminEndpoints();
app.MapRequestEndpoints();
app.MapDashboardEndpoints();

if (!app.Environment.IsEnvironment("Testing"))
{
    using var scope = app.Services.CreateScope();
    var services = scope.ServiceProvider;
    var db = services.GetRequiredService<AppDbContext>();
    var userManager = services.GetRequiredService<UserManager<AppUser>>();
    await SeedData.InitializeAsync(
        db,
        services.GetRequiredService<RoleManager<IdentityRole<Guid>>>(),
        userManager,
        builder.Configuration["Seed:DemoPassword"],
        app.Environment.IsDevelopment() && builder.Configuration.GetValue("Seed:DemoUsers", true),
        builder.Configuration.GetValue("Seed:DisableDemoUsers", false));

    if (args.Contains("--reset-admin-password", StringComparer.OrdinalIgnoreCase))
    {
        if (!app.Environment.IsDevelopment())
            throw new InvalidOperationException("Administrator password recovery is only available in Development.");
        var recoveryPassword = builder.Configuration["Seed:DemoPassword"];
        if (string.IsNullOrWhiteSpace(recoveryPassword))
            throw new InvalidOperationException("Seed:DemoPassword must be configured for administrator password recovery.");
        var administrator = await userManager.FindByNameAsync("admin")
            ?? throw new InvalidOperationException("The built-in administrator account was not found.");
        var token = await userManager.GeneratePasswordResetTokenAsync(administrator);
        var reset = await userManager.ResetPasswordAsync(administrator, token, recoveryPassword);
        if (!reset.Succeeded)
            throw new InvalidOperationException(string.Join("; ", reset.Errors.Select(x => x.Description)));
        var unlock = await userManager.SetLockoutEndDateAsync(administrator, null);
        var clearFailures = await userManager.ResetAccessFailedCountAsync(administrator);
        if (!unlock.Succeeded || !clearFailures.Succeeded)
            throw new InvalidOperationException(string.Join("; ", unlock.Errors.Concat(clearFailures.Errors).Select(x => x.Description)));
        db.AuditEntries.Add(new AuditEntry
        {
            ActorUserId = null,
            Action = "user.password_recovery",
            EntityType = "User",
            EntityId = administrator.Id.ToString(),
            UserAgent = "Workflow Service Desk maintenance command",
            CorrelationId = Guid.NewGuid().ToString("N")
        });
        await db.SaveChangesAsync();
        Console.WriteLine("Administrator password reset and account unlocked.");
        return;
    }
}

await app.RunAsync();

public partial class Program;
