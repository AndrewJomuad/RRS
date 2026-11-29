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

[Authorize(Policy = Policies.AgentOrAbove)]
public class ReservationsController : Controller
{
    private readonly AppDbContext _db;
    private readonly ISettingsService _settings;
    private readonly IReservationService _reservations;
    private readonly IExportService _export;
    private readonly IPaymentService _payments;
    private readonly CurrentUserService _current;

    public ReservationsController(AppDbContext db, ISettingsService settings, IReservationService reservations,
        IExportService export, IPaymentService payments, CurrentUserService current)
    {
        _db = db;
        _settings = settings;
        _reservations = reservations;
        _export = export;
        _payments = payments;
        _current = current;
    }

    /// <summary>SCR-06 Reservation Management.</summary>
    [HttpGet("/staff/reservations")]
    public async Task<IActionResult> Index(string? q, string? status, string? paymentStatus,
        DateOnly? from, DateOnly? to, int page = 1, CancellationToken ct = default)
    {
        var settings = await _settings.GetAsync(ct);
        const int pageSize = 20;

        var query = _db.Reservations.AsNoTracking()
            .Include(r => r.RoomType)
            .Include(r => r.AssignedRoom)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(r => r.ConfirmationNumber.Contains(term)
                                     || r.GuestLastName.Contains(term)
                                     || r.GuestFirstName.Contains(term)
                                     || r.GuestEmail.Contains(term)
                                     || r.GuestPhone.Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<ReservationStatus>(status, true, out var st))
            query = query.Where(r => r.Status == st);

        if (!string.IsNullOrWhiteSpace(paymentStatus) && Enum.TryParse<PaymentStatus>(paymentStatus, true, out var ps))
            query = query.Where(r => r.PaymentStatus == ps);

        if (from.HasValue) query = query.Where(r => r.CheckInDate >= from.Value);
        if (to.HasValue) query = query.Where(r => r.CheckOutDate <= to.Value);

        var total = await query.CountAsync(ct);
        if (page < 1) page = 1;

        var list = await query
            .OrderByDescending(r => r.CreatedUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        return View(new ReservationListViewModel
        {
            Settings = settings,
            Reservations = list,
            Query = q,
            Status = status,
            PaymentStatus = paymentStatus,
            From = from,
            To = to,
            Page = page,
            PageSize = pageSize,
            TotalCount = total
        });
    }

    [HttpGet("/staff/reservations/{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);
        var reservation = await _reservations.GetAsync(id, ct);
        if (reservation is null) return NotFound();

        var quote = await _reservations.QuoteCancellationAsync(id, ct);

        return View(new ReservationDetailViewModel
        {
            Settings = settings,
            Reservation = reservation,
            CancellationQuote = quote.Data,
            CanModify = reservation.Status is ReservationStatus.Confirmed or ReservationStatus.PendingPayment,
            CanCancel = reservation.Status is ReservationStatus.Confirmed or ReservationStatus.PendingPayment
                        or ReservationStatus.Held,
            IsStaffView = true,
            Success = TempData["Success"] as string,
            Error = TempData["Error"] as string
        });
    }

    [HttpPost("/staff/reservations/{id:int}/modify"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Modify(int id, ModifyDatesInput input, CancellationToken ct)
    {
        var result = await _reservations.ModifyDatesAsync(id, input.CheckIn, input.CheckOut,
            input.Reason, _current.UserId, isStaff: true, ct);

        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? "Dates updated and the guest has been notified."
            : result.Error;

        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost("/staff/reservations/{id:int}/cancel"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id, CancelInput input, CancellationToken ct)
    {
        if (input.WaiveFee && !_current.IsManager && !_current.IsAdmin)
        {
            TempData["Error"] = "Only a Manager or Administrator can waive a cancellation fee.";
            return RedirectToAction(nameof(Details), new { id });
        }

        if (input.WaiveFee && string.IsNullOrWhiteSpace(input.OverrideReason))
        {
            TempData["Error"] = "A reason is required when waiving a fee.";
            return RedirectToAction(nameof(Details), new { id });
        }

        var result = await _reservations.CancelAsync(id, input.Reason, _current.UserId,
            isStaff: true, input.WaiveFee, input.OverrideReason, ct);

        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? "Reservation cancelled and the guest has been notified."
            : result.Error;

        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// Record a payment taken at the property (cash, card or e-wallet at the desk).
    /// The amount is validated server-side against the outstanding balance.
    /// </summary>
    [HttpGet("/staff/reservations/{id:int}/payment")]
    public async Task<IActionResult> RecordPayment(int id, CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);
        var reservation = await _db.Reservations
            .Include(r => r.RoomType)
            .FirstOrDefaultAsync(r => r.Id == id, ct);

        if (reservation is null) return NotFound();

        if (reservation.OutstandingBalance <= 0)
        {
            TempData["Success"] = "This reservation has no outstanding balance.";
            return RedirectToAction(nameof(Details), new { id });
        }

        return View(new ReservationDetailViewModel
        {
            Settings = settings,
            Reservation = reservation,
            IsStaffView = true,
            Error = TempData["Error"] as string
        });
    }

    /// <summary>Records the payment and recalculates the reservation's payment status.</summary>
    [HttpPost("/staff/reservations/{id:int}/payment"), ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordPayment(int id, decimal amount, PaymentMethod method,
        string? notes, CancellationToken ct)
    {
        var result = await _payments.RecordAtPropertyPaymentAsync(id, method, amount, _current.UserId, notes, ct);

        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? $"Payment of {amount:N2} recorded."
            : result.Error;

        return result.Success
            ? RedirectToAction(nameof(Details), new { id })
            : RedirectToAction(nameof(RecordPayment), new { id });
    }

    [HttpPost("/staff/reservations/{id:int}/noshow"), ValidateAntiForgeryToken]
    public async Task<IActionResult> NoShow(int id, CancellationToken ct)
    {
        var result = await _reservations.MarkNoShowAsync(id, _current.UserId, ct);
        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? "Reservation marked as a no-show."
            : result.Error;
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpGet("/staff/reservations/export")]
    public async Task<IActionResult> Export(string? q, string? status, DateOnly? from, DateOnly? to,
        string format = "csv", CancellationToken ct = default)
    {
        var query = _db.Reservations.AsNoTracking().Include(r => r.RoomType).AsQueryable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(r => r.ConfirmationNumber.Contains(term)
                                     || r.GuestLastName.Contains(term) || r.GuestEmail.Contains(term));
        }
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<ReservationStatus>(status, true, out var st))
            query = query.Where(r => r.Status == st);
        if (from.HasValue) query = query.Where(r => r.CheckInDate >= from.Value);
        if (to.HasValue) query = query.Where(r => r.CheckOutDate <= to.Value);

        var list = await query.OrderByDescending(r => r.CreatedUtc).Take(5000).ToListAsync(ct);

        var headers = new[] { "Confirmation", "Guest", "Email", "Phone", "Room type", "Room",
            "Check-in", "Check-out", "Nights", "Adults", "Children", "Status", "Payment status",
            "Total", "Paid", "Balance", "Source", "Created (UTC)" };

        var rows = list.Select(r => (IReadOnlyList<string>)new[]
        {
            r.ConfirmationNumber,
            $"{r.GuestFirstName} {r.GuestLastName}".Trim(),
            r.GuestEmail,
            r.GuestPhone,
            r.RoomType?.Name ?? "",
            r.AssignedRoom?.RoomNumber ?? "",
            r.CheckInDate.ToString("yyyy-MM-dd"),
            r.CheckOutDate.ToString("yyyy-MM-dd"),
            r.Nights.ToString(),
            r.Adults.ToString(),
            r.Children.ToString(),
            r.Status.ToString(),
            r.PaymentStatus.ToString(),
            r.TotalAmount.ToString("0.00"),
            r.AmountPaid.ToString("0.00"),
            r.OutstandingBalance.ToString("0.00"),
            r.BookingSource.ToString(),
            r.CreatedUtc.ToString("yyyy-MM-dd HH:mm")
        }).ToList();

        var stamp = DateTime.UtcNow.ToString("yyyyMMdd");

        if (format.Equals("pdf", StringComparison.OrdinalIgnoreCase))
        {
            var pdf = _export.ReportPdf("Reservation list", $"{list.Count} reservation(s) · generated {DateTime.UtcNow:dd MMM yyyy HH:mm} UTC",
                headers, rows, new[] { ("Reservations", list.Count.ToString()) });
            return File(pdf, "application/pdf", $"reservations-{stamp}.pdf");
        }

        if (format.Equals("xlsx", StringComparison.OrdinalIgnoreCase))
        {
            var xlsx = _export.ReportExcel("Reservations", headers, rows);
            return File(xlsx, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"reservations-{stamp}.xlsx");
        }

        var csv = _export.Csv(headers, rows);
        return File(csv, "text/csv", $"reservations-{stamp}.csv");
    }
}
