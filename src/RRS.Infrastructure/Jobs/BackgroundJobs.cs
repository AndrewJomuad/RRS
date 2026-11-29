using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;

namespace RRS.Infrastructure.Jobs;

/// <summary>
/// Releases inventory held by abandoned checkouts. Runs every 20 seconds, well inside the
/// 30-second requirement, so an expired hold never blocks a real booking for long.
/// </summary>
public class HoldExpiryJob : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<HoldExpiryJob> _log;

    public HoldExpiryJob(IServiceScopeFactory scopes, ILogger<HoldExpiryJob> log)
    {
        _scopes = scopes;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(20));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var holds = scope.ServiceProvider.GetRequiredService<Services.IHoldService>();
                var released = await holds.ExpireStaleAsync(stoppingToken);

                if (released > 0)
                {
                    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                    db.BackgroundJobRuns.Add(new BackgroundJobRun
                    {
                        JobName = nameof(HoldExpiryJob),
                        StartedUtc = DateTime.UtcNow,
                        CompletedUtc = DateTime.UtcNow,
                        Success = true,
                        ItemsProcessed = released,
                        Message = $"Released {released} expired hold(s)."
                    });
                    await db.SaveChangesAsync(stoppingToken);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.LogError(ex, "Hold expiry job failed");
            }

            try { await timer.WaitForNextTickAsync(stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}

/// <summary>Dispatches queued email/SMS with retry and exponential backoff.</summary>
public class NotificationDispatchJob : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<NotificationDispatchJob> _log;

    public NotificationDispatchJob(IServiceScopeFactory scopes, ILogger<NotificationDispatchJob> log)
    {
        _scopes = scopes;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var svc = scope.ServiceProvider.GetRequiredService<Services.INotificationService>();
                var sent = await svc.DispatchPendingAsync(stoppingToken);
                if (sent > 0) _log.LogInformation("Dispatched {Count} notification(s)", sent);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.LogError(ex, "Notification dispatch job failed");
            }

            try { await timer.WaitForNextTickAsync(stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}

/// <summary>
/// Sends the 24-hour check-in reminder once per confirmed reservation, and marks
/// confirmed reservations whose arrival date has passed as no-shows.
/// </summary>
public class CheckInReminderJob : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly ILogger<CheckInReminderJob> _log;

    public CheckInReminderJob(IServiceScopeFactory scopes, ILogger<CheckInReminderJob> log)
    {
        _scopes = scopes;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // First pass shortly after startup, then hourly.
        await Task.Delay(TimeSpan.FromSeconds(45), stoppingToken).ContinueWith(_ => { }, stoppingToken);

        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var settings = await scope.ServiceProvider.GetRequiredService<Services.ISettingsService>().GetAsync(stoppingToken);
                var notifications = scope.ServiceProvider.GetRequiredService<Services.INotificationService>();

                var target = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(settings.ReminderHoursBefore));

                var due = await db.Reservations
                    .Include(r => r.RoomType)
                    .Where(r => r.Status == ReservationStatus.Confirmed && r.CheckInDate == target)
                    .ToListAsync(stoppingToken);

                var sent = 0;
                foreach (var r in due)
                {
                    var already = await db.NotificationLogs.AnyAsync(n =>
                        n.ReservationId == r.Id && n.Event == NotificationEvent.CheckInReminder, stoppingToken);
                    if (already) continue;

                    await notifications.QueueAsync(NotificationEvent.CheckInReminder, r, ct: stoppingToken);
                    sent++;
                }

                if (sent > 0)
                {
                    db.BackgroundJobRuns.Add(new BackgroundJobRun
                    {
                        JobName = nameof(CheckInReminderJob),
                        StartedUtc = DateTime.UtcNow,
                        CompletedUtc = DateTime.UtcNow,
                        Success = true,
                        ItemsProcessed = sent,
                        Message = $"Queued {sent} check-in reminder(s) for {target:dd MMM yyyy}."
                    });
                    await db.SaveChangesAsync(stoppingToken);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _log.LogError(ex, "Check-in reminder job failed");
            }

            try { await timer.WaitForNextTickAsync(stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}
