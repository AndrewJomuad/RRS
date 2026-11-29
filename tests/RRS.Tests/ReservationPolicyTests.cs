using RRS.Domain;

namespace RRS.Tests;

/// <summary>
/// Unit tests for the business rules in <see cref="ReservationPolicy"/>.
/// These need no database at all, so they run anywhere .NET 8 runs.
/// </summary>
public class ReservationPolicyTests
{
    private static readonly DateOnly Today = new DateOnly(2026, 11, 29);
    private static readonly TimeOnly CheckInTime = new(14, 0);

    // ---------- BR-03: check-out date is not an occupied night ----------

    [Fact]
    public void Nights_excludes_the_checkout_date()
    {
        Assert.Equal(2, ReservationPolicy.Nights(new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 12)));
    }

    [Fact]
    public void OccupiedNights_are_checkin_through_the_night_before_checkout()
    {
        var nights = ReservationPolicy.OccupiedNights(new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 13)).ToList();
        Assert.Equal(3, nights.Count);
        Assert.Equal(new DateOnly(2027, 1, 10), nights[0]);
        Assert.Equal(new DateOnly(2027, 1, 12), nights[^1]);
        Assert.DoesNotContain(new DateOnly(2027, 1, 13), nights);
    }

    [Fact]
    public void Back_to_back_stays_do_not_overlap()
    {
        // 10-12 Jan and 12-14 Jan share no occupied night.
        Assert.False(ReservationPolicy.Overlaps(
            new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 12),
            new DateOnly(2027, 1, 12), new DateOnly(2027, 1, 14)));
    }

    [Fact]
    public void Stays_sharing_a_night_overlap()
    {
        Assert.True(ReservationPolicy.Overlaps(
            new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 14),
            new DateOnly(2027, 1, 13), new DateOnly(2027, 1, 16)));
    }

    // ---------- FR-SRC-02 / BR-18: stay validation ----------

    [Fact]
    public void Past_checkin_is_rejected()
    {
        var err = ReservationPolicy.ValidateStay(Today.AddDays(-1), Today.AddDays(1), Today, 30, 365);
        Assert.NotNull(err);
        Assert.Equal("PAST_DATE", err!.Value.Code);
    }

    [Fact]
    public void Checkout_before_checkin_is_rejected()
    {
        var err = ReservationPolicy.ValidateStay(Today.AddDays(5), Today.AddDays(3), Today, 30, 365);
        Assert.NotNull(err);
        Assert.Equal("INVALID_DATES", err!.Value.Code);
    }

    [Fact]
    public void Stay_longer_than_the_maximum_is_rejected()
    {
        var err = ReservationPolicy.ValidateStay(Today.AddDays(1), Today.AddDays(45), Today, 30, 365);
        Assert.NotNull(err);
        Assert.Equal("STAY_TOO_LONG", err!.Value.Code);
    }

    [Fact]
    public void Booking_beyond_the_advance_window_is_rejected()
    {
        var err = ReservationPolicy.ValidateStay(Today.AddDays(400), Today.AddDays(402), Today, 30, 365);
        Assert.NotNull(err);
        Assert.Equal("TOO_FAR_AHEAD", err!.Value.Code);
    }

    [Fact]
    public void A_valid_stay_passes_validation()
    {
        Assert.Null(ReservationPolicy.ValidateStay(Today.AddDays(10), Today.AddDays(13), Today, 30, 365));
    }

    [Fact]
    public void Exactly_the_maximum_stay_length_is_allowed()
    {
        Assert.Null(ReservationPolicy.ValidateStay(Today.AddDays(1), Today.AddDays(31), Today, 30, 365));
    }

    // ---------- BR-04: capacity ----------

    [Theory]
    [InlineData(2, 0, 2, 1, true)]
    [InlineData(2, 1, 2, 1, true)]
    [InlineData(3, 0, 2, 1, false)]
    [InlineData(2, 2, 2, 1, false)]
    [InlineData(0, 0, 2, 1, false)]
    public void Capacity_is_enforced(int adults, int children, int maxAdults, int maxChildren, bool expected)
    {
        Assert.Equal(expected, ReservationPolicy.FitsCapacity(adults, children, maxAdults, maxChildren));
    }

    // ---------- FRD 7.1: reservation status transitions ----------

    [Theory]
    [InlineData(ReservationStatus.Held, ReservationStatus.Confirmed, true)]
    [InlineData(ReservationStatus.Held, ReservationStatus.PendingPayment, true)]
    [InlineData(ReservationStatus.PendingPayment, ReservationStatus.Confirmed, true)]
    [InlineData(ReservationStatus.Confirmed, ReservationStatus.CheckedIn, true)]
    [InlineData(ReservationStatus.Confirmed, ReservationStatus.Cancelled, true)]
    [InlineData(ReservationStatus.Confirmed, ReservationStatus.NoShow, true)]
    [InlineData(ReservationStatus.CheckedIn, ReservationStatus.CheckedOut, true)]
    [InlineData(ReservationStatus.CheckedOut, ReservationStatus.Cancelled, false)]
    [InlineData(ReservationStatus.Cancelled, ReservationStatus.Confirmed, false)]
    [InlineData(ReservationStatus.CheckedIn, ReservationStatus.Cancelled, false)]
    [InlineData(ReservationStatus.Held, ReservationStatus.CheckedIn, false)]
    public void Reservation_transitions_follow_the_status_model(ReservationStatus from, ReservationStatus to, bool allowed)
    {
        Assert.Equal(allowed, ReservationPolicy.CanTransition(from, to));
    }

    // ---------- FRD 7.2: room status transitions ----------

    [Theory]
    [InlineData(RoomStatus.Clean, RoomStatus.Occupied, true)]
    [InlineData(RoomStatus.Occupied, RoomStatus.Dirty, true)]
    [InlineData(RoomStatus.Dirty, RoomStatus.Clean, true)]
    [InlineData(RoomStatus.Clean, RoomStatus.OutOfService, true)]
    [InlineData(RoomStatus.OutOfService, RoomStatus.Dirty, true)]
    [InlineData(RoomStatus.Occupied, RoomStatus.Clean, false)]
    [InlineData(RoomStatus.OutOfService, RoomStatus.Occupied, false)]
    [InlineData(RoomStatus.Dirty, RoomStatus.Occupied, false)]
    public void Room_transitions_follow_the_status_model(RoomStatus from, RoomStatus to, bool allowed)
    {
        Assert.Equal(allowed, ReservationPolicy.CanTransition(from, to));
    }

    // ---------- BR-07: which statuses hold inventory ----------

    [Theory]
    [InlineData(ReservationStatus.Held, true)]
    [InlineData(ReservationStatus.PendingPayment, true)]
    [InlineData(ReservationStatus.Confirmed, true)]
    [InlineData(ReservationStatus.CheckedIn, true)]
    [InlineData(ReservationStatus.CheckedOut, false)]
    [InlineData(ReservationStatus.Cancelled, false)]
    [InlineData(ReservationStatus.NoShow, false)]
    public void Only_active_statuses_hold_inventory(ReservationStatus status, bool holds)
    {
        Assert.Equal(holds, ReservationPolicy.HoldsInventory(status));
    }

    // ---------- BR-11: cancellation ----------

    [Fact]
    public void Cancelling_well_before_arrival_is_free()
    {
        var now = new DateTime(2026, 11, 29, 9, 0, 0, DateTimeKind.Utc);
        var outcome = ReservationPolicy.QuoteCancellation(
            totalAmount: 500m, amountPaid: 500m, nightlyRate: 200m,
            checkIn: new DateOnly(2026, 12, 20), nowUtc: now,
            cutoffHours: 48, lateChargeNights: 1, checkInTime: CheckInTime);

        Assert.True(outcome.IsFreeCancellation);
        Assert.Equal(0m, outcome.CancellationFee);
        Assert.Equal(500m, outcome.RefundAmount);
    }

    [Fact]
    public void Cancelling_inside_the_cutoff_charges_the_first_night()
    {
        var now = new DateTime(2026, 11, 29, 9, 0, 0, DateTimeKind.Utc);
        var outcome = ReservationPolicy.QuoteCancellation(
            totalAmount: 500m, amountPaid: 500m, nightlyRate: 200m,
            checkIn: new DateOnly(2026, 11, 30), nowUtc: now,
            cutoffHours: 48, lateChargeNights: 1, checkInTime: CheckInTime);

        Assert.False(outcome.IsFreeCancellation);
        Assert.Equal(200m, outcome.CancellationFee);
        Assert.Equal(300m, outcome.RefundAmount);
    }

    [Fact]
    public void Cancellation_fee_never_exceeds_the_amount_paid()
    {
        var now = new DateTime(2026, 11, 29, 9, 0, 0, DateTimeKind.Utc);
        var outcome = ReservationPolicy.QuoteCancellation(
            totalAmount: 500m, amountPaid: 0m, nightlyRate: 200m,
            checkIn: new DateOnly(2026, 11, 30), nowUtc: now,
            cutoffHours: 48, lateChargeNights: 1, checkInTime: CheckInTime);

        Assert.Equal(0m, outcome.RefundAmount);
        Assert.True(outcome.CancellationFee <= 500m);
    }

    [Fact]
    public void No_show_charges_the_full_stay_when_configured()
    {
        Assert.Equal(500m, ReservationPolicy.NoShowFee(500m, 200m, chargeFullStay: true));
        Assert.Equal(200m, ReservationPolicy.NoShowFee(500m, 200m, chargeFullStay: false));
    }

    // ---------- BR-12: modification window ----------

    [Fact]
    public void Date_change_is_allowed_outside_the_cutoff()
    {
        var now = new DateTime(2026, 11, 29, 9, 0, 0, DateTimeKind.Utc);
        Assert.True(ReservationPolicy.CanModifyDates(new DateOnly(2026, 12, 20), now, 48, CheckInTime));
    }

    [Fact]
    public void Date_change_is_blocked_inside_the_cutoff()
    {
        var now = new DateTime(2026, 11, 29, 9, 0, 0, DateTimeKind.Utc);
        Assert.False(ReservationPolicy.CanModifyDates(new DateOnly(2026, 11, 30), now, 48, CheckInTime));
    }

    // ---------- BR-14: room assignment ----------

    [Theory]
    [InlineData(RoomStatus.Clean, 1, 1, true)]
    [InlineData(RoomStatus.Dirty, 1, 1, false)]
    [InlineData(RoomStatus.Occupied, 1, 1, false)]
    [InlineData(RoomStatus.OutOfService, 1, 1, false)]
    [InlineData(RoomStatus.Clean, 2, 1, false)]
    public void Only_a_clean_room_of_the_reserved_type_is_assignable(
        RoomStatus status, int roomTypeId, int reservedTypeId, bool expected)
    {
        Assert.Equal(expected, ReservationPolicy.IsAssignable(status, roomTypeId, reservedTypeId));
    }

    // ---------- FR-BKG-06: confirmation number ----------

    [Fact]
    public void Confirmation_number_matches_the_required_format()
    {
        var number = ReservationPolicy.BuildConfirmationNumber(new DateOnly(2026, 11, 29), "A7K2Q9");
        Assert.Equal("RRS-261129-A7K2Q9", number);
        Assert.True(ReservationPolicy.IsValidConfirmationNumber(number));
    }

    [Theory]
    [InlineData("RRS-261129-A7K2Q9", true)]
    [InlineData("RRS-261129-A7K2Q", false)]
    [InlineData("RRS-261129-A7K2Q91", false)]
    [InlineData("rrs-261129-A7K2Q9", false)]
    [InlineData("RRS-2611-A7K2Q9", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Confirmation_number_validation_rejects_malformed_values(string? value, bool expected)
    {
        Assert.Equal(expected, ReservationPolicy.IsValidConfirmationNumber(value));
    }
}
