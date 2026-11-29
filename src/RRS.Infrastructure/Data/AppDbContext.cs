using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using RRS.Domain.Entities;

namespace RRS.Infrastructure.Data;

public class AppDbContext : IdentityDbContext<AppUser, AppRole, string>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Guest> Guests => Set<Guest>();
    public DbSet<LoginHistory> LoginHistories => Set<LoginHistory>();
    public DbSet<RoomType> RoomTypes => Set<RoomType>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<Amenity> Amenities => Set<Amenity>();
    public DbSet<RoomTypeAmenity> RoomTypeAmenities => Set<RoomTypeAmenity>();
    public DbSet<RoomPhoto> RoomPhotos => Set<RoomPhoto>();
    public DbSet<SeasonalRate> SeasonalRates => Set<SeasonalRate>();
    public DbSet<BlackoutDate> BlackoutDates => Set<BlackoutDate>();
    public DbSet<RoomStatusHistory> RoomStatusHistories => Set<RoomStatusHistory>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<ReservationGuest> ReservationGuests => Set<ReservationGuest>();
    public DbSet<ReservationRateSnapshot> ReservationRateSnapshots => Set<ReservationRateSnapshot>();
    public DbSet<ReservationModification> ReservationModifications => Set<ReservationModification>();
    public DbSet<ReservationHold> ReservationHolds => Set<ReservationHold>();
    public DbSet<RoomAssignment> RoomAssignments => Set<RoomAssignment>();
    public DbSet<CheckInRecord> CheckInRecords => Set<CheckInRecord>();
    public DbSet<CheckOutRecord> CheckOutRecords => Set<CheckOutRecord>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentTransaction> PaymentTransactions => Set<PaymentTransaction>();
    public DbSet<PaymentCallback> PaymentCallbacks => Set<PaymentCallback>();
    public DbSet<IdempotencyKey> IdempotencyKeys => Set<IdempotencyKey>();
    public DbSet<Refund> Refunds => Set<Refund>();
    public DbSet<NotificationTemplate> NotificationTemplates => Set<NotificationTemplate>();
    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<BackgroundJobRun> BackgroundJobRuns => Set<BackgroundJobRun>();
    public DbSet<ReconciliationRun> ReconciliationRuns => Set<ReconciliationRun>();
    public DbSet<RoomNightInventory> RoomNightInventories => Set<RoomNightInventory>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<AppUser>(e =>
        {
            e.Property(x => x.FullName).HasMaxLength(200).IsRequired();
            e.Property(x => x.Phone).HasMaxLength(40);
            e.HasIndex(x => x.IsActive);
        });

        b.Entity<AppRole>(e => e.Property(x => x.Description).HasMaxLength(300));

        b.Entity<Guest>(e =>
        {
            e.Property(x => x.FirstName).HasMaxLength(100).IsRequired();
            e.Property(x => x.LastName).HasMaxLength(100).IsRequired();
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
            e.Property(x => x.Phone).HasMaxLength(40).IsRequired();
            e.Property(x => x.Country).HasMaxLength(100);
            e.Property(x => x.Address).HasMaxLength(300);
            e.Property(x => x.City).HasMaxLength(100);
            e.Property(x => x.PostalCode).HasMaxLength(30);
            e.Property(x => x.IdDocumentType).HasMaxLength(50);
            e.Property(x => x.IdDocumentNumber).HasMaxLength(80);
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasIndex(x => x.Email);
            e.HasOne(x => x.User).WithOne(x => x.Guest)
                .HasForeignKey<Guest>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<LoginHistory>(e =>
        {
            e.Property(x => x.UserName).HasMaxLength(256).IsRequired();
            e.Property(x => x.IpAddress).HasMaxLength(64);
            e.Property(x => x.UserAgent).HasMaxLength(400);
            e.Property(x => x.FailureReason).HasMaxLength(300);
            e.HasIndex(x => x.TimestampUtc);
            e.HasIndex(x => x.UserName);
        });

        b.Entity<RoomType>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Slug).HasMaxLength(140).IsRequired();
            e.Property(x => x.ShortDescription).HasMaxLength(400).IsRequired();
            e.Property(x => x.Description).HasMaxLength(4000).IsRequired();
            e.Property(x => x.BedConfiguration).HasMaxLength(200).IsRequired();
            e.Property(x => x.BaseRate).HasPrecision(18, 2);
            e.HasIndex(x => x.Slug).IsUnique();
            e.HasIndex(x => x.Name).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("CK_RoomType_Rates", "[BaseRate] >= 0"));
            e.ToTable(t => t.HasCheckConstraint("CK_RoomType_Capacity", "[MaxAdults] >= 1 AND [MaxChildren] >= 0"));
        });

        b.Entity<Room>(e =>
        {
            e.Property(x => x.RoomNumber).HasMaxLength(20).IsRequired();
            e.Property(x => x.Notes).HasMaxLength(500);
            e.HasIndex(x => x.RoomNumber).IsUnique();
            e.HasIndex(x => new { x.RoomTypeId, x.IsActive });
            e.HasOne(x => x.RoomType).WithMany(x => x.Rooms)
                .HasForeignKey(x => x.RoomTypeId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Amenity>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Icon).HasMaxLength(60).IsRequired();
            e.Property(x => x.Category).HasMaxLength(60);
            e.HasIndex(x => x.Name).IsUnique();
        });

        b.Entity<RoomTypeAmenity>(e =>
        {
            e.HasKey(x => new { x.RoomTypeId, x.AmenityId });
            e.HasOne(x => x.RoomType).WithMany(x => x.RoomTypeAmenities)
                .HasForeignKey(x => x.RoomTypeId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Amenity).WithMany(x => x.RoomTypeAmenities)
                .HasForeignKey(x => x.AmenityId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<RoomPhoto>(e =>
        {
            e.Property(x => x.Url).HasMaxLength(600).IsRequired();
            e.Property(x => x.Caption).HasMaxLength(200);
            e.HasOne(x => x.RoomType).WithMany(x => x.Photos)
                .HasForeignKey(x => x.RoomTypeId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.RoomTypeId, x.SortOrder });
        });

        b.Entity<SeasonalRate>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.NightlyRate).HasPrecision(18, 2);
            e.HasOne(x => x.RoomType).WithMany(x => x.SeasonalRates)
                .HasForeignKey(x => x.RoomTypeId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.RoomTypeId, x.StartDate, x.EndDate });
            e.ToTable(t => t.HasCheckConstraint("CK_SeasonalRate_Range", "[EndDate] >= [StartDate]"));
            e.ToTable(t => t.HasCheckConstraint("CK_SeasonalRate_Amount", "[NightlyRate] >= 0"));
        });

        b.Entity<BlackoutDate>(e =>
        {
            e.Property(x => x.Reason).HasMaxLength(300).IsRequired();
            e.HasOne(x => x.RoomType).WithMany(x => x.BlackoutDates)
                .HasForeignKey(x => x.RoomTypeId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.StartDate, x.EndDate });
            e.ToTable(t => t.HasCheckConstraint("CK_Blackout_Range", "[EndDate] >= [StartDate]"));
        });

        b.Entity<RoomStatusHistory>(e =>
        {
            e.Property(x => x.Reason).HasMaxLength(300);
            e.HasOne(x => x.Room).WithMany(x => x.StatusHistory)
                .HasForeignKey(x => x.RoomId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.RoomId, x.ChangedUtc });
        });

        b.Entity<Reservation>(e =>
        {
            e.Property(x => x.ConfirmationNumber).HasMaxLength(30).IsRequired();
            e.HasIndex(x => x.ConfirmationNumber).IsUnique();

            e.Property(x => x.GuestFirstName).HasMaxLength(100).IsRequired();
            e.Property(x => x.GuestLastName).HasMaxLength(100).IsRequired();
            e.Property(x => x.GuestEmail).HasMaxLength(256).IsRequired();
            e.Property(x => x.GuestPhone).HasMaxLength(40).IsRequired();
            e.Property(x => x.GuestCountry).HasMaxLength(100);
            e.Property(x => x.SpecialRequests).HasMaxLength(1000);
            e.Property(x => x.CancellationPolicySnapshot).HasMaxLength(1000).IsRequired();
            e.Property(x => x.CancellationReason).HasMaxLength(500);
            e.Property(x => x.OverrideReason).HasMaxLength(500);
            e.Property(x => x.Notes).HasMaxLength(1000);
            e.Property(x => x.IdDocumentType).HasMaxLength(50);
            e.Property(x => x.IdDocumentNumber).HasMaxLength(80);
            e.Property(x => x.Currency).HasMaxLength(3).IsRequired();

            foreach (var p in new[]
            {
                nameof(Reservation.NightlyRateSnapshot), nameof(Reservation.TaxRateSnapshot),
                nameof(Reservation.ServiceChargeRateSnapshot), nameof(Reservation.DepositRateSnapshot),
                nameof(Reservation.RoomSubtotal), nameof(Reservation.TaxAmount),
                nameof(Reservation.ServiceChargeAmount), nameof(Reservation.TotalAmount),
                nameof(Reservation.AmountPaid), nameof(Reservation.RefundedAmount),
                nameof(Reservation.CancellationFee)
            })
            {
                e.Property(p).HasPrecision(18, 2);
            }

            e.Ignore(x => x.OutstandingBalance);
            e.Ignore(x => x.IsActive);
            e.Ignore(x => x.IsOccupying);

            e.HasOne(x => x.Guest).WithMany(x => x.Reservations)
                .HasForeignKey(x => x.GuestId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.RoomType).WithMany(x => x.Reservations)
                .HasForeignKey(x => x.RoomTypeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.AssignedRoom).WithMany(x => x.Reservations)
                .HasForeignKey(x => x.AssignedRoomId).OnDelete(DeleteBehavior.SetNull);

            e.HasIndex(x => new { x.Status, x.CheckInDate });
            e.HasIndex(x => new { x.RoomTypeId, x.CheckInDate, x.CheckOutDate });
            e.HasIndex(x => new { x.GuestId, x.CreatedUtc });
            e.HasIndex(x => x.CreatedUtc);
            e.HasIndex(x => x.AssignedRoomId);

            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Reservation_Dates", "[CheckOutDate] > [CheckInDate]");
                t.HasCheckConstraint("CK_Reservation_Guests", "[Adults] >= 1 AND [Children] >= 0");
                t.HasCheckConstraint("CK_Reservation_Amounts",
                    "[TotalAmount] >= 0 AND [AmountPaid] >= 0 AND [RefundedAmount] >= 0");
            });
        });

        b.Entity<ReservationGuest>(e =>
        {
            e.Property(x => x.FullName).HasMaxLength(200).IsRequired();
            e.HasOne(x => x.Reservation).WithMany(x => x.AdditionalGuests)
                .HasForeignKey(x => x.ReservationId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ReservationRateSnapshot>(e =>
        {
            e.Property(x => x.NightlyRate).HasPrecision(18, 2);
            e.Property(x => x.RateSource).HasMaxLength(60);
            e.HasOne(x => x.Reservation).WithMany(x => x.RateSnapshots)
                .HasForeignKey(x => x.ReservationId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.ReservationId, x.Night });
        });

        b.Entity<ReservationModification>(e =>
        {
            e.Property(x => x.Reason).HasMaxLength(500);
            e.Property(x => x.OldTotal).HasPrecision(18, 2);
            e.Property(x => x.NewTotal).HasPrecision(18, 2);
            e.Property(x => x.PriceDifference).HasPrecision(18, 2);
            e.HasOne(x => x.Reservation).WithMany(x => x.Modifications)
                .HasForeignKey(x => x.ReservationId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.ReservationId);
        });

        b.Entity<ReservationHold>(e =>
        {
            e.Property(x => x.HoldToken).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.HoldToken).IsUnique();
            e.HasIndex(x => new { x.IsReleased, x.ExpiresUtc });
            e.HasIndex(x => new { x.RoomTypeId, x.CheckInDate, x.CheckOutDate });
            e.HasOne(x => x.RoomType).WithMany()
                .HasForeignKey(x => x.RoomTypeId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Reservation).WithMany()
                .HasForeignKey(x => x.ReservationId).OnDelete(DeleteBehavior.SetNull);
            e.Ignore(x => x.IsLive);
        });

        b.Entity<RoomAssignment>(e =>
        {
            e.Property(x => x.Reason).HasMaxLength(300);
            e.HasOne(x => x.Reservation).WithMany(x => x.RoomAssignments)
                .HasForeignKey(x => x.ReservationId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Room).WithMany()
                .HasForeignKey(x => x.RoomId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.ReservationId, x.ReleasedUtc });
        });

        b.Entity<CheckInRecord>(e =>
        {
            e.Property(x => x.IdDocumentType).HasMaxLength(50).IsRequired();
            e.Property(x => x.IdDocumentNumber).HasMaxLength(80).IsRequired();
            e.Property(x => x.Notes).HasMaxLength(500);
            e.HasOne(x => x.Reservation).WithMany(x => x.CheckInRecords)
                .HasForeignKey(x => x.ReservationId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Room).WithMany()
                .HasForeignKey(x => x.RoomId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<CheckOutRecord>(e =>
        {
            e.Property(x => x.OutstandingAtCheckout).HasPrecision(18, 2);
            e.Property(x => x.OverrideReason).HasMaxLength(500);
            e.HasOne(x => x.Reservation).WithMany(x => x.CheckOutRecords)
                .HasForeignKey(x => x.ReservationId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Room).WithMany()
                .HasForeignKey(x => x.RoomId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Payment>(e =>
        {
            e.Property(x => x.PaymentReference).HasMaxLength(40).IsRequired();
            e.HasIndex(x => x.PaymentReference).IsUnique();
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.Currency).HasMaxLength(3).IsRequired();
            e.Property(x => x.GatewayName).HasMaxLength(60);
            e.Property(x => x.GatewayReference).HasMaxLength(120);
            e.Property(x => x.GatewayToken).HasMaxLength(200);
            e.Property(x => x.CardBrand).HasMaxLength(30);
            e.Property(x => x.CardLast4).HasMaxLength(4);
            e.Property(x => x.FailureReason).HasMaxLength(500);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.HasOne(x => x.Reservation).WithMany(x => x.Payments)
                .HasForeignKey(x => x.ReservationId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.ReservationId, x.Status });
            e.HasIndex(x => x.CreatedUtc);
            e.HasIndex(x => x.GatewayReference);
            e.ToTable(t => t.HasCheckConstraint("CK_Payment_Amount", "[Amount] >= 0"));
        });

        b.Entity<PaymentTransaction>(e =>
        {
            e.Property(x => x.GatewayReference).HasMaxLength(120).IsRequired();
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.RawStatus).HasMaxLength(60);
            e.Property(x => x.Message).HasMaxLength(500);
            e.HasOne(x => x.Payment).WithMany(x => x.Transactions)
                .HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.GatewayReference);
        });

        b.Entity<PaymentCallback>(e =>
        {
            e.Property(x => x.EventId).HasMaxLength(120).IsRequired();
            e.HasIndex(x => x.EventId).IsUnique();
            e.Property(x => x.GatewayReference).HasMaxLength(120).IsRequired();
            e.Property(x => x.Signature).HasMaxLength(400);
            e.Property(x => x.Result).HasMaxLength(300);
            e.HasIndex(x => x.GatewayReference);
        });

        b.Entity<IdempotencyKey>(e =>
        {
            e.Property(x => x.Key).HasMaxLength(120).IsRequired();
            e.Property(x => x.Scope).HasMaxLength(80).IsRequired();
            e.HasIndex(x => new { x.Key, x.Scope }).IsUnique();
            e.HasIndex(x => x.ExpiresUtc);
        });

        b.Entity<Refund>(e =>
        {
            e.Property(x => x.RefundReference).HasMaxLength(40).IsRequired();
            e.HasIndex(x => x.RefundReference).IsUnique();
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.FeeWithheld).HasPrecision(18, 2);
            e.Property(x => x.Reason).HasMaxLength(500).IsRequired();
            e.Property(x => x.GatewayReference).HasMaxLength(120);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.HasOne(x => x.Reservation).WithMany(x => x.Refunds)
                .HasForeignKey(x => x.ReservationId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Payment).WithMany(x => x.Refunds)
                .HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.Status, x.CreatedUtc });
            e.ToTable(t => t.HasCheckConstraint("CK_Refund_Amount", "[Amount] >= 0"));
        });

        b.Entity<NotificationTemplate>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Subject).HasMaxLength(300).IsRequired();
            e.Property(x => x.BodyHtml).IsRequired();
            e.Property(x => x.BodyText).IsRequired();
            e.HasIndex(x => new { x.Event, x.Channel }).IsUnique();
        });

        b.Entity<NotificationLog>(e =>
        {
            e.Property(x => x.Recipient).HasMaxLength(256).IsRequired();
            e.Property(x => x.Subject).HasMaxLength(300).IsRequired();
            e.Property(x => x.LastError).HasMaxLength(1000);
            e.Property(x => x.AttachmentPath).HasMaxLength(400);
            e.HasIndex(x => new { x.Status, x.NextAttemptUtc });
            e.HasIndex(x => x.CreatedUtc);
            e.Ignore(x => x.IsException);
        });

        b.Entity<AuditLog>(e =>
        {
            e.Property(x => x.UserName).HasMaxLength(256).IsRequired();
            e.Property(x => x.UserRole).HasMaxLength(60).IsRequired();
            e.Property(x => x.Entity).HasMaxLength(80).IsRequired();
            e.Property(x => x.EntityId).HasMaxLength(60);
            e.Property(x => x.SourceIp).HasMaxLength(64);
            e.Property(x => x.Reason).HasMaxLength(500);
            e.Property(x => x.CorrelationId).HasMaxLength(60);
            e.HasIndex(x => x.TimestampUtc);
            e.HasIndex(x => new { x.Entity, x.EntityId });
            e.HasIndex(x => x.UserId);
            e.HasOne<AppUser>().WithMany(x => x.AuditLogs)
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Setting>(e =>
        {
            e.Property(x => x.Key).HasMaxLength(120).IsRequired();
            e.HasIndex(x => x.Key).IsUnique();
            e.Property(x => x.Value).HasMaxLength(2000).IsRequired();
            e.Property(x => x.Description).HasMaxLength(400);
            e.Property(x => x.Group).HasMaxLength(60).IsRequired();
            e.Property(x => x.DataType).HasMaxLength(30).IsRequired();
        });

        b.Entity<BackgroundJobRun>(e =>
        {
            e.Property(x => x.JobName).HasMaxLength(80).IsRequired();
            e.Property(x => x.Message).HasMaxLength(1000);
            e.HasIndex(x => new { x.JobName, x.StartedUtc });
        });

        b.Entity<ReconciliationRun>(e =>
        {
            e.Property(x => x.GatewayTotal).HasPrecision(18, 2);
            e.Property(x => x.SystemTotal).HasPrecision(18, 2);
            e.Property(x => x.Variance).HasPrecision(18, 2);
            e.Property(x => x.Notes).HasMaxLength(1000);
            e.HasIndex(x => x.BusinessDate);
        });

        b.Entity<RoomNightInventory>(e =>
        {
            e.HasOne(x => x.RoomType).WithMany()
                .HasForeignKey(x => x.RoomTypeId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.RoomTypeId, x.Night }).IsUnique();
            e.Ignore(x => x.Remaining);
            e.ToTable(t => t.HasCheckConstraint("CK_Inventory_Counts",
                "[Allocated] >= 0 AND [Capacity] >= 0 AND [Allocated] <= [Capacity]"));
        });
    }
}
