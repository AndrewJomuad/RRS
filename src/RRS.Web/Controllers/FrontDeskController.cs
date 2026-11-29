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

[Authorize(Policy = Policies.FrontDeskOrAbove)]
public class FrontDeskController : Controller
{
    private readonly AppDbContext _db;
    private readonly ISettingsService _settings;
    private readonly IFrontDeskService _frontDesk;
    private readonly IReservationService _reservations;
    private readonly IPaymentService _payments;
    private readonly IAvailabilityService _availability;
    private readonly IPricingService _pricing;
    private readonly IExportService _export;
    private readonly CurrentUserService _current;

    public FrontDeskController(AppDbContext db, ISettingsService settings, IFrontDeskService frontDesk,
        IReservationService reservations, IPaymentService payments, IAvailabilityService availability,
        IPricingService pricing, IExportService export, CurrentUserService current)
    {
        _db = db;
        _settings = settings;
        _frontDesk = frontDesk;
        _reservations = reservations;
        _payments = payments;
        _availability = availability;
        _pricing = pricing;
        _export = export;
        _current = current;
    }

    /// <summary>SCR-07 Arrivals and Departures.</summary>
    [HttpGet("/staff/frontdesk")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var arrivals = await _db.Reservations.AsNoTracking()
            .Include(r => r.RoomType).Include(r => r.AssignedRoom)
            .Where(r => r.CheckInDate == today
                        && (r.Status == ReservationStatus.Confirmed || r.Status == ReservationStatus.PendingPayment))
            .OrderBy(r => r.GuestLastName).ToListAsync(ct);

        var departures = await _db.Reservations.AsNoTracking()
            .Include(r => r.RoomType).Include(r => r.AssignedRoom)
            .Where(r => r.CheckOutDate == today && r.Status == ReservationStatus.CheckedIn)
            .OrderBy(r => r.GuestLastName).ToListAsync(ct);

        var inHouse = await _db.Reservations.AsNoTracking()
            .Include(r => r.RoomType).Include(r => r.AssignedRoom)
            .Where(r => r.Status == ReservationStatus.CheckedIn)
            .OrderBy(r => r.CheckOutDate).ToListAsync(ct);

        var rooms = await _db.Rooms.AsNoTracking().Include(r => r.RoomType)
            .Where(r => r.IsActive).OrderBy(r => r.RoomNumber).ToListAsync(ct);

        return View(new FrontDeskViewModel
        {
            Settings = settings,
            Arrivals = arrivals,
            Departures = departures,
            InHouse = inHouse,
            Rooms = rooms,
            Today = today,
            OccupiedCount = rooms.Count(r => r.Status == RoomStatus.Occupied),
            AvailableCount = rooms.Count(r => r.Status == RoomStatus.Clean),
            DirtyCount = rooms.Count(r => r.Status == RoomStatus.Dirty),
            OutOfServiceCount = rooms.Count(r => r.Status == RoomStatus.OutOfService)
        });
    }

    /// <summary>Room status board — polled every 20 seconds by the view.</summary>
    [HttpGet("/staff/rooms/board")]
    public async Task<IActionResult> Board(CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);

        var rooms = await _db.Rooms.AsNoTracking().Include(r => r.RoomType)
            .Where(r => r.IsActive).OrderBy(r => r.RoomNumber).ToListAsync(ct);

        var occupants = await _db.Reservations.AsNoTracking()
            .Where(r => r.Status == ReservationStatus.CheckedIn && r.AssignedRoomId != null)
            .ToDictionaryAsync(r => r.AssignedRoomId!.Value, r => r, ct);

        return View(new RoomBoardViewModel
        {
            Settings = settings,
            Rooms = rooms,
            RoomTypes = await _db.RoomTypes.AsNoTracking().Where(t => t.IsActive).ToListAsync(ct),
            Occupants = occupants,
            GeneratedUtc = DateTime.UtcNow
        });
    }

    [HttpGet("/staff/rooms/board/live")]
    public async Task<IActionResult> BoardLive(CancellationToken ct)
    {
        var rooms = await _db.Rooms.AsNoTracking()
            .Where(r => r.IsActive)
            .Select(r => new { r.Id, r.RoomNumber, r.Floor, status = r.Status.ToString(), r.RoomTypeId })
            .ToListAsync(ct);

        var occupants = await _db.Reservations.AsNoTracking()
            .Where(r => r.Status == ReservationStatus.CheckedIn && r.AssignedRoomId != null)
            .Select(r => new { roomId = r.AssignedRoomId, r.ConfirmationNumber, guest = r.GuestLastName, r.CheckOutDate })
            .ToListAsync(ct);

        return Ok(new { rooms, occupants, generatedUtc = DateTime.UtcNow });
    }

    [HttpPost("/staff/rooms/{id:int}/status"), ValidateAntiForgeryToken]
    public async Task<IActionResult> SetRoomStatus(int id, RoomStatus status, string? reason, CancellationToken ct)
    {
        var result = await _frontDesk.SetRoomStatusAsync(id, status, _current.UserId, reason, ct);
        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? $"Room status updated to {status}."
            : result.Error;
        return RedirectToAction(nameof(Board));
    }

    // ---------------- Check-in ----------------
    [HttpGet("/staff/frontdesk/checkin/{id:int}")]
    public async Task<IActionResult> CheckIn(int id, CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);
        var reservation = await _reservations.GetAsync(id, ct);
        if (reservation is null) return NotFound();

        var rooms = await _frontDesk.AvailableRoomsForAsync(reservation.RoomTypeId,
            reservation.CheckInDate, reservation.CheckOutDate, ct);

        return View(new CheckInViewModel
        {
            Settings = settings,
            Reservation = reservation,
            AvailableRooms = rooms,
            RoomId = reservation.AssignedRoomId ?? rooms.FirstOrDefault()?.Id,
            IdDocumentType = reservation.IdDocumentType ?? "Passport",
            IdDocumentNumber = reservation.IdDocumentNumber ?? "",
            Error = TempData["Error"] as string
        });
    }

    [HttpPost("/staff/frontdesk/checkin/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckIn(int id, CheckInViewModel input, CancellationToken ct)
    {
        if (!input.RoomId.HasValue)
        {
            TempData["Error"] = "Select a room to assign.";
            return RedirectToAction(nameof(CheckIn), new { id });
        }

        var result = await _frontDesk.CheckInAsync(id, input.RoomId.Value, input.IdDocumentType,
            input.IdDocumentNumber, input.IdVerified, _current.UserId, input.Notes, ct);

        if (!result.Success)
        {
            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(CheckIn), new { id });
        }

        TempData["Success"] = "Guest checked in successfully.";
        return RedirectToAction(nameof(Index));
    }

    // ---------------- Check-out ----------------
    [HttpGet("/staff/frontdesk/checkout/{id:int}")]
    public async Task<IActionResult> CheckOut(int id, CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);
        var reservation = await _reservations.GetAsync(id, ct);
        if (reservation is null) return NotFound();

        return View(new CheckOutViewModel
        {
            Settings = settings,
            Reservation = reservation,
            Balance = reservation.OutstandingBalance,
            Error = TempData["Error"] as string
        });
    }

    [HttpPost("/staff/frontdesk/checkout/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> CheckOut(int id, CheckOutViewModel input, CancellationToken ct)
    {
        if (input.OverrideBalance && !_current.IsManager && !_current.IsAdmin)
        {
            TempData["Error"] = "Only a Manager or Administrator can override an outstanding balance.";
            return RedirectToAction(nameof(CheckOut), new { id });
        }

        var result = await _frontDesk.CheckOutAsync(id, input.OverrideBalance, input.OverrideReason, _current.UserId, ct);

        if (!result.Success)
        {
            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(CheckOut), new { id });
        }

        TempData["Success"] = "Guest checked out. The room is now marked dirty.";
        return RedirectToAction(nameof(Index));
    }

    // ---------------- Walk-in ----------------
    [HttpGet("/staff/frontdesk/walkin")]
    public async Task<IActionResult> WalkIn(DateOnly? checkIn, DateOnly? checkOut, int adults = 1,
        int children = 0, CancellationToken ct = default)
    {
        var settings = await _settings.GetAsync(ct);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var form = new SearchFormModel
        {
            CheckIn = checkIn ?? today,
            CheckOut = checkOut ?? today.AddDays(1),
            Adults = adults,
            Children = children
        };

        var result = await _availability.SearchAsync(form.CheckIn, form.CheckOut, form.Adults, form.Children, null, ct);

        return View(new WalkInViewModel
        {
            Settings = settings,
            Form = form,
            Available = result.RoomTypes.Where(r => r.IsAvailable).ToList(),
            Searched = checkIn.HasValue
        });
    }

    [HttpPost("/staff/frontdesk/walkin"), ValidateAntiForgeryToken]
    public async Task<IActionResult> WalkIn(WalkInViewModel input, CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);

        if (!input.RoomTypeId.HasValue)
        {
            input.Error = "Select a room type.";
            input.Settings = settings;
            var r0 = await _availability.SearchAsync(input.Form.CheckIn, input.Form.CheckOut,
                input.Form.Adults, input.Form.Children, null, ct);
            input.Available = r0.RoomTypes.Where(x => x.IsAvailable).ToList();
            input.Searched = true;
            return View(input);
        }

        if (!ModelState.IsValid)
        {
            input.Error = "Please correct the highlighted fields.";
            input.Settings = settings;
            var r1 = await _availability.SearchAsync(input.Form.CheckIn, input.Form.CheckOut,
                input.Form.Adults, input.Form.Children, null, ct);
            input.Available = r1.RoomTypes.Where(x => x.IsAvailable).ToList();
            input.Searched = true;
            return View(input);
        }

        var request = new CreateReservationRequest
        {
            RoomTypeId = input.RoomTypeId.Value,
            CheckIn = input.Form.CheckIn,
            CheckOut = input.Form.CheckOut,
            Adults = input.Form.Adults,
            Children = input.Form.Children,
            FirstName = input.Guest.FirstName,
            LastName = input.Guest.LastName,
            Email = input.Guest.Email,
            Phone = input.Guest.Phone,
            Country = input.Guest.Country,
            SpecialRequests = input.Guest.SpecialRequests,
            Source = BookingSource.WalkIn,
            CreatedByUserId = _current.UserId,
            IdempotencyKey = $"walkin-{Guid.NewGuid():N}"
        };

        var result = await _reservations.CreateAsync(request, ct);
        if (!result.Success || result.Data is null)
        {
            input.Error = result.Error;
            input.Settings = settings;
            var r2 = await _availability.SearchAsync(input.Form.CheckIn, input.Form.CheckOut,
                input.Form.Adults, input.Form.Children, null, ct);
            input.Available = r2.RoomTypes.Where(x => x.IsAvailable).ToList();
            input.Searched = true;
            return View(input);
        }

        var reservation = result.Data;

        // Record payment taken at the desk.
        if (input.AmountPaid > 0)
        {
            var pay = await _payments.RecordAtPropertyPaymentAsync(reservation.Id, input.PaymentMethod,
                input.AmountPaid, _current.UserId, "Walk-in payment at front desk", ct);
            if (!pay.Success)
            {
                TempData["Error"] = pay.Error;
                return RedirectToAction(nameof(Index));
            }
        }
        else
        {
            var confirmed = await _reservations.ConfirmAsync(reservation.Id, _current.UserId, ct);
            if (!confirmed.Success)
            {
                TempData["Error"] = confirmed.Error;
                return RedirectToAction(nameof(Index));
            }
            reservation = confirmed.Data!;
        }

        if (input.CheckInImmediately)
        {
            var rooms = await _frontDesk.AvailableRoomsForAsync(reservation.RoomTypeId,
                reservation.CheckInDate, reservation.CheckOutDate, ct);
            var room = rooms.FirstOrDefault();
            if (room is not null)
            {
                var checkIn = await _frontDesk.CheckInAsync(reservation.Id, room.Id,
                    "Walk-in ID", "Verified at desk", true, _current.UserId, "Walk-in check-in", ct);
                if (!checkIn.Success)
                    TempData["Error"] = $"Reservation created but check-in failed: {checkIn.Error}";
            }
        }

        TempData["Success"] = $"Walk-in reservation {reservation.ConfirmationNumber} created.";
        return RedirectToAction("Details", "Reservations", new { id = reservation.Id });
    }

    // ---------------- Payment collection ----------------
    [HttpPost("/staff/frontdesk/{id:int}/payment"), ValidateAntiForgeryToken]
    public async Task<IActionResult> CollectPayment(int id, decimal amount, PaymentMethod method, string? notes, CancellationToken ct)
    {
        var result = await _payments.RecordAtPropertyPaymentAsync(id, method, amount, _current.UserId, notes, ct);
        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? $"Payment of {amount:N2} recorded."
            : result.Error;
        return RedirectToAction("Details", "Reservations", new { id });
    }

    // ---------------- Reservation lookup ----------------
    [HttpGet("/staff/frontdesk/lookup")]
    public async Task<IActionResult> Lookup(string? q, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(q)) return RedirectToAction(nameof(Index));

        var term = q.Trim();
        var match = await _db.Reservations.AsNoTracking()
            .FirstOrDefaultAsync(r => r.ConfirmationNumber == term
                                      || r.GuestEmail == term
                                      || r.GuestPhone == term, ct);

        if (match is null)
        {
            TempData["Error"] = $"No reservation found for “{q}”.";
            return RedirectToAction(nameof(Index));
        }

        return RedirectToAction("Details", "Reservations", new { id = match.Id });
    }
}
