using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using TailorFit.Api.Data;
using TailorFit.Api.Hubs;
using TailorFit.Api.Models;

namespace TailorFit.Api.Services;

public interface INotificationService
{
    Task NotifyRoleAsync(string targetRole, string title, string body, bool sendEmail = false);
    Task NotifyUserAsync(string userId, string role, string title, string body, bool sendEmail = false);
}

public class NotificationService : INotificationService
{
    private readonly IHubContext<TailorFitHub> _hub;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHttpClientFactory _httpFactory;
    private readonly ILogger<NotificationService> _logger;
    private readonly string? _resendApiKey;
    private readonly string _resendFrom;
    private readonly bool _firebaseReady;

    public NotificationService(
        IHubContext<TailorFitHub> hub,
        IServiceScopeFactory scopeFactory,
        IHttpClientFactory httpFactory,
        ILogger<NotificationService> logger,
        IConfiguration config)
    {
        _hub = hub;
        _scopeFactory = scopeFactory;
        _httpFactory = httpFactory;
        _logger = logger;
        _resendApiKey = config["RESEND_API_KEY"];
        _resendFrom = config["RESEND_FROM_EMAIL"] ?? "TailorFit <notifications@tailorfit.app>";

        var credPath = config["FIREBASE_CREDENTIALS_PATH"];
        if (!string.IsNullOrWhiteSpace(credPath) && File.Exists(credPath))
        {
            if (FirebaseApp.DefaultInstance is null)
            {
                FirebaseApp.Create(new AppOptions { Credential = GoogleCredential.FromFile(credPath) });
            }
            _firebaseReady = true;
        }
    }

    public async Task NotifyRoleAsync(string targetRole, string title, string body, bool sendEmail = false)
    {
        var record = new NotificationRecord { TargetRole = targetRole, Title = title, Body = body };
        using (var scope = _scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TailorFitDbContext>();
            db.Notifications.Add(record);
            await db.SaveChangesAsync();

            if (sendEmail && !string.IsNullOrWhiteSpace(_resendApiKey))
            {
                var query = db.Users.AsNoTracking();
                if (!targetRole.Equals("All", StringComparison.OrdinalIgnoreCase))
                    query = query.Where(u => u.Role.ToLower() == targetRole.ToLower());

                var emails = await query.Select(u => u.Email).ToListAsync();
                foreach (var email in emails)
                    await SendResendEmailAsync(email, title, body);
            }
        }

        var payload = new NotificationPayload(record.Id, targetRole, title, body, record.CreatedAtUtc);
        if (targetRole.Equals("All", StringComparison.OrdinalIgnoreCase))
            await _hub.Clients.All.SendAsync("NotificationReceived", payload);
        else
            await _hub.Clients.Group($"role:{targetRole.ToLowerInvariant()}").SendAsync("NotificationReceived", payload);

        if (_firebaseReady)
        {
            var topic = $"tailorfit_{targetRole.ToLowerInvariant()}";
            try
            {
                await FirebaseMessaging.DefaultInstance.SendAsync(new Message
                {
                    Topic = topic,
                    Notification = new Notification { Title = title, Body = body }
                });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "FCM topic push failed for {Topic}", topic);
            }
        }
    }

    public async Task NotifyUserAsync(string userId, string role, string title, string body, bool sendEmail = false)
    {
        var record = new NotificationRecord { UserId = userId, TargetRole = role, Title = title, Body = body };
        List<string> fcmTokens;
        string? userEmail;

        using (var scope = _scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TailorFitDbContext>();
            db.Notifications.Add(record);
            await db.SaveChangesAsync();

            fcmTokens = await db.DeviceTokens.AsNoTracking()
                .Where(d => d.UserId == userId)
                .Select(d => d.FcmToken)
                .ToListAsync();

            userEmail = await db.Users.AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => u.Email)
                .FirstOrDefaultAsync();
        }

        var payload = new NotificationPayload(record.Id, role, title, body, record.CreatedAtUtc);
        await _hub.Clients.Group($"user:{userId}").SendAsync("NotificationReceived", payload);

        if (_firebaseReady && fcmTokens.Count > 0)
        {
            foreach (var token in fcmTokens)
            {
                try
                {
                    await FirebaseMessaging.DefaultInstance.SendAsync(new Message
                    {
                        Token = token,
                        Notification = new Notification { Title = title, Body = body }
                    });
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "FCM direct push failed for user {UserId}", userId);
                }
            }
        }

        if (sendEmail && !string.IsNullOrWhiteSpace(userEmail) && !string.IsNullOrWhiteSpace(_resendApiKey))
        {
            await SendResendEmailAsync(userEmail, title, body);
        }
    }

    private async Task SendResendEmailAsync(string to, string subject, string text)
    {
        var client = _httpFactory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _resendApiKey);
        var json = JsonSerializer.Serialize(new { from = _resendFrom, to = new[] { to }, subject, text });
        using var resp = await client.PostAsync("https://api.resend.com/emails", new StringContent(json, Encoding.UTF8, "application/json"));
        if (!resp.IsSuccessStatusCode)
            _logger.LogWarning("Resend email failed with status {Status}", resp.StatusCode);
    }
}
