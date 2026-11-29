namespace RRS.Domain;

/// <summary>
/// Pure, database-free implementation of the RRS business rules (FRD Section 3, BR-01..BR-18
/// and the status models in FRD Section 7). Keeping these rules in one place means the
/// reservation service, the front desk service and the automated tests all apply exactly the
/// same logic — there is no second copy that can drift.
/// </summary>
public static class ReservationPolicy
{
    /// <summary>BR-03: the check-out date is not an occupied night.</summary>
    public static int Nights(DateOnly checkIn, DateOnly checkOut) =>
        checkOut.DayNumber - checkIn.DayNumber;

    /// <summary>Every night actually occupied by a stay (check-out excluded).</summary>
    public static IEnumerable<DateOnly> OccupiedNights(DateOnly checkIn, DateOnly checkOut)
    {
        for (var night = checkIn; night < checkOut; night = night.AddDays(1))
            yield return night;
    }

    /// <summary>True when two stays share at least one occupied night.</summary>
    public static bool Overlaps(DateOnly aIn, DateOnly aOut, DateOnly bIn, DateOnly bOut) =>
        aIn < bOut && bIn < aOut;

    /// <summary>Statuses that hold inventory (FR-BKG-10 / BR-07).</summary>
    public static bool HoldsInventory(ReservationStatus status) => status is
        ReservationStatus.Held or
        ReservationStatus.PendingPayment or
        ReservationStatus.Confirmed or
        ReservationStatus.CheckedIn;

    /// <summary>
    /// FRD Section 7.1 — the only permitted reservation status transitions.
    /// Anything not listed here is rejected by the service and logged.
    /// </summary>
    public static bool CanTransition(ReservationStatus from, ReservationStatus to) => (from, to) switch
    {
        (ReservationStatus.Held, ReservationStatus.PendingPayment) => true,
        (ReservationStatus.Held, ReservationStatus.Confirmed) => true,
        (ReservationStatus.Held, ReservationStatus.Cancelled) => true,
        (ReservationStatus.PendingPayment, ReservationStatus.Confirmed) => true,
        (ReservationStatus.PendingPayment, ReservationStatus.Cancelled) => true,
        (ReservationStatus.Confirmed, ReservationStatus.CheckedIn) => true,
        (ReservationStatus.Confirmed, ReservationStatus.Cancelled) => true,
        (ReservationStatus.Confirmed, ReservationStatus.NoShow) => true,
        (ReservationStatus.CheckedIn, ReservationStatus.CheckedOut) => true,
        _ => false
    };

    /// <summary>
    /// FRD Section 7.2 — the only permitted room status transitions.
    /// </summary>
    public static bool CanTransition(RoomStatus from, RoomStatus to) => (from, to) switch
    {
        (RoomStatus.Clean, RoomStatus.Occupied) => true,
        (RoomStatus.Occupied, RoomStatus.Dirty) => true,
        (RoomStatus.Dirty, RoomStatus.Clean) => true,
        (RoomStatus.Clean, RoomStatus.OutOfService) => true,
        (RoomStatus.Dirty, RoomStatus.OutOfService) => true,
        (RoomStatus.OutOfService, RoomStatus.Dirty) => true,
        _ => false
    };

    /// <summary>
    /// FR-SRC-02 / BR-18 — validates a requested stay against the configured policy window.
    /// Returns an error code and message, or null when the stay is acceptable.
    /// </summary>
    public static (string Code, string Message)? ValidateStay(
        DateOnly checkIn, DateOnly checkOut, DateOnly today, int maxNights, int maxAdvanceDays)
    {
        if (checkIn < today)
            return ("PAST_DATE", "Check-in date cannot be in the past.");

        if (checkOut <= checkIn)
            return ("INVALID_DATES", "Check-out date must be after check-in date.");

        var nights = Nights(checkIn, checkOut);
        if (nights > maxNights)
            return ("STAY_TOO_LONG", $"Stays are limited to {maxNights} nights.");

        if (checkIn > today.AddDays(maxAdvanceDays))
            return ("TOO_FAR_AHEAD", $"Bookings are limited to {maxAdvanceDays} days ahead.");

        return null;
    }

    /// <summary>BR-04 — guest counts must fit the room type's capacity.</summary>
    public static bool FitsCapacity(int adults, int children, int maxAdults, int maxChildren) =>
        adults >= 1 && children >= 0 && adults <= maxAdults && children <= maxChildren;

    /// <summary>
    /// BR-11 — cancellation fee and refund, computed from the reservation's own policy
    /// snapshot so a later settings change cannot alter an existing booking.
    /// </summary>
    public static CancellationOutcome QuoteCancellation(
        decimal totalAmount,
        decimal amountPaid,
        decimal nightlyRate,
        DateOnly checkIn,
        DateTime nowUtc,
        int cutoffHours,
        int lateChargeNights,
        TimeOnly checkInTime)
    {
        var checkInAt = checkIn.ToDateTime(checkInTime);
        var hoursToArrival = (int)Math.Floor((checkInAt - nowUtc).TotalHours);
        var free = hoursToArrival >= cutoffHours;

        var fee = 0m;
        if (!free)
        {
            var nights = Math.Max(1, lateChargeNights);
            fee = Math.Round(nightlyRate * nights, 2, MidpointRounding.AwayFromZero);
            fee = Math.Min(fee, totalAmount);
        }

        var refund = Math.Max(0m, Math.Round(amountPaid - fee, 2, MidpointRounding.AwayFromZero));
        return new CancellationOutcome(totalAmount, amountPaid, fee, refund, free, hoursToArrival);
    }

    /// <summary>BR-11 — a no-show is charged the full stay (or the first night if configured).</summary>
    public static decimal NoShowFee(decimal totalAmount, decimal nightlyRate, bool chargeFullStay) =>
        chargeFullStay ? totalAmount : Math.Min(nightlyRate, totalAmount);

    /// <summary>
    /// BR-12 — a date change is allowed only up to the configured cutoff before arrival.
    /// </summary>
    public static bool CanModifyDates(DateOnly checkIn, DateTime nowUtc, int cutoffHours, TimeOnly checkInTime)
    {
        var checkInAt = checkIn.ToDateTime(checkInTime);
        return (checkInAt - nowUtc).TotalHours >= cutoffHours;
    }

    /// <summary>
    /// BR-14 — a room may be assigned at check-in only when it matches the reserved type,
    /// is Clean, and is neither Occupied nor Out of Service.
    /// </summary>
    public static bool IsAssignable(RoomStatus status, int roomTypeId, int reservedRoomTypeId) =>
        status == RoomStatus.Clean && roomTypeId == reservedRoomTypeId;

    /// <summary>FR-BKG-06 — confirmation number format RRS-YYMMDD-XXXXXX.</summary>
    public static string BuildConfirmationNumber(DateOnly bookingDate, string randomSuffix) =>
        $"RRS-{bookingDate:yyMMdd}-{randomSuffix}";

    public static bool IsValidConfirmationNumber(string? value) =>
        !string.IsNullOrWhiteSpace(value) &&
        System.Text.RegularExpressions.Regex.IsMatch(value, @"^RRS-\d{6}-[A-Z0-9]{6}$");
}

public sealed record CancellationOutcome(
    decimal TotalAmount,
    decimal AmountPaid,
    decimal CancellationFee,
    decimal RefundAmount,
    bool IsFreeCancellation,
    int HoursToArrival);
