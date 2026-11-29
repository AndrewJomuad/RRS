using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RRS.Domain;
using RRS.Infrastructure.Data;
using RRS.Infrastructure.Services;
using RRS.Web.Models;

namespace RRS.Web.Controllers;

[Authorize(Policy = Policies.StaffOnly)]
public class DashboardController : Controller
{
    private readonly AppDbContext _db;
    private readonly ISettingsService _settings;
    private readonly IReportService _reports;

    public DashboardController(AppDbContext db, ISettingsService settings, IReportService reports)
    {
        _db = db;
        _settings = settings;
        _reports = reports;
    }

    [HttpGet("/staff")]
    [HttpGet("/staff/dashboard")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var stats = await _reports.DashboardAsync(ct);

        var arrivals = await _db.Reservations.AsNoTracking()
            .Include(r => r.RoomType)
            .Where(r => r.CheckInDate == today
                        && (r.Status == ReservationStatus.Confirmed || r.Status == ReservationStatus.PendingPayment))
            .OrderBy(r => r.GuestLastName)
            .ToListAsync(ct);

        var departures = await _db.Reservations.AsNoTracking()
            .Include(r => r.RoomType)
            .Include(r => r.AssignedRoom)
            .Where(r => r.CheckOutDate == today && r.Status == ReservationStatus.CheckedIn)
            .OrderBy(r => r.GuestLastName)
            .ToListAsync(ct);

        var activity = await _db.AuditLogs.AsNoTracking()
            .OrderByDescending(a => a.TimestampUtc).Take(12).ToListAsync(ct);

        // Chart series — real aggregates, not placeholders.
        // SQL Server aggregates decimal columns server-side, so this stays a single query.
        var revenueByDay = await _db.Reservations.AsNoTracking()
            .Where(r => r.CreatedUtc >= DateTime.UtcNow.AddDays(-13)
                        && r.Status != ReservationStatus.Cancelled
                        && r.Status != ReservationStatus.NoShow)
            .GroupBy(r => r.CreatedUtc.Date)
            .Select(g => new { Day = g.Key, Revenue = g.Sum(x => x.TotalAmount) })
            .ToListAsync(ct);

        var trend = Enumerable.Range(0, 14)
            .Select(i => DateTime.UtcNow.Date.AddDays(-13 + i))
            .Select(d => new
            {
                label = d.ToString("d MMM"),
                count = stats.DailyReservations.FirstOrDefault(x => x.Date == DateOnly.FromDateTime(d)).Count,
                revenue = revenueByDay.FirstOrDefault(x => x.Day == d)?.Revenue ?? 0m
            })
            .ToList();

        ViewData["Trend"] = trend;
        ViewData["Sources"] = stats.BookingSources
            .Select(s => new { label = s.Source, count = s.Count })
            .ToList();

        return View("Index", new StaffDashboardViewModel
        {
            Settings = settings,
            Stats = stats,
            Arrivals = arrivals,
            Departures = departures,
            RecentActivity = activity
        });
    }

    /// <summary>Live counters for the dashboard (polled every 20 seconds).</summary>
    [HttpGet("/staff/dashboard/live")]
    public async Task<IActionResult> Live(CancellationToken ct)
    {
        var stats = await _reports.DashboardAsync(ct);
        return Ok(new
        {
            arrivals = stats.ArrivalsToday,
            departures = stats.DeparturesToday,
            occupied = stats.OccupiedRooms,
            available = stats.AvailableRooms,
            dirty = stats.DirtyRooms,
            outOfService = stats.OutOfServiceRooms,
            occupancy = stats.OccupancyPercent,
            revenueToday = stats.RevenueToday,
            pendingPayments = stats.PendingPayments,
            pendingRefunds = stats.PendingRefunds,
            generatedUtc = DateTime.UtcNow
        });
    }
}
