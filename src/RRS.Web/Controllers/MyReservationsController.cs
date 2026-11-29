using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;
using RRS.Infrastructure.Services;
using RRS.Web.Models;
using RRS.Web.Services;

namespace RRS.Web.Controllers;

[Authorize]
public class MyReservationsController : Controller
{
    private readonly AppDbContext _db;
    private readonly ISettingsService _settings;
    private readonly IReservationService _reservations;
    private readonly IPaymentService _payments;
    private readonly IExportService _export;
    private readonly CurrentUserService _current;
    private readonly UserManager<AppUser> _users;

    public MyReservationsController(AppDbContext db, ISettingsService settings, IReservationService reservations,
        IPaymentService payments, IExportService export, CurrentUserService current, UserManager<AppUser> users)
    {
        _db = db;
        _settings = settings;
        _reservations = reservations;
        _payments = payments;
        _export = export;
        _current = current;
        _users = users;
    }

    /// <summary>
    /// Find a booking without signing in, using the confirmation number plus the email
    /// address it was made with. Both must match, so a confirmation number alone is not
    /// enough to read someone else's reservation.
    /// </summary>
    [AllowAnonymous]
    [HttpGet("/find-booking")]
    public IActionResult Lookup() => View();

    [AllowAnonymous]
    [HttpPost("/find-booking"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Lookup(string confirmation, string email, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(confirmation) || string.IsNullOrWhiteSpace(email))
        {
            TempData["Error"] = "Enter both the confirmation number and the email address.";
            return RedirectToAction(nameof(Lookup));
        }

        var number = confirmation.Trim().ToUpperInvariant();
        var mail = email.Trim().ToLowerInvariant();

        var reservation = await _db.Reservations.AsNoTracking()
            .FirstOrDefaultAsync(r => r.ConfirmationNumber == number
                                      && r.GuestEmail.ToLower() == mail, ct);

        if (reservation is null)
        {
            // Deliberately vague: do not reveal whether the number or the email was wrong.
            TempData["Error"] = "We could not find a booking with those details. Check the confirmation number and email address.";
            return RedirectToAction(nameof(Lookup));
        }

        return RedirectToAction(nameof(Details), new { confirmation = reservation.ConfirmationNumber });
    }

    /// <summary>SCR-04 My Reservation — the guest's own booking list.</summary>
    [HttpGet("/my-reservations")]
    public async Task<IActionResult> Index(string? status, string? q, CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);
        var guest = await GetGuestAsync(ct);

        var query = _db.Reservations.AsNoTracking()
            .Include(r => r.RoomType).ThenInclude(t => t.Photos)
            .Include(r => r.AssignedRoom)
            .Where(r => r.GuestId == guest.Id || r.GuestEmail == guest.Email);

        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<ReservationStatus>(status, true, out var st))
            query = query.Where(r => r.Status == st);

        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(r => r.ConfirmationNumber.Contains(q) || r.RoomType!.Name.Contains(q));

        var list = await query.OrderByDescending(r => r.CheckInDate).ToListAsync(ct);

        return View(new MyReservationsViewModel
        {
            Settings = settings,
            Reservations = list,
            Status = status,
            Query = q
        });
    }

    /// <summary>SCR-04 detail with modify / cancel / receipt actions.</summary>
    [HttpGet("/my-reservations/{confirmation}")]
    public async Task<IActionResult> Details(string confirmation, CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);
        var guest = await GetGuestAsync(ct);

        var reservation = await _db.Reservations
            .Include(r => r.RoomType).ThenInclude(t => t.Photos)
            .Include(r => r.AssignedRoom)
            .Include(r => r.Payments)
            .Include(r => r.Refunds)
            .Include(r => r.RateSnapshots)
            .Include(r => r.Modifications)
            .FirstOrDefaultAsync(r => r.ConfirmationNumber == confirmation, ct);

        if (reservation is null) return NotFound();

        // Data isolation: a guest may only open their own reservation.
        var owns = reservation.GuestId == guest.Id || reservation.GuestEmail == guest.Email;
        if (!owns && !_current.IsStaff) return Forbid();

        var quote = await _reservations.QuoteCancellationAsync(reservation.Id, ct);
        var hours = (reservation.CheckInDate.ToDateTime(new TimeOnly(14, 0)) - DateTime.UtcNow).TotalHours;

        return View(new ReservationDetailViewModel
        {
            Settings = settings,
            Reservation = reservation,
            CancellationQuote = quote.Data,
            CanModify = reservation.Status is ReservationStatus.Confirmed or ReservationStatus.PendingPayment
                        && hours >= settings.ModificationCutoffHours,
            CanCancel = reservation.Status is ReservationStatus.Confirmed or ReservationStatus.PendingPayment
                        or ReservationStatus.Held,
            IsStaffView = _current.IsStaff,
            Success = TempData["Success"] as string,
            Error = TempData["Error"] as string
        });
    }

    [HttpPost("/my-reservations/{confirmation}/modify"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Modify(string confirmation, ModifyDatesInput input, CancellationToken ct)
    {
        var guest = await GetGuestAsync(ct);
        var reservation = await _db.Reservations.FirstOrDefaultAsync(r => r.ConfirmationNumber == confirmation, ct);
        if (reservation is null) return NotFound();

        var owns = reservation.GuestId == guest.Id || reservation.GuestEmail == guest.Email;
        if (!owns && !_current.IsStaff) return Forbid();

        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Please provide valid new dates.";
            return RedirectToAction(nameof(Details), new { confirmation });
        }

        var result = await _reservations.ModifyDatesAsync(reservation.Id, input.CheckIn, input.CheckOut,
            input.Reason, _current.UserId, _current.IsStaff, ct);

        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? "Your dates have been updated. A confirmation email is on its way."
            : result.Error;

        return RedirectToAction(nameof(Details), new { confirmation });
    }

    [HttpPost("/my-reservations/{confirmation}/cancel"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(string confirmation, CancelInput input, CancellationToken ct)
    {
        var guest = await GetGuestAsync(ct);
        var reservation = await _db.Reservations.FirstOrDefaultAsync(r => r.ConfirmationNumber == confirmation, ct);
        if (reservation is null) return NotFound();

        var owns = reservation.GuestId == guest.Id || reservation.GuestEmail == guest.Email;
        if (!owns && !_current.IsStaff) return Forbid();

        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Please confirm the cancellation and give a reason.";
            return RedirectToAction(nameof(Details), new { confirmation });
        }

        var result = await _reservations.CancelAsync(reservation.Id, input.Reason, _current.UserId,
            _current.IsStaff, input.WaiveFee, input.OverrideReason, ct);

        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? "Your reservation has been cancelled. Any refund will be processed to your original payment method."
            : result.Error;

        return RedirectToAction(nameof(Details), new { confirmation });
    }

    [HttpGet("/my-reservations/{confirmation}/receipt")]
    public async Task<IActionResult> Receipt(string confirmation, CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);
        var guest = await GetGuestAsync(ct);

        var reservation = await _reservations.GetByConfirmationAsync(confirmation, ct);
        if (reservation is null) return NotFound();

        var owns = reservation.GuestId == guest.Id || reservation.GuestEmail == guest.Email;
        if (!owns && !_current.IsStaff) return Forbid();

        var pdf = _export.ReceiptPdf(reservation, settings);
        return File(pdf, "application/pdf", $"receipt-{reservation.ConfirmationNumber}.pdf");
    }

    /// <summary>Retry payment for an unpaid reservation.</summary>
    [HttpPost("/my-reservations/{confirmation}/pay"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Pay(string confirmation, PaymentKind kind, PaymentMethod method, CancellationToken ct)
    {
        var guest = await GetGuestAsync(ct);
        var reservation = await _db.Reservations.FirstOrDefaultAsync(r => r.ConfirmationNumber == confirmation, ct);
        if (reservation is null) return NotFound();

        var owns = reservation.GuestId == guest.Id || reservation.GuestEmail == guest.Email;
        if (!owns && !_current.IsStaff) return Forbid();

        var result = await _payments.StartOnlinePaymentAsync(reservation.Id, kind, method,
            Url.Action(nameof(Details), new { confirmation })!, ct);

        if (!result.Success || result.Data is null)
        {
            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(Details), new { confirmation });
        }

        return RedirectToAction("SandboxCheckout", "Payment", new
        {
            reference = result.Data.GatewayReference,
            paymentId = result.Data.Id,
            returnUrl = Url.Action(nameof(Details), new { confirmation })
        });
    }

    private async Task<Guest> GetGuestAsync(CancellationToken ct)
    {
        var user = await _current.GetUserAsync();
        if (user is null) throw new InvalidOperationException("Not signed in.");

        var guest = await _db.Guests.FirstOrDefaultAsync(g => g.UserId == user.Id, ct);
        if (guest is not null) return guest;

        // Staff accounts have no guest profile; create a lightweight one so the queries work.
        guest = new Guest
        {
            UserId = user.Id,
            FirstName = user.FullName.Split(' ').FirstOrDefault() ?? "Staff",
            LastName = user.FullName.Split(' ').Skip(1).FirstOrDefault() ?? "Member",
            Email = user.Email ?? $"{user.Id}@rrs.local",
            Phone = user.PhoneNumber ?? "",
            CreatedUtc = DateTime.UtcNow
        };
        _db.Guests.Add(guest);
        await _db.SaveChangesAsync(ct);
        return guest;
    }
}
