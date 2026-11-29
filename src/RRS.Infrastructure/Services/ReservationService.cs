using Microsoft.EntityFrameworkCore;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;

namespace RRS.Infrastructure.Services;

public sealed class CreateReservationRequest
{
    public int RoomTypeId { get; set; }
    public DateOnly CheckIn { get; set; }
    public DateOnly CheckOut { get; set; }
    public int Adults { get; set; } = 1;
    public int Children { get; set; }
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public string? Country { get; set; }
    public string? SpecialRequests { get; set; }
    public BookingSource Source { get; set; } = BookingSource.Web;
    public string? GuestUserId { get; set; }
    public string? CreatedByUserId { get; set; }
    public string? HoldToken { get; set; }
    public string? IdempotencyKey { get; set; }
    public bool ImmediateCheckIn { get; set; }
    public int? AssignedRoomId { get; set; }
    public string? Notes { get; set; }
}

public interface IReservationService
{
    Task<ServiceResult<Reservation>> CreateAsync(CreateReservationRequest req, CancellationToken ct = default);
    Task<ServiceResult<Reservation>> ModifyDatesAsync(int reservationId, DateOnly newCheckIn, DateOnly newCheckOut,
        string? reason, string? userId, bool isStaff, CancellationToken ct = default);
    Task<ServiceResult<CancellationQuote>> QuoteCancellationAsync(int reservationId, CancellationToken ct = default);
    Task<ServiceResult<Reservation>> CancelAsync(int reservationId, string reason, string? userId,
        bool isStaff, bool waiveFee, string? overrideReason, CancellationToken ct = default);
    Task<ServiceResult<Reservation>> MarkNoShowAsync(int reservationId, string? userId, CancellationToken ct = default);
    /// <summary>Moves a Held reservation to Confirmed (pay-at-property, walk-in, or after a successful payment).</summary>
    Task<ServiceResult<Reservation>> ConfirmAsync(int reservationId, string? userId, CancellationToken ct = default);
    Task<Reservation?> GetAsync(int id, CancellationToken ct = default);
    Task<Reservation?> GetByConfirmationAsync(string confirmation, CancellationToken ct = default);
    Task<string> GenerateConfirmationNumberAsync(CancellationToken ct = default);
}

public sealed record CancellationQuote(
    decimal TotalAmount,
    decimal AmountPaid,
    decimal CancellationFee,
    decimal RefundAmount,
    bool IsFreeCancellation,
    int HoursUntilCheckIn,
    string PolicyText);

public class ReservationService : IReservationService
{
    private readonly AppDbContext _db;
    private readonly IAvailabilityService _availability;
    private readonly IPricingService _pricing;
    private readonly ISettingsService _settings;
    private readonly IAuditService _audit;
    private readonly INotificationService _notifications;
    private readonly ILogger<ReservationService> _log;

    public ReservationService(AppDbContext db, IAvailabilityService availability, IPricingService pricing,
        ISettingsService settings, IAuditService audit, INotificationService notifications,
        ILogger<ReservationService> log)
    {
        _db = db;
        _availability = availability;
        _pricing = pricing;
        _settings = settings;
        _audit = audit;
        _notifications = notifications;
        _log = log;
    }

    public async Task<Reservation?> GetAsync(int id, CancellationToken ct = default)
        => await _db.Reservations
            .Include(r => r.RoomType).ThenInclude(t => t.Photos)
            .Include(r => r.AssignedRoom)
            .Include(r => r.Guest)
            .Include(r => r.Payments)
            .Include(r => r.Refunds)
            .Include(r => r.RateSnapshots)
            .Include(r => r.Modifications)
            .FirstOrDefaultAsync(r => r.Id == id, ct);

    public async Task<Reservation?> GetByConfirmationAsync(string confirmation, CancellationToken ct = default)
        => await _db.Reservations
            .Include(r => r.RoomType)
            .Include(r => r.AssignedRoom)
            .Include(r => r.Payments)
            .Include(r => r.Refunds)
            .FirstOrDefaultAsync(r => r.ConfirmationNumber == confirmation, ct);

    public async Task<string> GenerateConfirmationNumberAsync(CancellationToken ct = default)
    {
        // RRS-YYMMDD-XXXXXX, uniqueness enforced by a unique index; retry on collision.
        for (var attempt = 0; attempt < 12; attempt++)
        {
            var stamp = DateTime.UtcNow.ToString("yyMMdd");
            var suffix = Random.Shared.Next(0, 1_000_000).ToString("D6");
            var candidate = $"RRS-{stamp}-{suffix}";
            if (!await _db.Reservations.AnyAsync(r => r.ConfirmationNumber == candidate, ct))
                return candidate;
        }
        throw new InvalidOperationException("Could not allocate a unique confirmation number.");
    }

    public async Task<ServiceResult<Reservation>> CreateAsync(CreateReservationRequest req, CancellationToken ct = default)
    {
        var settings = await _settings.GetAsync(ct);

        // ---- Validation (server-side, never trusting the client) ----
        if (req.CheckOut <= req.CheckIn)
            return ServiceResult<Reservation>.Fail("Check-out must be after check-in.", "INVALID_DATES");

        var nights = req.CheckOut.DayNumber - req.CheckIn.DayNumber;
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        if (req.CheckIn < today)
            return ServiceResult<Reservation>.Fail("Check-in date cannot be in the past.", "PAST_DATE");
        if (nights > settings.MaxStayNights)
            return ServiceResult<Reservation>.Fail($"Maximum stay is {settings.MaxStayNights} nights.", "MAX_STAY");
        if (req.CheckIn > today.AddDays(settings.MaxAdvanceDays))
            return ServiceResult<Reservation>.Fail($"Bookings open {settings.MaxAdvanceDays} days in advance.", "TOO_FAR");
        if (req.Adults < 1)
            return ServiceResult<Reservation>.Fail("At least one adult is required.", "INVALID_GUESTS");

        var roomType = await _db.RoomTypes
            .Include(t => t.SeasonalRates)
            .FirstOrDefaultAsync(t => t.Id == req.RoomTypeId && t.IsActive, ct);
        if (roomType is null)
            return ServiceResult<Reservation>.Fail("That room type is not available.", "ROOM_TYPE_NOT_FOUND");

        if (req.Adults > roomType.MaxAdults)
            return ServiceResult<Reservation>.Fail($"{roomType.Name} sleeps a maximum of {roomType.MaxAdults} adults.", "CAPACITY");
        if (req.Children > roomType.MaxChildren)
            return ServiceResult<Reservation>.Fail($"{roomType.Name} accommodates a maximum of {roomType.MaxChildren} children.", "CAPACITY");

        var blackout = await _db.BlackoutDates.AnyAsync(b => b.IsActive
            && (b.RoomTypeId == null || b.RoomTypeId == roomType.Id)
            && b.StartDate < req.CheckOut && b.EndDate >= req.CheckIn, ct);
        if (blackout)
            return ServiceResult<Reservation>.Fail("Those dates are not bookable for this room type.", "BLACKOUT");

        // ---- Idempotency: the same key must never create two reservations ----
        if (!string.IsNullOrWhiteSpace(req.IdempotencyKey))
        {
            var existing = await _db.IdempotencyKeys.FirstOrDefaultAsync(k => k.Key == req.IdempotencyKey && k.Scope == "reservation", ct);
            if (existing?.ResponseJson is not null)
            {
                var priorId = int.TryParse(existing.ResponseJson, out var pid) ? pid : 0;
                var prior = priorId > 0 ? await GetAsync(priorId, ct) : null;
                if (prior is not null) return ServiceResult<Reservation>.Ok(prior);
            }
        }

        var quote = _pricing.Quote(roomType, roomType.SeasonalRates, req.CheckIn, req.CheckOut,
            settings.TaxRate, settings.ServiceChargeRate, settings.DepositRate);

        // ---- Transactional allocation ----
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            // If the guest arrived through a live inventory hold, that hold has ALREADY reserved
            // one unit for these exact nights. Adopt it instead of allocating a second unit,
            // otherwise every hold-based booking would consume two rooms.
            var liveHold = string.IsNullOrWhiteSpace(req.HoldToken)
                ? null
                : await _db.ReservationHolds.FirstOrDefaultAsync(h => h.HoldToken == req.HoldToken
                    && !h.IsReleased && h.ExpiresUtc > DateTime.UtcNow, ct);

            var holdCoversStay = liveHold is not null
                && liveHold.RoomTypeId == roomType.Id
                && liveHold.CheckInDate == req.CheckIn
                && liveHold.CheckOutDate == req.CheckOut;

            var allocated = holdCoversStay
                || await _availability.TryAllocateAsync(roomType.Id, req.CheckIn, req.CheckOut, 1, ct);
            if (!allocated)
            {
                await tx.RollbackAsync(ct);
                var alternatives = await _availability.SuggestAlternativeDatesAsync(roomType.Id, req.CheckIn, nights, ct);
                var hint = alternatives.Count > 0
                    ? $" Nearest available check-in: {string.Join(", ", alternatives.Select(d => d.ToString("dd MMM")))}."
                    : "";
                return ServiceResult<Reservation>.Fail(
                    $"Sorry — the last {roomType.Name} was just taken for those dates.{hint}", "SOLD_OUT");
            }

            var reservation = new Reservation
            {
                ConfirmationNumber = await GenerateConfirmationNumberAsync(ct),
                GuestId = null,
                GuestFirstName = req.FirstName.Trim(),
                GuestLastName = req.LastName.Trim(),
                GuestEmail = req.Email.Trim(),
                GuestPhone = req.Phone.Trim(),
                GuestCountry = req.Country,
                RoomTypeId = roomType.Id,
                CheckInDate = req.CheckIn,
                CheckOutDate = req.CheckOut,
                Adults = req.Adults,
                Children = req.Children,
                SpecialRequests = req.SpecialRequests,
                BookingSource = req.Source,
                Status = ReservationStatus.Held,
                PaymentStatus = PaymentStatus.Unpaid,
                NightlyRateSnapshot = quote.AverageNightlyRate,
                TaxRateSnapshot = quote.TaxRate,
                ServiceChargeRateSnapshot = quote.ServiceChargeRate,
                DepositRateSnapshot = quote.DepositRate,
                CancellationPolicySnapshot = settings.CancellationPolicyText,
                CancellationCutoffHoursSnapshot = settings.CancellationCutoffHours,
                RoomSubtotal = quote.RoomSubtotal,
                TaxAmount = quote.TaxAmount,
                ServiceChargeAmount = quote.ServiceChargeAmount,
                TotalAmount = quote.Total,
                AmountPaid = 0,
                Currency = settings.Currency,
                Nights = quote.NightCount,
                CreatedUtc = DateTime.UtcNow,
                CreatedByUserId = req.CreatedByUserId,
                Notes = req.Notes
            };

            foreach (var n in quote.Nights)
            {
                reservation.RateSnapshots.Add(new ReservationRateSnapshot
                {
                    Night = n.Night,
                    NightlyRate = n.Rate,
                    RateSource = n.Source,
                    SeasonalRateId = n.SeasonalRateId
                });
            }

            // Link to an existing guest profile when the booker is signed in.
            if (!string.IsNullOrEmpty(req.GuestUserId))
            {
                var guest = await _db.Guests.FirstOrDefaultAsync(g => g.UserId == req.GuestUserId, ct);
                if (guest is not null) reservation.GuestId = guest.Id;
            }

            _db.Reservations.Add(reservation);
            await _db.SaveChangesAsync(ct);

            // Consume the hold that led to this booking.
            if (!string.IsNullOrWhiteSpace(req.HoldToken))
            {
                var hold = await _db.ReservationHolds.FirstOrDefaultAsync(h => h.HoldToken == req.HoldToken, ct);
                if (hold is not null)
                {
                    hold.IsReleased = true;
                    hold.ReleasedUtc = DateTime.UtcNow;
                    hold.ReservationId = reservation.Id;
                }
            }

            if (!string.IsNullOrWhiteSpace(req.IdempotencyKey))
            {
                _db.IdempotencyKeys.Add(new IdempotencyKey
                {
                    Key = req.IdempotencyKey,
                    Scope = "reservation",
                    ResponseJson = reservation.Id.ToString(),
                    StatusCode = 201,
                    ExpiresUtc = DateTime.UtcNow.AddDays(7)
                });
            }

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            await _audit.LogAsync(AuditAction.Create, "Reservation", reservation.Id.ToString(),
                null, new { reservation.ConfirmationNumber, reservation.TotalAmount, Status = reservation.Status.ToString() },
                ct: ct);

            return ServiceResult<Reservation>.Ok(reservation);
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(ct);
            _log.LogError(ex, "Reservation creation failed for room type {RoomTypeId}", req.RoomTypeId);
            return ServiceResult<Reservation>.Fail("We could not complete the booking. Please try again.", "SERVER_ERROR");
        }
    }

    public async Task<ServiceResult<Reservation>> ConfirmAsync(int reservationId, string? userId, CancellationToken ct = default)
    {
        var r = await _db.Reservations.FirstOrDefaultAsync(x => x.Id == reservationId, ct);
        if (r is null) return ServiceResult<Reservation>.Fail("Reservation not found.", "NOT_FOUND");

        // Only a Held or PendingPayment reservation may be confirmed.
        if (r.Status is not (ReservationStatus.Held or ReservationStatus.PendingPayment))
            return ServiceResult<Reservation>.Fail($"A {r.Status} reservation cannot be confirmed.", "INVALID_TRANSITION");

        r.Status = ReservationStatus.Confirmed;
        r.ConfirmedUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(AuditAction.Update, "Reservation", r.Id.ToString(),
            new { Status = ReservationStatus.Held.ToString() },
            new { Status = r.Status.ToString(), r.ConfirmationNumber }, userId: userId, ct: ct);

        return ServiceResult<Reservation>.Ok(r);
    }

    public async Task<ServiceResult<CancellationQuote>> QuoteCancellationAsync(int reservationId, CancellationToken ct = default)
    {
        var r = await _db.Reservations.FirstOrDefaultAsync(x => x.Id == reservationId, ct);
        if (r is null) return ServiceResult<CancellationQuote>.Fail("Reservation not found.", "NOT_FOUND");

        var settings = await _settings.GetAsync(ct);
        var checkInAt = r.CheckInDate.ToDateTime(new TimeOnly(14, 0));
        var hours = (int)Math.Floor((checkInAt - DateTime.UtcNow).TotalHours);
        var cutoff = r.CancellationCutoffHoursSnapshot > 0 ? r.CancellationCutoffHoursSnapshot : settings.CancellationCutoffHours;

        var free = hours >= cutoff;
        var fee = 0m;
        if (!free)
        {
            // Late cancellation charges the configured number of nights (default: first night).
            var nights = Math.Max(1, settings.LateCancellationChargeNights);
            fee = Math.Round(r.NightlyRateSnapshot * nights, 2);
            fee = Math.Min(fee, r.TotalAmount);
        }

        var refund = Math.Max(0, Math.Round(r.AmountPaid - fee, 2));

        return ServiceResult<CancellationQuote>.Ok(new CancellationQuote(
            r.TotalAmount, r.AmountPaid, fee, refund, free, hours,
            r.CancellationPolicySnapshot));
    }

    public async Task<ServiceResult<Reservation>> CancelAsync(int reservationId, string reason, string? userId,
        bool isStaff, bool waiveFee, string? overrideReason, CancellationToken ct = default)
    {
        var r = await _db.Reservations.FirstOrDefaultAsync(x => x.Id == reservationId, ct);
        if (r is null) return ServiceResult<Reservation>.Fail("Reservation not found.", "NOT_FOUND");

        if (r.Status is ReservationStatus.Cancelled)
            return ServiceResult<Reservation>.Fail("This reservation is already cancelled.", "ALREADY_CANCELLED");
        if (r.Status is ReservationStatus.CheckedOut)
            return ServiceResult<Reservation>.Fail("A completed stay cannot be cancelled.", "INVALID_STATE");
        if (r.Status is ReservationStatus.CheckedIn)
            return ServiceResult<Reservation>.Fail("A guest who has checked in cannot cancel online — please contact the front desk.", "INVALID_STATE");

        var quoteResult = await QuoteCancellationAsync(reservationId, ct);
        if (!quoteResult.Success || quoteResult.Data is null)
            return ServiceResult<Reservation>.Fail(quoteResult.Error ?? "Could not calculate cancellation.", quoteResult.ErrorCode);

        var quote = quoteResult.Data;
        var fee = waiveFee ? 0m : quote.CancellationFee;

        if (waiveFee && !isStaff)
            return ServiceResult<Reservation>.Fail("Fee waivers require staff authorization.", "FORBIDDEN");

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            var oldStatus = r.Status;
            r.Status = ReservationStatus.Cancelled;
            r.CancelledUtc = DateTime.UtcNow;
            r.CancellationReason = reason;
            r.CancellationFee = fee;
            r.CancelledByUserId = userId;

            // Release inventory immediately.
            await _availability.ReleaseAsync(r.RoomTypeId, r.CheckInDate, r.CheckOutDate, 1, ct);

            var refundAmount = Math.Max(0, Math.Round(r.AmountPaid - fee, 2));
            if (refundAmount > 0)
            {
                _db.Refunds.Add(new Refund
                {
                    ReservationId = r.Id,
                    RefundReference = $"RF-{DateTime.UtcNow:yyMMdd}-{Random.Shared.Next(100000, 999999)}",
                    Amount = refundAmount,
                    FeeWithheld = fee,
                    Status = RefundStatus.Pending,
                    Reason = reason,
                    CreatedUtc = DateTime.UtcNow
                });
                r.PaymentStatus = r.AmountPaid > 0 ? PaymentStatus.RefundPending : r.PaymentStatus;
            }

            if (r.AssignedRoomId.HasValue)
            {
                var assignment = await _db.RoomAssignments
                    .Where(a => a.ReservationId == r.Id && a.ReleasedUtc == null)
                    .FirstOrDefaultAsync(ct);
                if (assignment is not null) assignment.ReleasedUtc = DateTime.UtcNow;
            }

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            await _audit.LogAsync(AuditAction.Cancel, "Reservation", r.Id.ToString(),
                new { Status = oldStatus.ToString() },
                new { Status = r.Status.ToString(), Fee = fee, Refund = refundAmount },
                overrideReason ?? reason, ct: ct);

            await _notifications.QueueAsync(NotificationEvent.BookingCancellation, r, ct: ct);

            return ServiceResult<Reservation>.Ok(r);
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(ct);
            _log.LogError(ex, "Cancellation failed for reservation {Id}", reservationId);
            return ServiceResult<Reservation>.Fail("Cancellation could not be completed.", "SERVER_ERROR");
        }
    }

    public async Task<ServiceResult<Reservation>> ModifyDatesAsync(int reservationId, DateOnly newCheckIn, DateOnly newCheckOut,
        string? reason, string? userId, bool isStaff, CancellationToken ct = default)
    {
        var r = await _db.Reservations.Include(x => x.RoomType).ThenInclude(t => t.SeasonalRates)
            .FirstOrDefaultAsync(x => x.Id == reservationId, ct);
        if (r is null) return ServiceResult<Reservation>.Fail("Reservation not found.", "NOT_FOUND");

        if (r.Status is not (ReservationStatus.Confirmed or ReservationStatus.PendingPayment or ReservationStatus.Held))
            return ServiceResult<Reservation>.Fail("Only an active, not-yet-arrived reservation can be modified.", "INVALID_STATE");

        var settings = await _settings.GetAsync(ct);
        var hours = (r.CheckInDate.ToDateTime(new TimeOnly(14, 0)) - DateTime.UtcNow).TotalHours;
        if (!isStaff && hours < settings.ModificationCutoffHours)
            return ServiceResult<Reservation>.Fail(
                $"Date changes are not permitted within {settings.ModificationCutoffHours} hours of arrival. Please contact the hotel.", "CUTOFF");

        if (newCheckOut <= newCheckIn)
            return ServiceResult<Reservation>.Fail("Check-out must be after check-in.", "INVALID_DATES");

        var nights = newCheckOut.DayNumber - newCheckIn.DayNumber;
        if (nights > settings.MaxStayNights)
            return ServiceResult<Reservation>.Fail($"Maximum stay is {settings.MaxStayNights} nights.", "MAX_STAY");

        var quote = _pricing.Quote(r.RoomType, r.RoomType.SeasonalRates, newCheckIn, newCheckOut,
            r.TaxRateSnapshot, r.ServiceChargeRateSnapshot, r.DepositRateSnapshot);

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            // Release the old nights, then try to take the new ones.
            await _availability.ReleaseAsync(r.RoomTypeId, r.CheckInDate, r.CheckOutDate, 1, ct);
            var allocated = await _availability.TryAllocateAsync(r.RoomTypeId, newCheckIn, newCheckOut, 1, ct);
            if (!allocated)
            {
                // Put the original allocation back so the guest keeps their booking.
                await _availability.TryAllocateAsync(r.RoomTypeId, r.CheckInDate, r.CheckOutDate, 1, ct);
                await tx.RollbackAsync(ct);
                return ServiceResult<Reservation>.Fail("The new dates are not available. Your original booking is unchanged.", "SOLD_OUT");
            }

            var oldIn = r.CheckInDate;
            var oldOut = r.CheckOutDate;
            var oldTotal = r.TotalAmount;

            r.CheckInDate = newCheckIn;
            r.CheckOutDate = newCheckOut;
            r.Nights = quote.NightCount;
            r.RoomSubtotal = quote.RoomSubtotal;
            r.TaxAmount = quote.TaxAmount;
            r.ServiceChargeAmount = quote.ServiceChargeAmount;
            r.TotalAmount = quote.Total;
            r.NightlyRateSnapshot = quote.AverageNightlyRate;

            _db.ReservationRateSnapshots.RemoveRange(
                await _db.ReservationRateSnapshots.Where(s => s.ReservationId == r.Id).ToListAsync(ct));
            foreach (var n in quote.Nights)
            {
                _db.ReservationRateSnapshots.Add(new ReservationRateSnapshot
                {
                    ReservationId = r.Id,
                    Night = n.Night,
                    NightlyRate = n.Rate,
                    RateSource = n.Source,
                    SeasonalRateId = n.SeasonalRateId
                });
            }

            var diff = Math.Round(quote.Total - oldTotal, 2);
            _db.ReservationModifications.Add(new ReservationModification
            {
                ReservationId = r.Id,
                OldCheckIn = oldIn,
                OldCheckOut = oldOut,
                NewCheckIn = newCheckIn,
                NewCheckOut = newCheckOut,
                OldTotal = oldTotal,
                NewTotal = quote.Total,
                PriceDifference = diff,
                Reason = reason,
                ChangedByUserId = userId,
                ChangedUtc = DateTime.UtcNow
            });

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            await _audit.LogAsync(AuditAction.Update, "Reservation", r.Id.ToString(),
                new { CheckIn = oldIn, CheckOut = oldOut, Total = oldTotal },
                new { CheckIn = newCheckIn, CheckOut = newCheckOut, Total = quote.Total, Difference = diff },
                reason, ct: ct);

            await _notifications.QueueAsync(NotificationEvent.DateModification, r, ct: ct);

            return ServiceResult<Reservation>.Ok(r);
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(ct);
            _log.LogError(ex, "Modification failed for reservation {Id}", reservationId);
            return ServiceResult<Reservation>.Fail("The change could not be saved.", "SERVER_ERROR");
        }
    }

    public async Task<ServiceResult<Reservation>> MarkNoShowAsync(int reservationId, string? userId, CancellationToken ct = default)
    {
        var r = await _db.Reservations.FirstOrDefaultAsync(x => x.Id == reservationId, ct);
        if (r is null) return ServiceResult<Reservation>.Fail("Reservation not found.", "NOT_FOUND");
        if (r.Status != ReservationStatus.Confirmed)
            return ServiceResult<Reservation>.Fail("Only a confirmed reservation can be marked as a no-show.", "INVALID_STATE");

        var settings = await _settings.GetAsync(ct);
        r.Status = ReservationStatus.NoShow;
        r.CancellationFee = settings.NoShowChargeFullStay ? r.TotalAmount : r.NightlyRateSnapshot;
        r.CancelledUtc = DateTime.UtcNow;
        r.CancellationReason = "Guest did not arrive (no-show).";

        await _availability.ReleaseAsync(r.RoomTypeId, r.CheckInDate, r.CheckOutDate, 1, ct);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(AuditAction.Update, "Reservation", r.Id.ToString(),
            new { Status = "Confirmed" }, new { Status = "NoShow", Fee = r.CancellationFee }, ct: ct);

        return ServiceResult<Reservation>.Ok(r);
    }
}
