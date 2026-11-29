using Microsoft.EntityFrameworkCore;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;

namespace RRS.Infrastructure.Services;

public sealed record OccupancyRow(DateOnly Date, int TotalRooms, int Occupied, int Available, int OutOfService,
    decimal OccupancyPercent, decimal Adr, decimal Revenue);

public sealed record RevenueRow(DateOnly Date, decimal RoomRevenue, decimal Taxes, decimal ServiceCharges,
    decimal Total, decimal Collected, decimal Refunds, decimal NetCollected);

public sealed record CancellationRow(string ConfirmationNumber, string GuestName, string RoomType,
    DateOnly CheckIn, DateTime CancelledUtc, int LeadDays, string? Reason, decimal Fee, decimal Refund,
    BookingSource Source);

public sealed record SourceRow(BookingSource Source, int Count, decimal Revenue, decimal SharePercent);

public sealed record IntegrityViolation(int RoomId, string RoomNumber, DateOnly Night, int ReservationCount,
    string ConfirmationNumbers);

public sealed record ReconciliationRow(string PaymentReference, string ConfirmationNumber, PaymentMethod Method,
    decimal Amount, PaymentStatus Status, DateTime CreatedUtc, string? GatewayReference, bool Matched);

public sealed record ReportFilter(DateOnly From, DateOnly To, int? RoomTypeId = null);

public interface IReportService
{
    Task<IReadOnlyList<OccupancyRow>> OccupancyAsync(ReportFilter f, CancellationToken ct = default);
    Task<IReadOnlyList<RevenueRow>> RevenueAsync(ReportFilter f, CancellationToken ct = default);
    Task<IReadOnlyList<CancellationRow>> CancellationsAsync(ReportFilter f, CancellationToken ct = default);
    Task<IReadOnlyList<SourceRow>> SourcesAsync(ReportFilter f, CancellationToken ct = default);
    Task<IReadOnlyList<IntegrityViolation>> IntegrityAsync(ReportFilter f, CancellationToken ct = default);
    Task<IReadOnlyList<ReconciliationRow>> ReconciliationAsync(ReportFilter f, CancellationToken ct = default);
    Task<DashboardStats> DashboardAsync(CancellationToken ct = default);
}

public sealed record DashboardStats(
    int TotalReservations, int ArrivalsToday, int DeparturesToday, int OccupiedRooms,
    int AvailableRooms, int DirtyRooms, int OutOfServiceRooms, int TotalRooms,
    decimal OccupancyPercent, decimal RevenueToday, decimal RevenueMonth,
    decimal PendingPayments, decimal PendingRefunds,
    IReadOnlyList<Reservation> RecentReservations,
    IReadOnlyList<(DateOnly Date, int Count)> DailyReservations,
    IReadOnlyList<(string Month, decimal Revenue)> MonthlyRevenue,
    IReadOnlyList<(string Source, int Count)> BookingSources,
    IReadOnlyList<(string Method, decimal Amount)> PaymentMethods);

public class ReportService : IReportService
{
    private readonly AppDbContext _db;

    public ReportService(AppDbContext db) => _db = db;

    private IQueryable<Reservation> Scoped(ReportFilter f)
    {
        var q = _db.Reservations.AsNoTracking()
            .Where(r => r.CheckInDate < f.To.AddDays(1) && r.CheckOutDate > f.From);
        if (f.RoomTypeId.HasValue) q = q.Where(r => r.RoomTypeId == f.RoomTypeId.Value);
        return q;
    }

    public async Task<IReadOnlyList<OccupancyRow>> OccupancyAsync(ReportFilter f, CancellationToken ct = default)
    {
        var totalRooms = await _db.Rooms.CountAsync(r => r.IsActive, ct);
        var outOfService = await _db.Rooms.CountAsync(r => r.IsActive && r.Status == RoomStatus.OutOfService, ct);

        var reservations = await Scoped(f)
            .Where(r => r.Status == ReservationStatus.Confirmed
                     || r.Status == ReservationStatus.CheckedIn
                     || r.Status == ReservationStatus.CheckedOut)
            .Select(r => new { r.CheckInDate, r.CheckOutDate, r.TotalAmount, r.Nights })
            .ToListAsync(ct);

        var rows = new List<OccupancyRow>();
        for (var d = f.From; d <= f.To; d = d.AddDays(1))
        {
            var occupied = reservations.Count(r => r.CheckInDate <= d && r.CheckOutDate > d);
            var sellable = totalRooms - outOfService;
            var pct = sellable <= 0 ? 0 : Math.Round(occupied * 100m / sellable, 1);
            var revenue = reservations
                .Where(r => r.CheckInDate <= d && r.CheckOutDate > d)
                .Sum(r => r.Nights > 0 ? Math.Round(r.TotalAmount / r.Nights, 2) : 0);
            var adr = occupied == 0 ? 0 : Math.Round(revenue / occupied, 2);

            rows.Add(new OccupancyRow(d, totalRooms, occupied, Math.Max(0, sellable - occupied),
                outOfService, pct, adr, revenue));
        }
        return rows;
    }

    public async Task<IReadOnlyList<RevenueRow>> RevenueAsync(ReportFilter f, CancellationToken ct = default)
    {
        var reservations = await Scoped(f)
            .Where(r => r.Status != ReservationStatus.Cancelled && r.Status != ReservationStatus.Held)
            .Select(r => new { r.CheckInDate, r.CheckOutDate, r.RoomSubtotal, r.TaxAmount, r.ServiceChargeAmount, r.TotalAmount, r.Nights })
            .ToListAsync(ct);

        var payments = await _db.Payments.AsNoTracking()
            .Where(p => p.Status == PaymentStatus.Paid && p.CreatedUtc >= f.From.ToDateTime(TimeOnly.MinValue)
                        && p.CreatedUtc < f.To.AddDays(1).ToDateTime(TimeOnly.MinValue))
            .Select(p => new { p.Amount, p.CreatedUtc })
            .ToListAsync(ct);

        var refunds = await _db.Refunds.AsNoTracking()
            .Where(r => r.Status == RefundStatus.Processed && r.ProcessedUtc >= f.From.ToDateTime(TimeOnly.MinValue)
                        && r.ProcessedUtc < f.To.AddDays(1).ToDateTime(TimeOnly.MinValue))
            .Select(r => new { r.Amount, r.ProcessedUtc })
            .ToListAsync(ct);

        var rows = new List<RevenueRow>();
        for (var d = f.From; d <= f.To; d = d.AddDays(1))
        {
            var active = reservations.Where(r => r.CheckInDate <= d && r.CheckOutDate > d).ToList();
            var roomRev = active.Sum(r => r.Nights > 0 ? Math.Round(r.RoomSubtotal / r.Nights, 2) : 0);
            var tax = active.Sum(r => r.Nights > 0 ? Math.Round(r.TaxAmount / r.Nights, 2) : 0);
            var svc = active.Sum(r => r.Nights > 0 ? Math.Round(r.ServiceChargeAmount / r.Nights, 2) : 0);
            var collected = payments.Where(p => DateOnly.FromDateTime(p.CreatedUtc) == d).Sum(p => p.Amount);
            var refunded = refunds.Where(r => r.ProcessedUtc.HasValue && DateOnly.FromDateTime(r.ProcessedUtc.Value) == d)
                .Sum(r => r.Amount);

            rows.Add(new RevenueRow(d, Math.Round(roomRev, 2), Math.Round(tax, 2), Math.Round(svc, 2),
                Math.Round(roomRev + tax + svc, 2), Math.Round(collected, 2), Math.Round(refunded, 2),
                Math.Round(collected - refunded, 2)));
        }
        return rows;
    }

    public async Task<IReadOnlyList<CancellationRow>> CancellationsAsync(ReportFilter f, CancellationToken ct = default)
    {
        var data = await _db.Reservations.AsNoTracking()
            .Include(r => r.RoomType)
            .Where(r => r.Status == ReservationStatus.Cancelled
                        && r.CancelledUtc >= f.From.ToDateTime(TimeOnly.MinValue)
                        && r.CancelledUtc < f.To.AddDays(1).ToDateTime(TimeOnly.MinValue))
            .Where(r => !f.RoomTypeId.HasValue || r.RoomTypeId == f.RoomTypeId.Value)
            .OrderByDescending(r => r.CancelledUtc)
            .ToListAsync(ct);

        return data.Select(r => new CancellationRow(
            r.ConfirmationNumber,
            $"{r.GuestFirstName} {r.GuestLastName}".Trim(),
            r.RoomType?.Name ?? "",
            r.CheckInDate,
            r.CancelledUtc ?? DateTime.UtcNow,
            Math.Max(0, (r.CheckInDate.ToDateTime(TimeOnly.MinValue) - (r.CancelledUtc ?? DateTime.UtcNow)).Days),
            r.CancellationReason,
            r.CancellationFee,
            Math.Max(0, r.AmountPaid - r.CancellationFee),
            r.BookingSource)).ToList();
    }

    public async Task<IReadOnlyList<SourceRow>> SourcesAsync(ReportFilter f, CancellationToken ct = default)
    {
        // SQL Server aggregates decimal columns server-side, so this is one round trip.
        var data = await Scoped(f)
            .Where(r => r.Status != ReservationStatus.Held)
            .GroupBy(r => r.BookingSource)
            .Select(g => new { Source = g.Key, Count = g.Count(), Revenue = g.Sum(x => x.TotalAmount) })
            .ToListAsync(ct);

        var total = data.Sum(d => d.Count);
        return data.OrderByDescending(d => d.Count)
            .Select(d => new SourceRow(d.Source, d.Count, Math.Round(d.Revenue, 2),
                total == 0 ? 0 : Math.Round(d.Count * 100m / total, 1)))
            .ToList();
    }

    /// <summary>
    /// Detects any room/night carrying more than one active reservation. A healthy system
    /// returns an empty list.
    /// </summary>
    public async Task<IReadOnlyList<IntegrityViolation>> IntegrityAsync(ReportFilter f, CancellationToken ct = default)
    {
        var active = await _db.Reservations.AsNoTracking()
            .Where(r => (r.Status == ReservationStatus.Confirmed || r.Status == ReservationStatus.CheckedIn)
                        && r.AssignedRoomId != null
                        && r.CheckInDate < f.To.AddDays(1) && r.CheckOutDate > f.From)
            .Select(r => new { r.AssignedRoomId, r.CheckInDate, r.CheckOutDate, r.ConfirmationNumber })
            .ToListAsync(ct);

        var rooms = await _db.Rooms.AsNoTracking().ToDictionaryAsync(r => r.Id, r => r.RoomNumber, ct);

        var violations = new List<IntegrityViolation>();
        for (var d = f.From; d <= f.To; d = d.AddDays(1))
        {
            foreach (var group in active.Where(r => r.CheckInDate <= d && r.CheckOutDate > d)
                         .GroupBy(r => r.AssignedRoomId!.Value))
            {
                if (group.Count() > 1)
                {
                    violations.Add(new IntegrityViolation(group.Key,
                        rooms.TryGetValue(group.Key, out var num) ? num : group.Key.ToString(),
                        d, group.Count(), string.Join(", ", group.Select(g => g.ConfirmationNumber))));
                }
            }
        }
        return violations;
    }

    public async Task<IReadOnlyList<ReconciliationRow>> ReconciliationAsync(ReportFilter f, CancellationToken ct = default)
    {
        var payments = await _db.Payments.AsNoTracking()
            .Include(p => p.Reservation)
            .Where(p => p.CreatedUtc >= f.From.ToDateTime(TimeOnly.MinValue)
                        && p.CreatedUtc < f.To.AddDays(1).ToDateTime(TimeOnly.MinValue))
            .OrderBy(p => p.CreatedUtc)
            .ToListAsync(ct);

        return payments.Select(p => new ReconciliationRow(
            p.PaymentReference,
            p.Reservation?.ConfirmationNumber ?? "",
            p.Method,
            p.Amount,
            p.Status,
            p.CreatedUtc,
            p.GatewayReference,
            p.Status == PaymentStatus.Paid && !string.IsNullOrEmpty(p.GatewayReference))).ToList();
    }

    public async Task<DashboardStats> DashboardAsync(CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var monthStart = new DateOnly(today.Year, today.Month, 1);

        var totalRooms = await _db.Rooms.CountAsync(r => r.IsActive, ct);
        var occupied = await _db.Rooms.CountAsync(r => r.IsActive && r.Status == RoomStatus.Occupied, ct);
        var dirty = await _db.Rooms.CountAsync(r => r.IsActive && r.Status == RoomStatus.Dirty, ct);
        var oos = await _db.Rooms.CountAsync(r => r.IsActive && r.Status == RoomStatus.OutOfService, ct);

        var arrivals = await _db.Reservations.CountAsync(r => r.CheckInDate == today
            && (r.Status == ReservationStatus.Confirmed || r.Status == ReservationStatus.PendingPayment), ct);
        var departures = await _db.Reservations.CountAsync(r => r.CheckOutDate == today
            && r.Status == ReservationStatus.CheckedIn, ct);

        // Money aggregates run server-side on SQL Server (decimal SUM is fully supported).
        var todayStart = today.ToDateTime(TimeOnly.MinValue);
        var monthStartAt = monthStart.ToDateTime(TimeOnly.MinValue);

        var revenueToday = await _db.Payments.AsNoTracking()
            .Where(p => p.Status == PaymentStatus.Paid && p.CreatedUtc >= todayStart)
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

        var revenueMonth = await _db.Payments.AsNoTracking()
            .Where(p => p.Status == PaymentStatus.Paid && p.CreatedUtc >= monthStartAt)
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

        var pendingPayments = await _db.Reservations.AsNoTracking()
            .Where(r => r.Status == ReservationStatus.Confirmed || r.Status == ReservationStatus.CheckedIn)
            .SumAsync(r => (decimal?)(r.TotalAmount - r.AmountPaid), ct) ?? 0m;

        var pendingRefunds = await _db.Refunds.AsNoTracking()
            .Where(r => r.Status == RefundStatus.Pending)
            .SumAsync(r => (decimal?)r.Amount, ct) ?? 0m;

        var recent = await _db.Reservations.AsNoTracking()
            .Include(r => r.RoomType)
            .OrderByDescending(r => r.CreatedUtc).Take(8).ToListAsync(ct);

        var since = today.AddDays(-13);
        var sinceAt = since.ToDateTime(TimeOnly.MinValue);
        var dailyCounts = await _db.Reservations.AsNoTracking()
            .Where(r => r.CreatedUtc >= sinceAt)
            .GroupBy(r => r.CreatedUtc.Date)
            .Select(g => new { Day = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        var daily = Enumerable.Range(0, 14)
            .Select(i => since.AddDays(i))
            .Select(d => (d, dailyCounts.FirstOrDefault(x => x.Day == d.ToDateTime(TimeOnly.MinValue))?.Count ?? 0))
            .ToList();

        var sixMonthsAgo = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1).AddMonths(-5);
        var monthlyRaw = await _db.Payments.AsNoTracking()
            .Where(p => p.Status == PaymentStatus.Paid && p.CreatedUtc >= sixMonthsAgo)
            .GroupBy(p => new { p.CreatedUtc.Year, p.CreatedUtc.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Amount = g.Sum(x => x.Amount) })
            .ToListAsync(ct);
        var monthly = Enumerable.Range(0, 6)
            .Select(i => sixMonthsAgo.AddMonths(i))
            .Select(m => (m.ToString("MMM"),
                monthlyRaw.FirstOrDefault(x => x.Year == m.Year && x.Month == m.Month)?.Amount ?? 0m))
            .ToList();

        var sources = await _db.Reservations.AsNoTracking()
            .GroupBy(r => r.BookingSource)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var methods = await _db.Payments.AsNoTracking()
            .Where(p => p.Status == PaymentStatus.Paid)
            .GroupBy(p => p.Method)
            .Select(g => new { Key = g.Key, Amount = g.Sum(x => x.Amount) })
            .ToListAsync(ct);

        return new DashboardStats(
            await _db.Reservations.CountAsync(ct), arrivals, departures, occupied,
            Math.Max(0, totalRooms - occupied - oos), dirty, oos, totalRooms,
            totalRooms == 0 ? 0 : Math.Round(occupied * 100m / totalRooms, 1),
            Math.Round(revenueToday, 2), Math.Round(revenueMonth, 2),
            Math.Round(pendingPayments, 2), Math.Round(pendingRefunds, 2),
            recent, daily,
            monthly,
            sources.Select(s => (s.Key.ToString(), s.Count)).ToList(),
            methods.Select(m => (m.Key.ToString(), Math.Round(m.Amount, 2))).ToList());
    }
}
