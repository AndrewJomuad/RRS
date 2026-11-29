using Microsoft.EntityFrameworkCore;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;

namespace RRS.Infrastructure.Services;

public sealed record RoomTypeAvailability(
    RoomType RoomType,
    int Capacity,
    int Remaining,
    PriceQuote Quote,
    bool IsAvailable,
    bool IsBlackedOut,
    string? UnavailableReason);

public sealed record AvailabilityResult(
    DateOnly CheckIn,
    DateOnly CheckOut,
    int Nights,
    int Adults,
    int Children,
    IReadOnlyList<RoomTypeAvailability> RoomTypes)
{
    public bool AnyAvailable => RoomTypes.Any(r => r.IsAvailable);
}

public interface IAvailabilityService
{
    Task<AvailabilityResult> SearchAsync(DateOnly checkIn, DateOnly checkOut, int adults, int children,
        int? roomTypeId = null, CancellationToken ct = default);
    Task<int> GetRemainingAsync(int roomTypeId, DateOnly checkIn, DateOnly checkOut, CancellationToken ct = default);
    Task EnsureInventoryAsync(int roomTypeId, DateOnly from, DateOnly to, CancellationToken ct = default);
    Task<bool> TryAllocateAsync(int roomTypeId, DateOnly checkIn, DateOnly checkOut, int quantity, CancellationToken ct = default);
    Task ReleaseAsync(int roomTypeId, DateOnly checkIn, DateOnly checkOut, int quantity, CancellationToken ct = default);
    Task<IReadOnlyList<DateOnly>> SuggestAlternativeDatesAsync(int roomTypeId, DateOnly checkIn, int nights, CancellationToken ct = default);
}

public class AvailabilityService : IAvailabilityService
{
    private readonly AppDbContext _db;
    private readonly ISettingsService _settings;
    private readonly IPricingService _pricing;

    public AvailabilityService(AppDbContext db, ISettingsService settings, IPricingService pricing)
    {
        _db = db;
        _settings = settings;
        _pricing = pricing;
    }

    /// <summary>
    /// Creates the per-night inventory rows for a room type if they do not exist yet.
    /// Capacity is the number of active physical rooms of that type.
    /// </summary>
    public async Task EnsureInventoryAsync(int roomTypeId, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        if (to <= from) return;

        var capacity = await _db.Rooms.CountAsync(r => r.RoomTypeId == roomTypeId && r.IsActive, ct);

        var existing = await _db.RoomNightInventories
            .Where(i => i.RoomTypeId == roomTypeId && i.Night >= from && i.Night < to)
            .Select(i => i.Night)
            .ToListAsync(ct);

        var have = existing.ToHashSet();
        var added = false;
        for (var night = from; night < to; night = night.AddDays(1))
        {
            if (have.Contains(night)) continue;
            _db.RoomNightInventories.Add(new RoomNightInventory
            {
                RoomTypeId = roomTypeId,
                Night = night,
                Capacity = capacity,
                Allocated = 0
            });
            added = true;
        }

        if (added)
        {
            try { await _db.SaveChangesAsync(ct); }
            catch (DbUpdateException)
            {
                // A concurrent request created the same rows first — that is fine, the unique
                // index did its job. Detach and continue.
                foreach (var entry in _db.ChangeTracker.Entries<RoomNightInventory>().ToList())
                    entry.State = EntityState.Detached;
            }
        }
    }

    public async Task<int> GetRemainingAsync(int roomTypeId, DateOnly checkIn, DateOnly checkOut, CancellationToken ct = default)
    {
        if (checkOut <= checkIn) return 0;
        await EnsureInventoryAsync(roomTypeId, checkIn, checkOut, ct);

        var rows = await _db.RoomNightInventories.AsNoTracking()
            .Where(i => i.RoomTypeId == roomTypeId && i.Night >= checkIn && i.Night < checkOut)
            .ToListAsync(ct);

        if (rows.Count == 0) return 0;
        return rows.Min(r => r.Capacity - r.Allocated);
    }

    public async Task<AvailabilityResult> SearchAsync(DateOnly checkIn, DateOnly checkOut, int adults, int children,
        int? roomTypeId = null, CancellationToken ct = default)
    {
        var settings = await _settings.GetAsync(ct);
        var nights = checkOut.DayNumber - checkIn.DayNumber;

        // A stay outside the configured policy window has no bookable room types at all.
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (nights <= 0 || nights > settings.MaxStayNights || checkIn < today
            || checkIn > today.AddDays(settings.MaxAdvanceDays))
        {
            return new AvailabilityResult(checkIn, checkOut, Math.Max(0, nights), adults, children,
                Array.Empty<RoomTypeAvailability>());
        }

        var query = _db.RoomTypes
            .Include(r => r.Photos)
            .Include(r => r.RoomTypeAmenities).ThenInclude(a => a.Amenity)
            .Include(r => r.SeasonalRates)
            .Where(r => r.IsActive);

        if (roomTypeId.HasValue) query = query.Where(r => r.Id == roomTypeId.Value);

        // Order by SortOrder then BaseRate — both are server-side sortable on SQL Server.
        var roomTypes = await query
            .OrderBy(r => r.SortOrder).ThenBy(r => r.BaseRate)
            .ToListAsync(ct);

        var blackouts = await _db.BlackoutDates.AsNoTracking()
            .Where(b => b.IsActive && b.StartDate < checkOut && b.EndDate >= checkIn)
            .ToListAsync(ct);

        var results = new List<RoomTypeAvailability>();

        foreach (var rt in roomTypes)
        {
            var quote = _pricing.Quote(rt, rt.SeasonalRates, checkIn, checkOut,
                settings.TaxRate, settings.ServiceChargeRate, settings.DepositRate);

            var capacity = await _db.Rooms.CountAsync(r => r.RoomTypeId == rt.Id && r.IsActive, ct);
            var remaining = nights > 0 ? await GetRemainingAsync(rt.Id, checkIn, checkOut, ct) : 0;

            var blackedOut = blackouts.Any(b => b.RoomTypeId == null || b.RoomTypeId == rt.Id);

            string? reason = null;
            if (nights <= 0) reason = "Invalid date range.";
            else if (blackedOut) reason = "Not bookable for the selected dates.";
            else if (rt.MaxAdults < adults) reason = $"Sleeps up to {rt.MaxAdults} adults.";
            else if (rt.MaxChildren < children) reason = $"Accommodates up to {rt.MaxChildren} children.";
            else if (remaining <= 0) reason = "Sold out for the selected dates.";

            results.Add(new RoomTypeAvailability(rt, capacity, Math.Max(0, remaining), quote,
                reason is null, blackedOut, reason));
        }

        return new AvailabilityResult(checkIn, checkOut, Math.Max(0, nights), adults, children, results);
    }

    /// <summary>
    /// Atomically reserves one unit of inventory for every night of the stay.
    /// Each night is a single conditional UPDATE (Allocated + qty &lt;= Capacity), so two
    /// concurrent callers competing for the last room cannot both succeed.
    /// </summary>
    public async Task<bool> TryAllocateAsync(int roomTypeId, DateOnly checkIn, DateOnly checkOut, int quantity, CancellationToken ct = default)
    {
        if (checkOut <= checkIn || quantity <= 0) return false;

        await EnsureInventoryAsync(roomTypeId, checkIn, checkOut, ct);

        var nights = new List<DateOnly>();
        for (var n = checkIn; n < checkOut; n = n.AddDays(1)) nights.Add(n);

        foreach (var night in nights)
        {
            var affected = await _db.RoomNightInventories
                .Where(i => i.RoomTypeId == roomTypeId && i.Night == night
                            && i.Allocated + quantity <= i.Capacity)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(i => i.Allocated, i => i.Allocated + quantity)
                    .SetProperty(i => i.UpdatedUtc, DateTime.UtcNow), ct);

            if (affected == 0)
            {
                // Roll back the nights already taken in this attempt.
                foreach (var taken in nights.TakeWhile(x => x != night))
                {
                    await _db.RoomNightInventories
                        .Where(i => i.RoomTypeId == roomTypeId && i.Night == taken)
                        .ExecuteUpdateAsync(s => s
                            .SetProperty(i => i.Allocated, i => i.Allocated - quantity), ct);
                }
                return false;
            }
        }

        return true;
    }

    public async Task ReleaseAsync(int roomTypeId, DateOnly checkIn, DateOnly checkOut, int quantity, CancellationToken ct = default)
    {
        if (checkOut <= checkIn || quantity <= 0) return;

        await _db.RoomNightInventories
            .Where(i => i.RoomTypeId == roomTypeId && i.Night >= checkIn && i.Night < checkOut && i.Allocated >= quantity)
            .ExecuteUpdateAsync(s => s
                .SetProperty(i => i.Allocated, i => i.Allocated - quantity)
                .SetProperty(i => i.UpdatedUtc, DateTime.UtcNow), ct);
    }

    public async Task<IReadOnlyList<DateOnly>> SuggestAlternativeDatesAsync(int roomTypeId, DateOnly checkIn, int nights, CancellationToken ct = default)
    {
        var suggestions = new List<DateOnly>();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        for (var offset = 1; offset <= 30 && suggestions.Count < 3; offset++)
        {
            foreach (var candidate in new[] { checkIn.AddDays(offset), checkIn.AddDays(-offset) })
            {
                if (candidate < today) continue;
                var remaining = await GetRemainingAsync(roomTypeId, candidate, candidate.AddDays(nights), ct);
                if (remaining > 0 && !suggestions.Contains(candidate))
                {
                    suggestions.Add(candidate);
                    break;
                }
            }
        }

        return suggestions;
    }
}
