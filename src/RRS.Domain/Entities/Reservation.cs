namespace RRS.Domain.Entities;

public class Reservation
{
    public int Id { get; set; }
    public string ConfirmationNumber { get; set; } = string.Empty;

    public int? GuestId { get; set; }
    public Guest? Guest { get; set; }

    // Contact details are snapshotted so a reservation survives guest profile edits.
    public string GuestFirstName { get; set; } = string.Empty;
    public string GuestLastName { get; set; } = string.Empty;
    public string GuestEmail { get; set; } = string.Empty;
    public string GuestPhone { get; set; } = string.Empty;
    public string? GuestCountry { get; set; }

    public int RoomTypeId { get; set; }
    public RoomType RoomType { get; set; } = null!;

    public int? AssignedRoomId { get; set; }
    public Room? AssignedRoom { get; set; }

    public DateOnly CheckInDate { get; set; }
    public DateOnly CheckOutDate { get; set; }
    public int Adults { get; set; }
    public int Children { get; set; }
    public string? SpecialRequests { get; set; }

    public BookingSource BookingSource { get; set; }
    public ReservationStatus Status { get; set; } = ReservationStatus.Held;
    public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.Unpaid;

    public decimal NightlyRateSnapshot { get; set; }
    public decimal TaxRateSnapshot { get; set; }
    public decimal ServiceChargeRateSnapshot { get; set; }
    public decimal DepositRateSnapshot { get; set; }
    public string CancellationPolicySnapshot { get; set; } = string.Empty;
    public int CancellationCutoffHoursSnapshot { get; set; }

    public decimal RoomSubtotal { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal ServiceChargeAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal AmountPaid { get; set; }
    public decimal RefundedAmount { get; set; }
    public decimal OutstandingBalance => Math.Round(TotalAmount - AmountPaid, 2);

    public string Currency { get; set; } = "USD";
    public int Nights { get; set; }

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public string? CreatedByUserId { get; set; }
    public DateTime? ConfirmedUtc { get; set; }
    public DateTime? CancelledUtc { get; set; }
    public string? CancellationReason { get; set; }
    public decimal CancellationFee { get; set; }
    public string? CancelledByUserId { get; set; }
    public DateTime? CheckedInUtc { get; set; }
    public DateTime? CheckedOutUtc { get; set; }
    public string? CheckedInByUserId { get; set; }
    public string? CheckedOutByUserId { get; set; }
    public string? IdVerifiedByUserId { get; set; }
    public string? IdDocumentType { get; set; }
    public string? IdDocumentNumber { get; set; }
    public string? OverrideReason { get; set; }
    public string? Notes { get; set; }

    public ICollection<ReservationGuest> AdditionalGuests { get; set; } = new List<ReservationGuest>();
    public ICollection<Payment> Payments { get; set; } = new List<Payment>();
    public ICollection<Refund> Refunds { get; set; } = new List<Refund>();
    public ICollection<ReservationRateSnapshot> RateSnapshots { get; set; } = new List<ReservationRateSnapshot>();
    public ICollection<ReservationModification> Modifications { get; set; } = new List<ReservationModification>();
    public ICollection<RoomAssignment> RoomAssignments { get; set; } = new List<RoomAssignment>();
    public ICollection<CheckInRecord> CheckInRecords { get; set; } = new List<CheckInRecord>();
    public ICollection<CheckOutRecord> CheckOutRecords { get; set; } = new List<CheckOutRecord>();

    public bool IsActive => Status is ReservationStatus.Held or ReservationStatus.PendingPayment
        or ReservationStatus.Confirmed or ReservationStatus.CheckedIn;

    public bool IsOccupying => Status is ReservationStatus.Confirmed or ReservationStatus.CheckedIn;
}

public class ReservationGuest
{
    public int Id { get; set; }
    public int ReservationId { get; set; }
    public Reservation Reservation { get; set; } = null!;
    public string FullName { get; set; } = string.Empty;
    public bool IsAdult { get; set; } = true;
    public int? Age { get; set; }
}

public class ReservationRateSnapshot
{
    public int Id { get; set; }
    public int ReservationId { get; set; }
    public Reservation Reservation { get; set; } = null!;
    public DateOnly Night { get; set; }
    public decimal NightlyRate { get; set; }
    public string? RateSource { get; set; }
    public int? SeasonalRateId { get; set; }
}

public class ReservationModification
{
    public long Id { get; set; }
    public int ReservationId { get; set; }
    public Reservation Reservation { get; set; } = null!;
    public DateOnly OldCheckIn { get; set; }
    public DateOnly OldCheckOut { get; set; }
    public DateOnly NewCheckIn { get; set; }
    public DateOnly NewCheckOut { get; set; }
    public decimal OldTotal { get; set; }
    public decimal NewTotal { get; set; }
    public decimal PriceDifference { get; set; }
    public string? Reason { get; set; }
    public string? ChangedByUserId { get; set; }
    public DateTime ChangedUtc { get; set; } = DateTime.UtcNow;
}

public class ReservationHold
{
    public int Id { get; set; }
    public string HoldToken { get; set; } = string.Empty;
    public int RoomTypeId { get; set; }
    public RoomType RoomType { get; set; } = null!;
    public DateOnly CheckInDate { get; set; }
    public DateOnly CheckOutDate { get; set; }
    public int Quantity { get; set; } = 1;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresUtc { get; set; }
    public bool IsReleased { get; set; }
    public DateTime? ReleasedUtc { get; set; }
    public int? ReservationId { get; set; }
    public Reservation? Reservation { get; set; }
    public string? SessionKey { get; set; }

    public bool IsLive => !IsReleased && ExpiresUtc > DateTime.UtcNow;
}

public class RoomAssignment
{
    public long Id { get; set; }
    public int ReservationId { get; set; }
    public Reservation Reservation { get; set; } = null!;
    public int RoomId { get; set; }
    public Room Room { get; set; } = null!;
    public DateTime AssignedUtc { get; set; } = DateTime.UtcNow;
    public string? AssignedByUserId { get; set; }
    public DateTime? ReleasedUtc { get; set; }
    public string? Reason { get; set; }
}

public class CheckInRecord
{
    public long Id { get; set; }
    public int ReservationId { get; set; }
    public Reservation Reservation { get; set; } = null!;
    public int RoomId { get; set; }
    public Room Room { get; set; } = null!;
    public string IdDocumentType { get; set; } = string.Empty;
    public string IdDocumentNumber { get; set; } = string.Empty;
    public bool IdVerified { get; set; }
    public string? VerifiedByUserId { get; set; }
    public DateTime CheckedInUtc { get; set; } = DateTime.UtcNow;
    public string? Notes { get; set; }
}

public class CheckOutRecord
{
    public long Id { get; set; }
    public int ReservationId { get; set; }
    public Reservation Reservation { get; set; } = null!;
    public int RoomId { get; set; }
    public Room Room { get; set; } = null!;
    public decimal OutstandingAtCheckout { get; set; }
    public bool OverrideApplied { get; set; }
    public string? OverrideReason { get; set; }
    public string? ApprovedByUserId { get; set; }
    public DateTime CheckedOutUtc { get; set; } = DateTime.UtcNow;
    public string? ProcessedByUserId { get; set; }
}
