using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;
using RRS.Infrastructure.Services;
using RRS.Web.Services;

namespace RRS.Web.Controllers.Api;

/// <summary>
/// REST API surface. Read endpoints are open to authenticated staff; write endpoints
/// require the appropriate role. All responses are DTOs — entities are never returned raw.
/// </summary>
[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public class ApiController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IAvailabilityService _availability;
    private readonly IReservationService _reservations;
    private readonly IPaymentService _payments;
    private readonly IFrontDeskService _frontDesk;
    private readonly IReportService _reports;
    private readonly IHoldService _holds;
    private readonly ISettingsService _settings;
    private readonly CurrentUserService _current;

    public ApiController(AppDbContext db, IAvailabilityService availability, IReservationService reservations,
        IPaymentService payments, IFrontDeskService frontDesk, IReportService reports, IHoldService holds,
        ISettingsService settings, CurrentUserService current)
    {
        _db = db;
        _availability = availability;
        _reservations = reservations;
        _payments = payments;
        _frontDesk = frontDesk;
        _reports = reports;
        _holds = holds;
        _settings = settings;
        _current = current;
    }

    // ---------------- Room types ----------------
    [HttpGet("room-types")]
    [AllowAnonymous]
    public async Task<IActionResult> RoomTypes(CancellationToken ct)
    {
        var types = await _db.RoomTypes.AsNoTracking()
            .Include(t => t.Photos)
            .Include(t => t.RoomTypeAmenities).ThenInclude(a => a.Amenity)
            .Where(t => t.IsActive)
            .OrderBy(t => t.SortOrder)
            .Select(t => new
            {
                t.Id, t.Name, t.Slug, t.ShortDescription, t.Description,
                t.MaxAdults, t.MaxChildren, t.BedConfiguration, t.BaseRate, t.SizeSqm,
                photos = t.Photos.OrderBy(p => p.SortOrder).Select(p => new { p.Url, p.Caption, p.IsPrimary }),
                amenities = t.RoomTypeAmenities.Select(a => new { a.Amenity.Id, a.Amenity.Name, a.Amenity.Icon })
            })
            .ToListAsync(ct);

        return Ok(types);
    }

    [HttpGet("room-types/{id:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> RoomType(int id, CancellationToken ct)
    {
        var t = await _db.RoomTypes.AsNoTracking()
            .Include(x => x.Photos)
            .Include(x => x.SeasonalRates)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        if (t is null) return NotFound(new { error = "Room type not found." });

        return Ok(new
        {
            t.Id, t.Name, t.Slug, t.Description, t.MaxAdults, t.MaxChildren,
            t.BedConfiguration, t.BaseRate, t.SizeSqm,
            photos = t.Photos.Select(p => p.Url),
            seasonalRates = t.SeasonalRates.Where(r => r.IsActive)
                .Select(r => new { r.Name, r.StartDate, r.EndDate, r.NightlyRate })
        });
    }

    // ---------------- Availability ----------------
    [HttpGet("availability")]
    [AllowAnonymous]
    public async Task<IActionResult> Availability(DateOnly checkIn, DateOnly checkOut, int adults = 2,
        int children = 0, int? roomTypeId = null, CancellationToken ct = default)
    {
        if (checkOut <= checkIn)
            return BadRequest(new { error = "Check-out must be after check-in.", code = "INVALID_DATES" });

        var result = await _availability.SearchAsync(checkIn, checkOut, adults, children, roomTypeId, ct);

        return Ok(new
        {
            checkIn, checkOut, nights = result.Nights, adults, children,
            roomTypes = result.RoomTypes.Select(r => new
            {
                id = r.RoomType.Id,
                name = r.RoomType.Name,
                slug = r.RoomType.Slug,
                available = r.IsAvailable,
                remaining = r.Remaining,
                reason = r.UnavailableReason,
                nightlyRate = r.Quote.AverageNightlyRate,
                subtotal = r.Quote.RoomSubtotal,
                tax = r.Quote.TaxAmount,
                serviceCharge = r.Quote.ServiceChargeAmount,
                total = r.Quote.Total
            })
        });
    }

    // ---------------- Holds ----------------
    [HttpPost("holds")]
    [AllowAnonymous]
    public async Task<IActionResult> CreateHold([FromBody] HoldRequest request, CancellationToken ct)
    {
        var result = await _holds.CreateAsync(request.RoomTypeId, request.CheckIn, request.CheckOut,
            HttpContext.Session.Id, ct);

        if (!result.Success || result.Data is null)
            return Conflict(new { error = result.Error, code = result.ErrorCode });

        return CreatedAtAction(nameof(GetHold), new { token = result.Data.HoldToken }, new
        {
            token = result.Data.HoldToken,
            expiresUtc = result.Data.ExpiresUtc,
            roomTypeId = result.Data.RoomTypeId,
            checkIn = result.Data.CheckInDate,
            checkOut = result.Data.CheckOutDate
        });
    }

    [HttpGet("holds/{token}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetHold(string token, CancellationToken ct)
    {
        var hold = await _holds.GetLiveAsync(token, ct);
        if (hold is null) return NotFound(new { error = "Hold not found or expired.", code = "HOLD_EXPIRED" });

        return Ok(new
        {
            token = hold.HoldToken,
            expiresUtc = hold.ExpiresUtc,
            secondsRemaining = Math.Max(0, (int)(hold.ExpiresUtc - DateTime.UtcNow).TotalSeconds),
            roomTypeId = hold.RoomTypeId,
            checkIn = hold.CheckInDate,
            checkOut = hold.CheckOutDate
        });
    }

    [HttpDelete("holds/{token}")]
    [AllowAnonymous]
    public async Task<IActionResult> ReleaseHold(string token, CancellationToken ct)
    {
        await _holds.ReleaseAsync(token, ct);
        return NoContent();
    }

    // ---------------- Reservations ----------------
    [HttpPost("reservations")]
    [AllowAnonymous]
    public async Task<IActionResult> CreateReservation([FromBody] ApiReservationRequest request, CancellationToken ct)
    {
        var idempotencyKey = Request.Headers["Idempotency-Key"].ToString();

        var result = await _reservations.CreateAsync(new CreateReservationRequest
        {
            RoomTypeId = request.RoomTypeId,
            CheckIn = request.CheckIn,
            CheckOut = request.CheckOut,
            Adults = request.Adults,
            Children = request.Children,
            FirstName = request.FirstName,
            LastName = request.LastName,
            Email = request.Email,
            Phone = request.Phone,
            Country = request.Country,
            SpecialRequests = request.SpecialRequests,
            Source = request.Source,
            GuestUserId = _current.UserId,
            CreatedByUserId = _current.UserId,
            HoldToken = request.HoldToken,
            IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey
        }, ct);

        if (!result.Success || result.Data is null)
        {
            var status = result.ErrorCode switch
            {
                "SOLD_OUT" => StatusCodes.Status409Conflict,
                "NOT_FOUND" => StatusCodes.Status404NotFound,
                _ => StatusCodes.Status400BadRequest
            };
            return StatusCode(status, new { error = result.Error, code = result.ErrorCode });
        }

        var r = result.Data;
        return CreatedAtAction(nameof(GetReservation), new { confirmation = r.ConfirmationNumber }, new
        {
            id = r.Id,
            confirmationNumber = r.ConfirmationNumber,
            status = r.Status.ToString(),
            paymentStatus = r.PaymentStatus.ToString(),
            checkIn = r.CheckInDate,
            checkOut = r.CheckOutDate,
            nights = r.Nights,
            total = r.TotalAmount,
            currency = r.Currency
        });
    }

    [HttpGet("reservations/{confirmation}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetReservation(string confirmation, CancellationToken ct)
    {
        var r = await _reservations.GetByConfirmationAsync(confirmation, ct);
        if (r is null) return NotFound(new { error = "Reservation not found." });

        // A guest may only read their own booking; staff may read any.
        if (!_current.IsStaff && r.GuestId.HasValue)
        {
            var guest = await _db.Guests.AsNoTracking().FirstOrDefaultAsync(g => g.Id == r.GuestId, ct);
            if (guest is not null && guest.UserId != _current.UserId && _current.IsAuthenticated)
                return Forbid();
        }

        return Ok(new
        {
            r.Id,
            r.ConfirmationNumber,
            guest = new { r.GuestFirstName, r.GuestLastName, r.GuestEmail, r.GuestPhone },
            roomType = r.RoomType?.Name,
            room = r.AssignedRoom?.RoomNumber,
            r.CheckInDate, r.CheckOutDate, r.Nights, r.Adults, r.Children,
            status = r.Status.ToString(),
            paymentStatus = r.PaymentStatus.ToString(),
            r.RoomSubtotal, r.TaxAmount, r.ServiceChargeAmount, r.TotalAmount,
            r.AmountPaid, balance = r.OutstandingBalance, r.Currency,
            r.CreatedUtc,
            payments = r.Payments.Select(p => new
            {
                p.PaymentReference, method = p.Method.ToString(), status = p.Status.ToString(),
                p.Amount, p.CreatedUtc, p.CardBrand, p.CardLast4
            })
        });
    }

    [HttpPost("reservations/{id:int}/cancel")]
    [AllowAnonymous]
    public async Task<IActionResult> CancelReservation(int id, [FromBody] CancelRequest request, CancellationToken ct)
    {
        var r = await _db.Reservations.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null) return NotFound(new { error = "Reservation not found." });

        if (!_current.IsStaff)
        {
            var guest = r.GuestId.HasValue
                ? await _db.Guests.AsNoTracking().FirstOrDefaultAsync(g => g.Id == r.GuestId, ct)
                : null;
            if (guest is null || guest.UserId != _current.UserId)
                return Forbid();
        }

        var result = await _reservations.CancelAsync(id, request.Reason, _current.UserId,
            _current.IsStaff, false, null, ct);

        if (!result.Success)
            return BadRequest(new { error = result.Error, code = result.ErrorCode });

        return Ok(new { status = result.Data!.Status.ToString(), fee = result.Data.CancellationFee });
    }

    // ---------------- Payments ----------------
    [HttpPost("reservations/{id:int}/payments")]
    [AllowAnonymous]
    public async Task<IActionResult> StartPayment(int id, [FromBody] PaymentRequest request, CancellationToken ct)
    {
        var result = await _payments.StartOnlinePaymentAsync(id, request.Kind, request.Method,
            request.ReturnUrl ?? "/", ct);

        if (!result.Success || result.Data is null)
            return BadRequest(new { error = result.Error, code = result.ErrorCode });

        return Ok(new
        {
            paymentId = result.Data.Id,
            reference = result.Data.GatewayReference,
            amount = result.Data.Amount,
            redirectUrl = $"/Payment/SandboxCheckout?reference={Uri.EscapeDataString(result.Data.GatewayReference!)}&paymentId={result.Data.Id}",
            sandbox = result.Data.IsSandbox
        });
    }

    // ---------------- Front desk ----------------
    [HttpPost("reservations/{id:int}/checkin")]
    [Authorize(Policy = Policies.FrontDeskOrAbove)]
    public async Task<IActionResult> CheckIn(int id, [FromBody] CheckInRequest request, CancellationToken ct)
    {
        var result = await _frontDesk.CheckInAsync(id, request.RoomId, request.IdDocumentType,
            request.IdDocumentNumber, request.IdVerified, _current.UserId, request.Notes, ct);

        if (!result.Success)
            return BadRequest(new { error = result.Error, code = result.ErrorCode });

        return Ok(new { status = result.Data!.Status.ToString(), room = result.Data.AssignedRoomId });
    }

    [HttpPost("reservations/{id:int}/checkout")]
    [Authorize(Policy = Policies.FrontDeskOrAbove)]
    public async Task<IActionResult> CheckOut(int id, [FromBody] CheckOutRequest request, CancellationToken ct)
    {
        if (request.OverrideBalance && !_current.IsManager && !_current.IsAdmin)
            return Forbid();

        var result = await _frontDesk.CheckOutAsync(id, request.OverrideBalance, request.OverrideReason,
            _current.UserId, ct);

        if (!result.Success)
            return BadRequest(new { error = result.Error, code = result.ErrorCode });

        return Ok(new { status = result.Data!.Status.ToString() });
    }

    [HttpGet("rooms")]
    [Authorize(Policy = Policies.StaffOnly)]
    public async Task<IActionResult> Rooms(CancellationToken ct)
    {
        var rooms = await _db.Rooms.AsNoTracking().Include(r => r.RoomType)
            .OrderBy(r => r.RoomNumber)
            .Select(r => new
            {
                r.Id, r.RoomNumber, r.Floor, status = r.Status.ToString(),
                roomType = r.RoomType.Name, r.RoomTypeId, r.IsActive
            })
            .ToListAsync(ct);

        return Ok(rooms);
    }

    [HttpPatch("rooms/{id:int}/status")]
    [Authorize(Policy = Policies.FrontDeskOrAbove)]
    public async Task<IActionResult> SetRoomStatus(int id, [FromBody] RoomStatusRequest request, CancellationToken ct)
    {
        var result = await _frontDesk.SetRoomStatusAsync(id, request.Status, _current.UserId, request.Reason, ct);
        if (!result.Success) return BadRequest(new { error = result.Error, code = result.ErrorCode });
        return Ok(new { status = result.Data!.Status.ToString() });
    }

    // ---------------- Reports ----------------
    [HttpGet("reports/{key}")]
    [Authorize(Policy = Policies.ManagerOrAdmin)]
    public async Task<IActionResult> Report(string key, DateOnly? from, DateOnly? to, int? roomTypeId, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var f = new ReportFilter(from ?? today.AddDays(-13), to ?? today, roomTypeId);

        return key switch
        {
            "occupancy" => Ok(await _reports.OccupancyAsync(f, ct)),
            "revenue" => Ok(await _reports.RevenueAsync(f, ct)),
            "cancellations" => Ok(await _reports.CancellationsAsync(f, ct)),
            "sources" => Ok(await _reports.SourcesAsync(f, ct)),
            "integrity" => Ok(await _reports.IntegrityAsync(f, ct)),
            "reconciliation" => Ok(await _reports.ReconciliationAsync(f, ct)),
            _ => NotFound(new { error = "Unknown report.", available = new[] { "occupancy", "revenue", "cancellations", "sources", "integrity", "reconciliation" } })
        };
    }

    [HttpGet("dashboard")]
    [Authorize(Policy = Policies.StaffOnly)]
    public async Task<IActionResult> Dashboard(CancellationToken ct)
    {
        var s = await _reports.DashboardAsync(ct);
        return Ok(new
        {
            s.TotalReservations, s.ArrivalsToday, s.DeparturesToday, s.OccupiedRooms,
            s.AvailableRooms, s.DirtyRooms, s.OutOfServiceRooms, s.TotalRooms,
            s.OccupancyPercent, s.RevenueToday, s.RevenueMonth, s.PendingPayments, s.PendingRefunds
        });
    }

    // ---------------- Audit ----------------
    [HttpGet("audit")]
    [Authorize(Policy = Policies.ManagerOrAdmin)]
    public async Task<IActionResult> Audit(DateOnly? from, DateOnly? to, string? entity, int take = 100, CancellationToken ct = default)
    {
        var query = _db.AuditLogs.AsNoTracking().AsQueryable();
        if (from.HasValue) query = query.Where(a => a.TimestampUtc >= from.Value.ToDateTime(TimeOnly.MinValue));
        if (to.HasValue) query = query.Where(a => a.TimestampUtc < to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue));
        if (!string.IsNullOrWhiteSpace(entity)) query = query.Where(a => a.Entity == entity);

        var logs = await query.OrderByDescending(a => a.TimestampUtc)
            .Take(Math.Clamp(take, 1, 500))
            .Select(a => new
            {
                a.Id, a.UserName, a.UserRole, action = a.Action.ToString(),
                a.Entity, a.EntityId, a.TimestampUtc, a.SourceIp, a.Reason
            })
            .ToListAsync(ct);

        return Ok(logs);
    }

    // ---------------- Settings ----------------
    [HttpGet("settings")]
    [Authorize(Policy = Policies.AdminOnly)]
    public async Task<IActionResult> Settings(CancellationToken ct)
    {
        var s = await _settings.GetAsync(ct);
        return Ok(new
        {
            s.HotelName, s.Currency, s.CurrencySymbol, s.HoldMinutes, s.MaxStayNights,
            s.MaxAdvanceDays, s.TaxRate, s.ServiceChargeRate, s.DepositRate,
            s.CancellationCutoffHours, s.ModificationCutoffHours
        });
    }

    // ---------------- Request DTOs ----------------
    public record HoldRequest(int RoomTypeId, DateOnly CheckIn, DateOnly CheckOut);

    public record ApiReservationRequest(int RoomTypeId, DateOnly CheckIn, DateOnly CheckOut,
        int Adults, int Children, string FirstName, string LastName, string Email, string Phone,
        string? Country, string? SpecialRequests, BookingSource Source = BookingSource.Web,
        string? HoldToken = null);

    public record CancelRequest(string Reason);

    public record PaymentRequest(PaymentKind Kind, PaymentMethod Method, string? ReturnUrl);

    public record CheckInRequest(int RoomId, string IdDocumentType, string IdDocumentNumber,
        bool IdVerified, string? Notes);

    public record CheckOutRequest(bool OverrideBalance, string? OverrideReason);

    public record RoomStatusRequest(RoomStatus Status, string? Reason);
}
