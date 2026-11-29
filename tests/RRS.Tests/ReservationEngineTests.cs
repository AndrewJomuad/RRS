using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;
using RRS.Infrastructure.Services;

namespace RRS.Tests;

public class ReservationEngineSqlServerTests
{
    private static DateOnly In(int days) => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(days);

    // ---------- availability ----------

    [SqlServerFact]
    public async Task Availability_reports_rooms_and_remaining_count()
    {
        await using var h = new SqlServerHarness(roomCount: 3);
        var result = await h.Availability.SearchAsync(In(10), In(13), 2, 0);

        var rt = Assert.Single(result.RoomTypes);
        Assert.Equal(3, rt.Remaining);
        Assert.True(rt.IsAvailable);
        Assert.Equal(3, rt.Quote.NightCount);
    }

    [SqlServerFact]
    public async Task Availability_rejects_stay_longer_than_max_nights()
    {
        await using var h = new SqlServerHarness();
        var result = await h.Availability.SearchAsync(In(1), In(45), 2, 0);
        Assert.Empty(result.RoomTypes);
    }

    [SqlServerFact]
    public async Task Availability_rejects_booking_beyond_max_advance_window()
    {
        await using var h = new SqlServerHarness();
        var result = await h.Availability.SearchAsync(In(400), In(402), 2, 0);
        Assert.Empty(result.RoomTypes);
    }

    // ---------- pricing ----------

    [SqlServerFact]
    public async Task Pricing_applies_tax_and_service_charge()
    {
        await using var h = new SqlServerHarness(baseRate: 100m);
        var settings = await h.Settings.GetAsync();
        var rt = await h.Db.RoomTypes.Include(t => t.SeasonalRates).FirstAsync();

        var quote = h.Pricing.Quote(rt, rt.SeasonalRates, In(10), In(12),
            settings.TaxRate, settings.ServiceChargeRate, settings.DepositRate);

        Assert.Equal(2, quote.NightCount);
        Assert.Equal(200m, quote.RoomSubtotal);
        Assert.Equal(Math.Round(200m * settings.TaxRate / 100m, 2), quote.TaxAmount);
        Assert.Equal(Math.Round(200m * settings.ServiceChargeRate / 100m, 2), quote.ServiceChargeAmount);
        Assert.Equal(quote.RoomSubtotal + quote.TaxAmount + quote.ServiceChargeAmount, quote.Total);
    }

    [SqlServerFact]
    public async Task Seasonal_rate_overrides_base_rate_for_its_range()
    {
        await using var h = new SqlServerHarness(baseRate: 100m);
        var rt = await h.Db.RoomTypes.Include(t => t.SeasonalRates).FirstAsync();
        rt.SeasonalRates.Add(new SeasonalRate
        {
            RoomTypeId = rt.Id,
            Name = "Peak",
            StartDate = In(10),
            EndDate = In(12),
            NightlyRate = 250m
        });
        await h.Db.SaveChangesAsync();

        var settings = await h.Settings.GetAsync();
        var quote = h.Pricing.Quote(rt, rt.SeasonalRates, In(10), In(12),
            settings.TaxRate, settings.ServiceChargeRate, settings.DepositRate);

        Assert.Equal(500m, quote.RoomSubtotal); // 2 nights x 250, not 100
    }

    // ---------- reservation lifecycle ----------

    [SqlServerFact]
    public async Task Create_persists_snapshots_and_a_confirmation_number()
    {
        await using var h = new SqlServerHarness();
        var res = await h.Reservations.CreateAsync(h.Request(In(10), In(12)));

        Assert.True(res.Success, res.Error);
        var r = res.Data!;
        Assert.Matches(@"^RRS-\d{6}-[A-Z0-9]{6}$", r.ConfirmationNumber);
        Assert.Equal(2, r.Nights);
        // A new booking starts Held; it becomes Confirmed once payment or pay-at-property is chosen.
        Assert.Equal(ReservationStatus.Held, r.Status);

        var confirmed = await h.Reservations.ConfirmAsync(r.Id, null);
        Assert.True(confirmed.Success, confirmed.Error);
        Assert.Equal(ReservationStatus.Confirmed, confirmed.Data!.Status);
        Assert.True(r.NightlyRateSnapshot > 0);
        Assert.True(r.TotalAmount > 0);
        Assert.Equal(r.TotalAmount, r.RoomSubtotal + r.TaxAmount + r.ServiceChargeAmount);
    }

    [SqlServerFact]
    public async Task Create_rejects_guest_count_above_capacity()
    {
        await using var h = new SqlServerHarness();
        var req = h.Request(In(10), In(12));
        req.Adults = 9;
        var res = await h.Reservations.CreateAsync(req);
        Assert.False(res.Success);
        Assert.Equal("CAPACITY", res.ErrorCode);
    }

    [SqlServerFact]
    public async Task Create_rejects_checkout_before_checkin()
    {
        await using var h = new SqlServerHarness();
        var res = await h.Reservations.CreateAsync(h.Request(In(12), In(10)));
        Assert.False(res.Success);
        Assert.Equal("INVALID_DATES", res.ErrorCode);
    }

    [SqlServerFact]
    public async Task Create_rejects_past_checkin()
    {
        await using var h = new SqlServerHarness();
        var res = await h.Reservations.CreateAsync(h.Request(In(-3), In(-1)));
        Assert.False(res.Success);
        Assert.Equal("PAST_DATE", res.ErrorCode);
    }

    [SqlServerFact]
    public async Task Idempotency_key_returns_the_same_reservation()
    {
        await using var h = new SqlServerHarness(roomCount: 2);
        var first = await h.Reservations.CreateAsync(h.Request(In(10), In(12), "idem-1"));
        var second = await h.Reservations.CreateAsync(h.Request(In(10), In(12), "idem-1"));

        Assert.True(first.Success, first.Error);
        Assert.True(second.Success, second.Error);
        Assert.Equal(first.Data!.Id, second.Data!.Id);
        Assert.Equal(1, await h.Db.Reservations.CountAsync());
    }

    // ---------- THE critical test: concurrent booking of the last room ----------

    [SqlServerFact]
    public async Task Concurrent_requests_for_the_last_room_allocate_exactly_one()
    {
        await using var h = new SqlServerHarness(roomCount: 1);

        var tasks = Enumerable.Range(0, 2).Select(async i =>
        {
            var (svc, db) = h.NewServiceStack();
            await using (db)
            {
                var req = h.Request(In(20), In(22));
                req.Email = $"racer{i}@example.com";
                return await svc.CreateAsync(req);
            }
        }).ToArray();

        var results = await Task.WhenAll(tasks);

        Assert.Equal(1, results.Count(r => r.Success));
        Assert.Equal(1, results.Count(r => !r.Success));

        // The loser must get a friendly, actionable availability error.
        var loser = results.Single(r => !r.Success);
        Assert.Equal("SOLD_OUT", loser.ErrorCode);
        Assert.False(string.IsNullOrWhiteSpace(loser.Error));

        // No duplicate active reservation, and inventory stays consistent.
        var active = await h.Db.Reservations
            .Where(r => r.Status == ReservationStatus.Confirmed
                        || r.Status == ReservationStatus.Held
                        || r.Status == ReservationStatus.PendingPayment)
            .ToListAsync();
        Assert.Single(active);

        await using var fresh = h.NewContext();
        var nights = await fresh.RoomNightInventories.AsNoTracking()
            .Where(n => n.Night >= In(20) && n.Night < In(22))
            .ToListAsync();
        Assert.NotEmpty(nights);
        Assert.All(nights, n => Assert.Equal(1, n.Allocated));
    }

    [SqlServerFact]
    public async Task Second_booking_of_a_single_room_is_rejected_on_overlapping_nights()
    {
        await using var h = new SqlServerHarness(roomCount: 1);
        var first = await h.Reservations.CreateAsync(h.Request(In(10), In(14)));
        Assert.True(first.Success, first.Error);

        var second = await h.Reservations.CreateAsync(h.Request(In(13), In(16)));
        Assert.False(second.Success);
        Assert.Equal("SOLD_OUT", second.ErrorCode);
    }

    [SqlServerFact]
    public async Task Checkout_date_is_not_an_occupied_night()
    {
        await using var h = new SqlServerHarness(roomCount: 1);
        var first = await h.Reservations.CreateAsync(h.Request(In(10), In(12)));
        Assert.True(first.Success, first.Error);

        // Starts exactly on the first booking's check-out date: allowed.
        var second = await h.Reservations.CreateAsync(h.Request(In(12), In(14)));
        Assert.True(second.Success, second.Error);
    }

    // ---------- holds ----------

    [SqlServerFact]
    public async Task Hold_blocks_inventory_then_expiry_releases_it()
    {
        await using var h = new SqlServerHarness(roomCount: 1);

        var hold = await h.Holds.CreateAsync(h.RoomTypeId, In(10), In(12), "session-a");
        Assert.True(hold.Success, hold.Error);

        var during = await h.Availability.SearchAsync(In(10), In(12), 2, 0);
        Assert.Equal(0, during.RoomTypes.Single().Remaining);

        var entity = await h.Db.ReservationHolds.FirstAsync();
        entity.ExpiresUtc = DateTime.UtcNow.AddMinutes(-1);
        await h.Db.SaveChangesAsync();

        var swept = await h.Holds.ExpireStaleAsync();
        Assert.True(swept >= 1);

        var after = await h.Availability.SearchAsync(In(10), In(12), 2, 0);
        Assert.Equal(1, after.RoomTypes.Single().Remaining);
    }

    // ---------- cancellation ----------

    [SqlServerFact]
    public async Task Free_cancellation_outside_cutoff_refunds_everything()
    {
        await using var h = new SqlServerHarness();
        var created = await h.Reservations.CreateAsync(h.Request(In(20), In(22)));
        var r = created.Data!;

        r.AmountPaid = r.TotalAmount;
        r.PaymentStatus = PaymentStatus.Paid;
        await h.Db.SaveChangesAsync();

        var quote = await h.Reservations.QuoteCancellationAsync(r.Id);
        Assert.True(quote.Success, quote.Error);
        Assert.True(quote.Data!.IsFreeCancellation);
        Assert.Equal(0m, quote.Data.CancellationFee);
        Assert.Equal(r.TotalAmount, quote.Data.RefundAmount);
    }

    [SqlServerFact]
    public async Task Late_cancellation_charges_the_first_night()
    {
        await using var h = new SqlServerHarness();
        var created = await h.Reservations.CreateAsync(h.Request(In(1), In(4)));
        var r = created.Data!;
        r.AmountPaid = r.TotalAmount;
        r.PaymentStatus = PaymentStatus.Paid;
        await h.Db.SaveChangesAsync();

        var quote = await h.Reservations.QuoteCancellationAsync(r.Id);
        Assert.True(quote.Success, quote.Error);
        Assert.False(quote.Data!.IsFreeCancellation);
        Assert.Equal(r.NightlyRateSnapshot, quote.Data.CancellationFee);
        Assert.Equal(r.TotalAmount - r.NightlyRateSnapshot, quote.Data.RefundAmount);
    }

    [SqlServerFact]
    public async Task Cancelling_releases_inventory_immediately()
    {
        await using var h = new SqlServerHarness(roomCount: 1);
        var created = await h.Reservations.CreateAsync(h.Request(In(10), In(12)));
        var r = created.Data!;

        var cancelled = await h.Reservations.CancelAsync(r.Id, "Guest request", null, false, false, null);
        Assert.True(cancelled.Success, cancelled.Error);

        var after = await h.Availability.SearchAsync(In(10), In(12), 2, 0);
        Assert.Equal(1, after.RoomTypes.Single().Remaining);
    }

    [SqlServerFact]
    public async Task Cancelling_twice_is_rejected()
    {
        await using var h = new SqlServerHarness();
        var created = await h.Reservations.CreateAsync(h.Request(In(10), In(12)));
        var r = created.Data!;

        await h.Reservations.CancelAsync(r.Id, "Guest request", null, false, false, null);
        var again = await h.Reservations.CancelAsync(r.Id, "Guest request", null, false, false, null);

        Assert.False(again.Success);
        Assert.Equal("ALREADY_CANCELLED", again.ErrorCode);
    }

    // ---------- modification ----------

    [SqlServerFact]
    public async Task Modify_dates_reallocates_inventory_and_recomputes_total()
    {
        await using var h = new SqlServerHarness(roomCount: 1);
        var created = await h.Reservations.CreateAsync(h.Request(In(10), In(12)));
        var r = created.Data!;
        var originalTotal = r.TotalAmount;

        var modified = await h.Reservations.ModifyDatesAsync(r.Id, In(10), In(15), "Guest extended", null, false);
        Assert.True(modified.Success, modified.Error);

        var updated = await h.Db.Reservations.FindAsync(r.Id);
        Assert.Equal(5, updated!.Nights);
        Assert.True(updated.TotalAmount > originalTotal);

        // Read through a fresh context: ExecuteUpdate writes straight to the database and
        // does not refresh entities already tracked by the service's context.
        await using var fresh = h.NewContext();
        var newNight = await fresh.RoomNightInventories.AsNoTracking()
            .FirstOrDefaultAsync(n => n.Night == In(13));
        Assert.NotNull(newNight);
        Assert.Equal(1, newNight!.Allocated);
    }

    [SqlServerFact]
    public async Task Modify_into_an_occupied_range_is_rejected()
    {
        await using var h = new SqlServerHarness(roomCount: 1);
        var a = await h.Reservations.CreateAsync(h.Request(In(10), In(12)));
        var b = await h.Reservations.CreateAsync(h.Request(In(20), In(22)));
        Assert.True(a.Success, a.Error);
        Assert.True(b.Success, b.Error);

        var moved = await h.Reservations.ModifyDatesAsync(b.Data!.Id, In(11), In(13), "Move", null, false);
        Assert.False(moved.Success);
        Assert.Equal("SOLD_OUT", moved.ErrorCode);
    }

    // ---------- status transitions ----------

    [SqlServerFact]
    public async Task Check_in_requires_a_clean_room_and_marks_it_occupied()
    {
        await using var h = new SqlServerHarness(roomCount: 1);
        var created = await h.Reservations.CreateAsync(h.Request(In(0), In(2)));
        var r = created.Data!;

        var room = await h.Db.Rooms.FirstAsync();
        room.Status = RoomStatus.Dirty;
        await h.Db.SaveChangesAsync();

        var dirtyAttempt = await h.FrontDesk.CheckInAsync(r.Id, room.Id, "Passport", "ID-123", true, null, null);
        Assert.False(dirtyAttempt.Success);

        room.Status = RoomStatus.Clean;
        await h.Db.SaveChangesAsync();

        var ok = await h.FrontDesk.CheckInAsync(r.Id, room.Id, "Passport", "ID-123", true, null, null);
        Assert.True(ok.Success, ok.Error);

        var after = await h.Db.Rooms.FirstAsync();
        Assert.Equal(RoomStatus.Occupied, after.Status);
        Assert.Equal(ReservationStatus.CheckedIn, (await h.Db.Reservations.FindAsync(r.Id))!.Status);
    }

    [SqlServerFact]
    public async Task Check_out_with_an_outstanding_balance_requires_a_manager_override()
    {
        await using var h = new SqlServerHarness(roomCount: 1);
        var created = await h.Reservations.CreateAsync(h.Request(In(0), In(2)));
        var r = created.Data!;
        var room = await h.Db.Rooms.FirstAsync();

        await h.FrontDesk.CheckInAsync(r.Id, room.Id, "Passport", "ID-123", true, null, null);

        var blocked = await h.FrontDesk.CheckOutAsync(r.Id, false, null, null);
        Assert.False(blocked.Success);

        var overridden = await h.FrontDesk.CheckOutAsync(r.Id, true, "Manager approved", null);
        Assert.True(overridden.Success, overridden.Error);

        var after = await h.Db.Rooms.FirstAsync();
        Assert.Equal(RoomStatus.Dirty, after.Status);
        Assert.Equal(ReservationStatus.CheckedOut, (await h.Db.Reservations.FindAsync(r.Id))!.Status);
    }

    // ---------- audit ----------

    [SqlServerFact]
    public async Task Reservation_creation_writes_an_audit_entry()
    {
        await using var h = new SqlServerHarness();
        await h.Reservations.CreateAsync(h.Request(In(10), In(12)));

        var logs = await h.Db.AuditLogs.ToListAsync();
        Assert.Contains(logs, l => l.Entity == "Reservation" && l.Action == AuditAction.Create);
    }
}
