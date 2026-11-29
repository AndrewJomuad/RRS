using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;

namespace RRS.Infrastructure.Services;

public interface INotificationService
{
    Task QueueAsync(NotificationEvent evt, Reservation reservation, string? extraNote = null, CancellationToken ct = default);
    Task<int> DispatchPendingAsync(CancellationToken ct = default);
    Task<string> RenderAsync(string template, Reservation r, string? extraNote = null);
}

public class NotificationService : INotificationService
{
    private readonly AppDbContext _db;
    private readonly ISettingsService _settings;
    private readonly IEmailSender _email;
    private readonly ISmsSender _sms;
    private readonly ILogger<NotificationService> _log;

    public NotificationService(AppDbContext db, ISettingsService settings, IEmailSender email,
        ISmsSender sms, ILogger<NotificationService> log)
    {
        _db = db;
        _settings = settings;
        _email = email;
        _sms = sms;
        _log = log;
    }

    public async Task QueueAsync(NotificationEvent evt, Reservation reservation, string? extraNote = null, CancellationToken ct = default)
    {
        var settings = await _settings.GetAsync(ct);
        var templates = await _db.NotificationTemplates
            .Where(t => t.Event == evt && t.IsActive)
            .ToListAsync(ct);

        if (templates.Count == 0)
        {
            _log.LogWarning("No active notification template for {Event}", evt);
            return;
        }

        foreach (var t in templates)
        {
            if (t.Channel == NotificationChannel.Email && !settings.EmailEnabled) continue;
            if (t.Channel == NotificationChannel.Sms && !settings.SmsEnabled) continue;

            var recipient = t.Channel == NotificationChannel.Email
                ? reservation.GuestEmail
                : reservation.GuestPhone;

            if (string.IsNullOrWhiteSpace(recipient)) continue;

            _db.NotificationLogs.Add(new NotificationLog
            {
                Event = evt,
                Channel = t.Channel,
                Recipient = recipient,
                Subject = await RenderAsync(t.Subject, reservation, extraNote),
                Body = await RenderAsync(t.Channel == NotificationChannel.Email ? t.BodyHtml : t.BodyText, reservation, extraNote),
                Status = NotificationStatus.Queued,
                CreatedUtc = DateTime.UtcNow,
                NextAttemptUtc = DateTime.UtcNow,
                ReservationId = reservation.Id
            });
        }

        // Notification failures must never roll back a successful reservation.
        try { await _db.SaveChangesAsync(ct); }
        catch (Exception ex) { _log.LogError(ex, "Failed to queue notifications for reservation {Id}", reservation.Id); }
    }

    public async Task<int> DispatchPendingAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var pending = await _db.NotificationLogs
            .Where(n => n.Status == NotificationStatus.Queued && n.NextAttemptUtc <= now)
            .OrderBy(n => n.CreatedUtc)
            .Take(50)
            .ToListAsync(ct);

        var sent = 0;
        foreach (var n in pending)
        {
            n.Attempts++;
            try
            {
                var ok = n.Channel == NotificationChannel.Email
                    ? await _email.SendAsync(n.Recipient, n.Subject, n.Body, ct)
                    : await _sms.SendAsync(n.Recipient, n.Body, ct);

                if (ok)
                {
                    n.Status = NotificationStatus.Sent;
                    n.SentUtc = DateTime.UtcNow;
                    n.LastError = null;
                    sent++;
                }
                else
                {
                    ScheduleRetry(n, "Provider returned a failure.");
                }
            }
            catch (Exception ex)
            {
                ScheduleRetry(n, ex.Message);
            }
        }

        await _db.SaveChangesAsync(ct);
        return sent;
    }

    private static void ScheduleRetry(NotificationLog n, string error)
    {
        n.LastError = error.Length > 900 ? error[..900] : error;

        if (n.Attempts >= 3)
        {
            n.Status = NotificationStatus.Abandoned; // surfaces on the failed-message exception list
            return;
        }

        // Exponential backoff: 1 min, 4 min, then give up.
        var delayMinutes = Math.Pow(2, n.Attempts) - 1;
        n.NextAttemptUtc = DateTime.UtcNow.AddMinutes(delayMinutes);
        n.Status = NotificationStatus.Queued;
    }

    public Task<string> RenderAsync(string template, Reservation r, string? extraNote = null)
    {
        var body = template
            .Replace("{{GuestName}}", $"{r.GuestFirstName} {r.GuestLastName}".Trim())
            .Replace("{{FirstName}}", r.GuestFirstName)
            .Replace("{{ConfirmationNumber}}", r.ConfirmationNumber)
            .Replace("{{RoomType}}", r.RoomType?.Name ?? "")
            .Replace("{{CheckIn}}", r.CheckInDate.ToString("dd MMM yyyy"))
            .Replace("{{CheckOut}}", r.CheckOutDate.ToString("dd MMM yyyy"))
            .Replace("{{Nights}}", r.Nights.ToString())
            .Replace("{{Adults}}", r.Adults.ToString())
            .Replace("{{Children}}", r.Children.ToString())
            .Replace("{{Total}}", r.TotalAmount.ToString("N2"))
            .Replace("{{Paid}}", r.AmountPaid.ToString("N2"))
            .Replace("{{Balance}}", r.OutstandingBalance.ToString("N2"))
            .Replace("{{Status}}", r.Status.ToString())
            .Replace("{{PaymentStatus}}", r.PaymentStatus.ToString())
            .Replace("{{RoomNumber}}", r.AssignedRoom?.RoomNumber ?? "To be assigned")
            .Replace("{{Note}}", extraNote ?? "");

        return Task.FromResult(body);
    }
}

public interface IEmailSender
{
    Task<bool> SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default);
}

public interface ISmsSender
{
    Task<bool> SendAsync(string to, string message, CancellationToken ct = default);
}

/// <summary>
/// Development transport: writes messages to the outbox folder and the log instead of
/// pretending to deliver them. Swap for SMTP/SendGrid by registering another IEmailSender.
/// </summary>
public class FileOutboxEmailSender : IEmailSender
{
    private readonly ILogger<FileOutboxEmailSender> _log;
    private readonly string _dir;

    public FileOutboxEmailSender(ILogger<FileOutboxEmailSender> log, string dir)
    {
        _log = log;
        _dir = dir;
        Directory.CreateDirectory(_dir);
    }

    public async Task<bool> SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default)
    {
        var safe = string.Join("_", to.Split(Path.GetInvalidFileNameChars()));
        var path = Path.Combine(_dir, $"{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}_{safe}.html");
        await File.WriteAllTextAsync(path, htmlBody, Encoding.UTF8, ct);
        _log.LogInformation("Email queued to outbox {Path} for {To}: {Subject}", path, to, subject);
        return true;
    }
}

public class FileOutboxSmsSender : ISmsSender
{
    private readonly ILogger<FileOutboxSmsSender> _log;
    private readonly string _dir;

    public FileOutboxSmsSender(ILogger<FileOutboxSmsSender> log, string dir)
    {
        _log = log;
        _dir = dir;
        Directory.CreateDirectory(_dir);
    }

    public async Task<bool> SendAsync(string to, string message, CancellationToken ct = default)
    {
        var safe = string.Join("_", to.Split(Path.GetInvalidFileNameChars()));
        var path = Path.Combine(_dir, $"{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}_{safe}.txt");
        await File.WriteAllTextAsync(path, message, Encoding.UTF8, ct);
        _log.LogInformation("SMS queued to outbox {Path} for {To}", path, to);
        return true;
    }
}
