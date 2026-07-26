using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Wcf.Core;
using Wcf.Infrastructure;

namespace Wcf.Api;

public sealed class GraphEmailNotificationChannel(
    IHttpClientFactory clients,
    IConfiguration configuration,
    ILogger<GraphEmailNotificationChannel> logger) : INotificationChannel
{
    public string Name => "Microsoft Graph email";
    public bool IsEnabled =>
        configuration.GetValue<bool>("Notifications:GraphEmail:Enabled") &&
        !string.IsNullOrWhiteSpace(configuration["Notifications:GraphEmail:Sender"]);

    public async Task SendAsync(ExternalNotificationMessage message, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return;
        var tenant = configuration["Notifications:GraphEmail:TenantId"] ?? configuration["Entra:TenantId"];
        var clientId = configuration["Notifications:GraphEmail:ClientId"] ?? configuration["Entra:ClientId"];
        var secret = configuration["Notifications:GraphEmail:ClientSecret"] ?? configuration["Entra:ClientSecret"];
        var sender = configuration["Notifications:GraphEmail:Sender"];
        if (new[] { tenant, clientId, secret, sender }.Any(string.IsNullOrWhiteSpace))
            throw new InvalidOperationException("Microsoft Graph email settings are incomplete.");

        var client = clients.CreateClient("external-notifications");
        using var tokenResponse = await client.PostAsync(
            $"https://login.microsoftonline.com/{Uri.EscapeDataString(tenant!)}/oauth2/v2.0/token",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = clientId!,
                ["client_secret"] = secret!,
                ["scope"] = "https://graph.microsoft.com/.default",
                ["grant_type"] = "client_credentials"
            }),
            cancellationToken);
        tokenResponse.EnsureSuccessStatusCode();
        using var tokenJson = JsonDocument.Parse(await tokenResponse.Content.ReadAsStringAsync(cancellationToken));
        var token = tokenJson.RootElement.GetProperty("access_token").GetString()
            ?? throw new InvalidOperationException("Microsoft Graph did not return an access token.");

        var link = string.IsNullOrWhiteSpace(message.RequestUrl)
            ? string.Empty
            : $"<p><a href=\"{WebUtility.HtmlEncode(message.RequestUrl)}\">Open ticket</a></p>";
        var payload = new
        {
            message = new
            {
                subject = $"Workflow Service Desk — {message.Title}",
                body = new
                {
                    contentType = "HTML",
                    content = $"<p>Hello {WebUtility.HtmlEncode(message.RecipientDisplayName)},</p><p>{WebUtility.HtmlEncode(message.Body)}</p>{link}<p>Workflow Service Desk</p>"
                },
                toRecipients = new[] { new { emailAddress = new { address = message.RecipientEmail } } }
            },
            saveToSentItems = true
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(sender!)}/sendMail")
        {
            Content = JsonContent.Create(payload)
        };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
            logger.LogError("Graph email delivery failed with status {Status}: {Body}", response.StatusCode, await response.Content.ReadAsStringAsync(cancellationToken));
        response.EnsureSuccessStatusCode();
    }
}

public sealed class TeamsWorkflowNotificationChannel(
    IHttpClientFactory clients,
    IConfiguration configuration) : INotificationChannel
{
    public string Name => "Microsoft Teams workflow";
    public bool IsEnabled =>
        configuration.GetValue<bool>("Notifications:Teams:Enabled") &&
        !string.IsNullOrWhiteSpace(configuration["Notifications:Teams:WebhookUrl"]);

    public async Task SendAsync(ExternalNotificationMessage message, CancellationToken cancellationToken)
    {
        if (!IsEnabled) return;
        var payload = new
        {
            type = "message",
            attachments = new[]
            {
                new
                {
                    contentType = "application/vnd.microsoft.card.adaptive",
                    content = new
                    {
                        type = "AdaptiveCard",
                        version = "1.4",
                        body = new object[]
                        {
                            new { type = "TextBlock", text = $"Workflow Service Desk — {message.Title}", weight = "Bolder", size = "Medium", wrap = true },
                            new { type = "TextBlock", text = message.Body, wrap = true },
                            new { type = "TextBlock", text = $"Recipient: {message.RecipientDisplayName}", isSubtle = true, wrap = true }
                        },
                        actions = string.IsNullOrWhiteSpace(message.RequestUrl)
                            ? Array.Empty<object>()
                            : new object[] { new { type = "Action.OpenUrl", title = "Open ticket", url = message.RequestUrl } }
                    }
                }
            }
        };
        var client = clients.CreateClient("external-notifications");
        using var response = await client.PostAsJsonAsync(configuration["Notifications:Teams:WebhookUrl"], payload, cancellationToken);
        response.EnsureSuccessStatusCode();
    }
}

public sealed class ManagerDigestService(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    ILogger<ManagerDigestService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await SendDigestsAsync(stoppingToken); }
            catch (Exception exception) { logger.LogError(exception, "Manager notification digest failed."); }
            await Task.Delay(TimeSpan.FromMinutes(15), stoppingToken);
        }
    }

    private async Task SendDigestsAsync(CancellationToken cancellationToken)
    {
        if (!configuration.GetValue("Notifications:ManagerDigest:Enabled", true)) return;
        var zoneId = configuration["Notifications:ManagerDigest:TimeZone"] ?? "Asia/Riyadh";
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        var localNow = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone);
        var hour = configuration.GetValue("Notifications:ManagerDigest:Hour", 8);
        if (localNow.Hour < hour) return;
        var digestKey = localNow.ToString("yyyyMMdd");
        var since = DateTimeOffset.UtcNow.AddHours(-24);

        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var channels = scope.ServiceProvider.GetServices<INotificationChannel>().Where(channel => channel.IsEnabled).ToArray();
        if (channels.Length == 0) return;
        var managerRoleNames = new[] { RoleNames.ItManager, RoleNames.DepartmentManager };
        var managers = await (
            from user in db.Users
            join userRole in db.UserRoles on user.Id equals userRole.UserId
            join role in db.Roles on userRole.RoleId equals role.Id
            where user.IsActive && managerRoleNames.Contains(role.Name!)
            select user).Distinct().ToArrayAsync(cancellationToken);

        foreach (var manager in managers)
        {
            var marker = $"{manager.Id:N}:{digestKey}";
            if (await db.AuditEntries.AnyAsync(entry => entry.Action == "notification.manager_digest" && entry.EntityId == marker, cancellationToken))
                continue;
            var notifications = await db.Notifications.AsNoTracking()
                .Where(note => note.RecipientUserId == manager.Id && note.CreatedAt >= since)
                .OrderBy(note => note.CreatedAt).ToArrayAsync(cancellationToken);
            if (notifications.Length == 0) continue;

            var counts = notifications.GroupBy(note => note.Type).Select(group => $"{group.Count()} {Friendly(group.Key)}");
            var body = $"{notifications.Length} updates in the last 24 hours: {string.Join(", ", counts)}.";
            var message = new ExternalNotificationMessage(manager.Email!, manager.DisplayName, "manager.digest", "Daily manager summary", body, configuration["PublicUrl"]);
            foreach (var channel in channels)
                await channel.SendAsync(message, cancellationToken);
            db.AuditEntries.Add(new AuditEntry
            {
                ActorUserId = null,
                Action = "notification.manager_digest",
                EntityType = "NotificationDigest",
                EntityId = marker,
                AfterJson = JsonSerializer.Serialize(new { manager.Id, Count = notifications.Length, Channels = channels.Select(channel => channel.Name) }),
                CorrelationId = Guid.NewGuid().ToString("N")
            });
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static string Friendly(string type) => type switch
    {
        "approval.required" => "approvals awaiting action",
        "request.assigned" => "assignments",
        "request.overdue" => "overdue tickets",
        "approval.reject" => "rejections",
        _ => "ticket updates"
    };
}

public sealed class OverdueNotificationService(
    IServiceScopeFactory scopes,
    ILogger<OverdueNotificationService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await CreateOverdueNotificationsAsync(stoppingToken); }
            catch (Exception exception) { logger.LogError(exception, "Overdue notification scan failed."); }
            await Task.Delay(TimeSpan.FromMinutes(30), stoppingToken);
        }
    }

    private async Task CreateOverdueNotificationsAsync(CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<NotificationService>();
        var dayStart = DateTimeOffset.UtcNow.Date;
        var requests = await db.WorkRequests.AsNoTracking().Include(request => request.Status)
            .Where(request => request.DueAt < DateTimeOffset.UtcNow && request.CompletedAt == null &&
                              request.Status.Code != WorkflowStatusCodes.Rejected &&
                              request.Status.Code != WorkflowStatusCodes.Cancelled)
            .ToArrayAsync(cancellationToken);
        var created = new List<UserNotification>();
        foreach (var request in requests)
        {
            var recipients = new Guid?[] { request.AssignedEmployeeId, request.RequiredApproverId, request.CreatedByUserId }.Where(id => id.HasValue).Select(id => id!.Value).Distinct();
            foreach (var recipient in recipients)
            {
                var alreadySent = await db.Notifications.AnyAsync(note =>
                    note.RecipientUserId == recipient && note.RequestId == request.Id &&
                    note.Type == "request.overdue" && note.CreatedAt >= dayStart, cancellationToken);
                if (!alreadySent)
                    created.Add(service.Add(recipient, request.Id, "request.overdue", "Ticket overdue", $"{request.RequestNumber} is past its due date."));
            }
        }
        if (created.Count == 0) return;
        await db.SaveChangesAsync(cancellationToken);
        foreach (var notification in created) await service.PublishAsync(notification, cancellationToken);
    }
}
