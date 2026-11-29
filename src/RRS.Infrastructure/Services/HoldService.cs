using Microsoft.EntityFrameworkCore;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;

namespace RRS.Infrastructure.Services;

public interface IHoldService
{
    Task<ServiceResult<ReservationHold>> CreateAsync(int roomTypeId, DateOnly checkIn, DateOnly checkOut,
        string? sessionKey, CancellationToken ct = default);
    Task<ReservationHold?> GetLiveAsync(string token, CancellationToken ct = default);
    Task ReleaseAsync(string token, CancellationToken ct = default);
    Task<int> ExpireStaleAsync(CancellationToken ct = default);
}

public class HoldService : IHoldService
{
    private readonly AppDbContext _db;
    private readonly IAvailabilityService _availability;
    private readonly ISettingsService _settings;
    private readonly ILogger<HoldService> _log;

    public HoldService(AppDbContext db, IAvailabilityService availability, ISettingsService settings, ILogger<HoldService> log)
    {
        _db = db;
        _availability = availability;
        _settings = settings;
        _log = log;
    }

    public async Task<ServiceResult<ReservationHold>> CreateAsync(int roomTypeId, DateOnly checkIn, DateOnly checkOut,
        string? sessionKey, CancellationToken ct = default)
    {
        var settings = await _settings.GetAsync(ct);

        if (checkOut <= checkIn)
            return ServiceResult<ReservationHold>.Fail("Check-out must be after check-in.", "INVALID_DATES");

        var allocated = await _availability.TryAllocateAsync(roomTypeId, checkIn, checkOut, 1, ct);
        if (!allocated)
            return ServiceResult<ReservationHold>.Fail("No rooms remain for those dates.", "SOLD_OUT");

        var hold = new ReservationHold
        {
            HoldToken = Guid.NewGuid().ToString("N"),
            RoomTypeId = roomTypeId,
            CheckInDate = checkIn,
            CheckOutDate = checkOut,
            Quantity = 1,
            CreatedUtc = DateTime.UtcNow,
            ExpiresUtc = DateTime.UtcNow.AddMinutes(settings.HoldMinutes),
            SessionKey = sessionKey
        };

        _db.ReservationHolds.Add(hold);
        await _db.SaveChangesAsync(ct);

        return ServiceResult<ReservationHold>.Ok(hold);
    }

    public async Task<ReservationHold?> GetLiveAsync(string token, CancellationToken ct = default)
        => await _db.ReservationHolds.AsNoTracking()
            .FirstOrDefaultAsync(h => h.HoldToken == token && !h.IsReleased && h.ExpiresUtc > DateTime.UtcNow, ct);

    public async Task ReleaseAsync(string token, CancellationToken ct = default)
    {
        var hold = await _db.ReservationHolds.FirstOrDefaultAsync(h => h.HoldToken == token, ct);
        if (hold is null || hold.IsReleased) return;

        hold.IsReleased = true;
        hold.ReleasedUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        await _availability.ReleaseAsync(hold.RoomTypeId, hold.CheckInDate, hold.CheckOutDate, hold.Quantity, ct);
    }

    /// <summary>
    /// Releases inventory for holds that timed out. Runs every 20 seconds so an expired
    /// hold never blocks a real booking for long.
    /// </summary>
    public async Task<int> ExpireStaleAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var stale = await _db.ReservationHolds
            .Where(h => !h.IsReleased && h.ExpiresUtc <= now)
            .Take(200)
            .ToListAsync(ct);

        foreach (var h in stale)
        {
            h.IsReleased = true;
            h.ReleasedUtc = now;
            await _availability.ReleaseAsync(h.RoomTypeId, h.CheckInDate, h.CheckOutDate, h.Quantity, ct);
        }

        if (stale.Count > 0)
        {
            await _db.SaveChangesAsync(ct);
            _log.LogInformation("Expired {Count} stale inventory holds", stale.Count);
        }

        return stale.Count;
    }
}
