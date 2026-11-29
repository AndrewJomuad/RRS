using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;
using RRS.Infrastructure.Services;
using RRS.Web.Models;
using RRS.Web.Services;

namespace RRS.Web.Controllers;

[Authorize(Policy = Policies.ManagerOrAdmin)]
public class SettingsController : Controller
{
    private readonly AppDbContext _db;
    private readonly ISettingsService _settings;
    private readonly IAuditService _audit;
    private readonly CurrentUserService _current;

    public SettingsController(AppDbContext db, ISettingsService settings, IAuditService audit, CurrentUserService current)
    {
        _db = db;
        _settings = settings;
        _audit = audit;
        _current = current;
    }

    [HttpGet("/staff/settings")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var all = await _settings.GetAllAsync(ct);

        return View(new SettingsViewModel
        {
            Settings = all,
            Values = all.ToDictionary(s => s.Key, s => s.Value),
            Success = TempData["Success"] as string,
            Error = TempData["Error"] as string
        });
    }

    [HttpPost("/staff/settings"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(IFormCollection form, CancellationToken ct)
    {
        var all = await _settings.GetAllAsync(ct);
        var changed = new List<string>();

        foreach (var setting in all.Where(s => s.IsEditable))
        {
            if (!form.TryGetValue($"v_{setting.Key}", out var raw)) continue;

            var value = raw.ToString().Trim();

            // Type validation before persisting.
            var valid = setting.DataType switch
            {
                "int" => int.TryParse(value, out _),
                "decimal" => decimal.TryParse(value, System.Globalization.NumberStyles.Number,
                    System.Globalization.CultureInfo.InvariantCulture, out _),
                "bool" => bool.TryParse(value, out _),
                _ => true
            };

            if (!valid)
            {
                TempData["Error"] = $"“{setting.Key}” expects a {setting.DataType} value.";
                return RedirectToAction(nameof(Index));
            }

            if (setting.Value != value)
            {
                await _settings.SetAsync(setting.Key, value, _current.UserId, ct);
                changed.Add(setting.Key);
            }
        }

        if (changed.Count > 0)
        {
            await _audit.LogAsync(AuditAction.Update, "Setting", null, null,
                new { Changed = changed }, "Configuration updated", ct: ct);
            TempData["Success"] = $"{changed.Count} setting(s) updated.";
        }
        else
        {
            TempData["Success"] = "No changes to save.";
        }

        return RedirectToAction(nameof(Index));
    }

    // ---------------- Notification templates ----------------
    [HttpGet("/staff/notifications")]
    public async Task<IActionResult> Notifications(string? status, CancellationToken ct)
    {
        var query = _db.NotificationLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<NotificationStatus>(status, true, out var st))
            query = query.Where(n => n.Status == st);

        return View(new NotificationLogViewModel
        {
            Logs = await query.OrderByDescending(n => n.CreatedUtc).Take(200).ToListAsync(ct),
            Templates = await _db.NotificationTemplates.AsNoTracking()
                .OrderBy(t => t.Event).ThenBy(t => t.Channel).ToListAsync(ct),
            Status = status,
            FailedCount = await _db.NotificationLogs.CountAsync(n => n.Status == NotificationStatus.Abandoned, ct)
        });
    }

    [HttpGet("/staff/notifications/templates/{id:int}")]
    public async Task<IActionResult> EditTemplate(int id, CancellationToken ct)
    {
        var t = await _db.NotificationTemplates.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null) return NotFound();
        return View(new TemplateEditViewModel { Template = t, IsNew = false });
    }

    [HttpPost("/staff/notifications/templates/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> EditTemplate(int id, TemplateEditViewModel input, CancellationToken ct)
    {
        var t = await _db.NotificationTemplates.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (t is null) return NotFound();

        t.Subject = input.Template.Subject;
        t.BodyHtml = input.Template.BodyHtml;
        t.BodyText = input.Template.BodyText;
        t.IsActive = input.Template.IsActive;
        t.UpdatedUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(AuditAction.Update, "NotificationTemplate", id.ToString(),
            null, new { t.Subject, t.IsActive }, ct: ct);

        TempData["Success"] = "Template saved.";
        return RedirectToAction(nameof(Notifications));
    }

    [HttpPost("/staff/notifications/{id:long}/retry"), ValidateAntiForgeryToken]
    public async Task<IActionResult> RetryNotification(long id, CancellationToken ct)
    {
        var log = await _db.NotificationLogs.FirstOrDefaultAsync(n => n.Id == id, ct);
        if (log is null) return NotFound();

        log.Status = NotificationStatus.Queued;
        log.Attempts = 0;
        log.NextAttemptUtc = DateTime.UtcNow;
        log.LastError = null;
        await _db.SaveChangesAsync(ct);

        TempData["Success"] = "Message re-queued for delivery.";
        return RedirectToAction(nameof(Notifications));
    }

    // ---------------- Refunds ----------------
    [HttpGet("/staff/refunds")]
    public async Task<IActionResult> Refunds(string? status, CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);
        var query = _db.Refunds.AsNoTracking().Include(r => r.Reservation).AsQueryable();

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<RefundStatus>(status, true, out var st))
            query = query.Where(r => r.Status == st);

        return View(new RefundListViewModel
        {
            Settings = settings,
            Refunds = await query.OrderByDescending(r => r.CreatedUtc).Take(200).ToListAsync(ct),
            Status = status,
            PendingTotal = await _db.Refunds.AsNoTracking()
                .Where(r => r.Status == RefundStatus.Pending)
                .SumAsync(r => r.Amount, ct)
        });
    }

    [HttpPost("/staff/refunds/{id:int}/process"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ProcessRefund(int id, IPaymentService payments, CancellationToken ct)
    {
        if (!_current.IsManager && !_current.IsAdmin)
        {
            TempData["Error"] = "Only a Manager or Administrator can process refunds.";
            return RedirectToAction(nameof(Refunds));
        }

        var result = await payments.ProcessRefundAsync(id, _current.UserId, ct);
        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? "Refund processed and the guest notified."
            : result.Error;

        return RedirectToAction(nameof(Refunds));
    }

    // ---------------- Audit log ----------------
    [HttpGet("/staff/audit")]
    public async Task<IActionResult> Audit(string? q, string? entity, DateOnly? from, DateOnly? to,
        int page = 1, CancellationToken ct = default)
    {
        const int pageSize = 50;
        var query = _db.AuditLogs.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(a => a.UserName.Contains(term) || a.EntityId!.Contains(term)
                                     || a.Reason!.Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(entity)) query = query.Where(a => a.Entity == entity);
        if (from.HasValue) query = query.Where(a => a.TimestampUtc >= from.Value.ToDateTime(TimeOnly.MinValue));
        if (to.HasValue) query = query.Where(a => a.TimestampUtc < to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue));

        var total = await query.CountAsync(ct);
        if (page < 1) page = 1;

        return View(new AuditLogViewModel
        {
            Logs = await query.OrderByDescending(a => a.TimestampUtc)
                .Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct),
            Query = q,
            Entity = entity,
            From = from,
            To = to,
            Page = page,
            PageSize = pageSize,
            TotalCount = total
        });
    }

    // ---------------- Background jobs ----------------
    [HttpGet("/staff/jobs")]
    public async Task<IActionResult> Jobs(CancellationToken ct)
    {
        ViewBag.Settings = await _settings.GetAsync(ct);
        return View(await _db.BackgroundJobRuns.AsNoTracking()
            .OrderByDescending(j => j.StartedUtc).Take(100).ToListAsync(ct));
    }
}
