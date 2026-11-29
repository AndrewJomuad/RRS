using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RRS.Domain;
using RRS.Infrastructure.Data;
using RRS.Infrastructure.Services;
using RRS.Web.Models;
using RRS.Web.Services;

namespace RRS.Web.Controllers;

[Authorize(Policy = Policies.ManagerOrAdmin)]
public class ReportsController : Controller
{
    private readonly AppDbContext _db;
    private readonly ISettingsService _settings;
    private readonly IReportService _reports;
    private readonly IExportService _export;
    private readonly IAuditService _audit;
    private readonly CurrentUserService _current;

    public ReportsController(AppDbContext db, ISettingsService settings, IReportService reports,
        IExportService export, IAuditService audit, CurrentUserService current)
    {
        _db = db;
        _settings = settings;
        _reports = reports;
        _export = export;
        _audit = audit;
        _current = current;
    }

    private static readonly Dictionary<string, (string Title, string Description)> Catalogue = new()
    {
        ["occupancy"] = ("Daily Occupancy Report", "Rooms sold against sellable inventory, with ADR and nightly revenue."),
        ["revenue"] = ("Daily Revenue Report", "Room revenue, taxes, service charges, collections and refunds by day."),
        ["cancellations"] = ("Cancellation Report", "Cancellations with lead time, reason, fees charged and refunds."),
        ["sources"] = ("Reservation Source Report", "Booking volume and revenue split by Web, Mobile, Agent and Walk-in."),
        ["integrity"] = ("Daily Reservation Integrity Report", "Detects any room/night carrying more than one active reservation."),
        ["reconciliation"] = ("Payment Reconciliation Report", "Every payment in the period with its gateway reference and match status.")
    };

    [HttpGet("/staff/reports")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewBag.Settings = await _settings.GetAsync(ct);
        ViewBag.Catalogue = Catalogue;
        return View();
    }

    [HttpGet("/staff/reports/{key}")]
    public async Task<IActionResult> View(string key, DateOnly? from, DateOnly? to, int? roomTypeId, CancellationToken ct)
    {
        if (!Catalogue.TryGetValue(key, out var meta)) return NotFound();

        var settings = await _settings.GetAsync(ct);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var f = new ReportFilter(from ?? today.AddDays(-13), to ?? today, roomTypeId);

        if (f.To < f.From) f = f with { From = f.To };

        var vm = new ReportViewModel
        {
            Settings = settings,
            ReportKey = key,
            Title = meta.Title,
            Description = meta.Description,
            From = f.From,
            To = f.To,
            RoomTypeId = roomTypeId,
            RoomTypes = await _db.RoomTypes.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.SortOrder).ToListAsync(ct)
        };

        switch (key)
        {
            case "occupancy":
            {
                var rows = await _reports.OccupancyAsync(f, ct);
                vm.Headers = new[] { "Date", "Total rooms", "Occupied", "Available", "Out of service", "Occupancy %", "ADR", "Room revenue" };
                vm.Rows = rows.Select(r => (IReadOnlyList<string>)new[]
                {
                    r.Date.ToString("yyyy-MM-dd"), r.TotalRooms.ToString(), r.Occupied.ToString(),
                    r.Available.ToString(), r.OutOfService.ToString(), r.OccupancyPercent.ToString("0.0"),
                    r.Adr.ToString("0.00"), r.Revenue.ToString("0.00")
                }).ToList();
                var avgOcc = rows.Count == 0 ? 0 : Math.Round(rows.Average(r => r.OccupancyPercent), 1);
                var avgAdr = rows.Count == 0 ? 0 : Math.Round(rows.Average(r => r.Adr), 2);
                vm.Summary = new[]
                {
                    ("Average occupancy", $"{avgOcc:0.0}%"),
                    ("Average daily rate", avgAdr.ToString("N2")),
                    ("Room revenue", rows.Sum(r => r.Revenue).ToString("N2")),
                    ("Nights reported", rows.Count.ToString())
                };
                vm.ChartLabel = "Occupancy %";
                vm.ChartData = rows.Select(r => (r.Date.ToString("dd MMM"), r.OccupancyPercent)).ToList();
                break;
            }
            case "revenue":
            {
                var rows = await _reports.RevenueAsync(f, ct);
                vm.Headers = new[] { "Date", "Room revenue", "Taxes", "Service charges", "Total", "Collected", "Refunds", "Net collected" };
                vm.Rows = rows.Select(r => (IReadOnlyList<string>)new[]
                {
                    r.Date.ToString("yyyy-MM-dd"), r.RoomRevenue.ToString("0.00"), r.Taxes.ToString("0.00"),
                    r.ServiceCharges.ToString("0.00"), r.Total.ToString("0.00"), r.Collected.ToString("0.00"),
                    r.Refunds.ToString("0.00"), r.NetCollected.ToString("0.00")
                }).ToList();
                vm.Summary = new[]
                {
                    ("Room revenue", rows.Sum(r => r.RoomRevenue).ToString("N2")),
                    ("Taxes", rows.Sum(r => r.Taxes).ToString("N2")),
                    ("Collected", rows.Sum(r => r.Collected).ToString("N2")),
                    ("Net collected", rows.Sum(r => r.NetCollected).ToString("N2"))
                };
                vm.ChartLabel = "Net collected";
                vm.ChartData = rows.Select(r => (r.Date.ToString("dd MMM"), r.NetCollected)).ToList();
                break;
            }
            case "cancellations":
            {
                var rows = await _reports.CancellationsAsync(f, ct);
                vm.Headers = new[] { "Confirmation", "Guest", "Room type", "Check-in", "Cancelled (UTC)", "Lead days", "Reason", "Fee", "Refund", "Source" };
                vm.Rows = rows.Select(r => (IReadOnlyList<string>)new[]
                {
                    r.ConfirmationNumber, r.GuestName, r.RoomType, r.CheckIn.ToString("yyyy-MM-dd"),
                    r.CancelledUtc.ToString("yyyy-MM-dd HH:mm"), r.LeadDays.ToString(), r.Reason ?? "",
                    r.Fee.ToString("0.00"), r.Refund.ToString("0.00"), r.Source.ToString()
                }).ToList();
                vm.Summary = new[]
                {
                    ("Cancellations", rows.Count.ToString()),
                    ("Fees charged", rows.Sum(r => r.Fee).ToString("N2")),
                    ("Refunds", rows.Sum(r => r.Refund).ToString("N2")),
                    ("Average lead time", rows.Count == 0 ? "0" : $"{rows.Average(r => r.LeadDays):0.0} days")
                };
                vm.ChartLabel = "Cancellations per day";
                vm.ChartData = rows.GroupBy(r => DateOnly.FromDateTime(r.CancelledUtc))
                    .OrderBy(g => g.Key)
                    .Select(g => (g.Key.ToString("dd MMM"), (decimal)g.Count())).ToList();
                break;
            }
            case "sources":
            {
                var rows = await _reports.SourcesAsync(f, ct);
                vm.Headers = new[] { "Source", "Reservations", "Revenue", "Share %" };
                vm.Rows = rows.Select(r => (IReadOnlyList<string>)new[]
                {
                    r.Source.ToString(), r.Count.ToString(), r.Revenue.ToString("0.00"), r.SharePercent.ToString("0.0")
                }).ToList();
                vm.Summary = new[]
                {
                    ("Reservations", rows.Sum(r => r.Count).ToString()),
                    ("Revenue", rows.Sum(r => r.Revenue).ToString("N2")),
                    ("Channels", rows.Count.ToString()),
                    ("Top channel", rows.OrderByDescending(r => r.Count).FirstOrDefault()?.Source.ToString() ?? "—")
                };
                vm.ChartLabel = "Reservations by source";
                vm.ChartData = rows.Select(r => (r.Source.ToString(), (decimal)r.Count)).ToList();
                break;
            }
            case "integrity":
            {
                var rows = await _reports.IntegrityAsync(f, ct);
                vm.Headers = new[] { "Room", "Night", "Active reservations", "Confirmation numbers" };
                vm.Rows = rows.Select(r => (IReadOnlyList<string>)new[]
                {
                    r.RoomNumber, r.Night.ToString("yyyy-MM-dd"), r.ReservationCount.ToString(), r.ConfirmationNumbers
                }).ToList();
                vm.HasViolations = rows.Count > 0;
                vm.Summary = new[]
                {
                    ("Violations", rows.Count.ToString()),
                    ("Status", rows.Count == 0 ? "Healthy" : "Action required"),
                    ("Nights checked", (f.To.DayNumber - f.From.DayNumber + 1).ToString()),
                    ("Rooms", (await _db.Rooms.CountAsync(r => r.IsActive, ct)).ToString())
                };
                break;
            }
            case "reconciliation":
            {
                var rows = await _reports.ReconciliationAsync(f, ct);
                vm.Headers = new[] { "Payment reference", "Confirmation", "Method", "Amount", "Status", "Created (UTC)", "Gateway reference", "Matched" };
                vm.Rows = rows.Select(r => (IReadOnlyList<string>)new[]
                {
                    r.PaymentReference, r.ConfirmationNumber, r.Method.ToString(), r.Amount.ToString("0.00"),
                    r.Status.ToString(), r.CreatedUtc.ToString("yyyy-MM-dd HH:mm"), r.GatewayReference ?? "",
                    r.Matched ? "Yes" : "No"
                }).ToList();
                var paid = rows.Where(r => r.Status == PaymentStatus.Paid).ToList();
                vm.Summary = new[]
                {
                    ("Transactions", rows.Count.ToString()),
                    ("Paid total", paid.Sum(r => r.Amount).ToString("N2")),
                    ("Unmatched", rows.Count(r => !r.Matched).ToString()),
                    ("Failed", rows.Count(r => r.Status == PaymentStatus.Failed).ToString())
                };
                vm.ChartLabel = "Collected by method";
                vm.ChartData = paid.GroupBy(r => r.Method.ToString())
                    .Select(g => (g.Key, g.Sum(x => x.Amount))).ToList();
                break;
            }
        }

        return View(vm);
    }

    /// <summary>
    /// Exports exactly the filtered rows shown on screen — same service, same filter.
    /// </summary>
    [HttpGet("/staff/reports/{key}/export")]
    public async Task<IActionResult> Export(string key, DateOnly? from, DateOnly? to, int? roomTypeId,
        string format = "csv", CancellationToken ct = default)
    {
        var view = await View(key, from, to, roomTypeId, ct) as ViewResult;
        if (view?.Model is not ReportViewModel vm) return NotFound();

        var stamp = DateTime.UtcNow.ToString("yyyyMMdd");
        var subtitle = $"{vm.From:dd MMM yyyy} – {vm.To:dd MMM yyyy} · {vm.Rows.Count} row(s)";

        await _audit.LogAsync(AuditAction.Export, "Report", key, null,
            new { vm.From, vm.To, Format = format, Rows = vm.Rows.Count }, ct: ct);

        if (format.Equals("pdf", StringComparison.OrdinalIgnoreCase))
        {
            var pdf = _export.ReportPdf(vm.Title, subtitle, vm.Headers, vm.Rows, vm.Summary);
            return File(pdf, "application/pdf", $"{key}-{stamp}.pdf");
        }

        if (format.Equals("xlsx", StringComparison.OrdinalIgnoreCase))
        {
            var xlsx = _export.ReportExcel(vm.Title, vm.Headers, vm.Rows);
            return File(xlsx, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"{key}-{stamp}.xlsx");
        }

        var csv = _export.Csv(vm.Headers, vm.Rows);
        return File(csv, "text/csv", $"{key}-{stamp}.csv");
    }
}
