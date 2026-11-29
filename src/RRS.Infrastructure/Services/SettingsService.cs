using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using RRS.Infrastructure.Data;

namespace RRS.Infrastructure.Services;

public interface ISettingsService
{
    Task<HotelSettings> GetAsync(CancellationToken ct = default);
    Task<string?> GetRawAsync(string key, CancellationToken ct = default);
    Task SetAsync(string key, string value, string? userId, CancellationToken ct = default);
    Task<IReadOnlyList<Domain.Entities.Setting>> GetAllAsync(CancellationToken ct = default);
    void Invalidate();
}

public class SettingsService : ISettingsService
{
    private const string CacheKey = "rrs.settings";
    private readonly AppDbContext _db;
    private readonly IMemoryCache _cache;

    public SettingsService(AppDbContext db, IMemoryCache cache)
    {
        _db = db;
        _cache = cache;
    }

    public void Invalidate() => _cache.Remove(CacheKey);

    public async Task<IReadOnlyList<Domain.Entities.Setting>> GetAllAsync(CancellationToken ct = default)
        => await _db.Settings.AsNoTracking().OrderBy(s => s.Group).ThenBy(s => s.Key).ToListAsync(ct);

    public async Task<string?> GetRawAsync(string key, CancellationToken ct = default)
    {
        var all = await LoadAsync(ct);
        return all.TryGetValue(key, out var v) ? v : null;
    }

    private async Task<Dictionary<string, string>> LoadAsync(CancellationToken ct)
    {
        if (_cache.TryGetValue(CacheKey, out Dictionary<string, string>? cached) && cached is not null)
            return cached;

        var dict = await _db.Settings.AsNoTracking()
            .ToDictionaryAsync(s => s.Key, s => s.Value, ct);
        _cache.Set(CacheKey, dict, TimeSpan.FromMinutes(2));
        return dict;
    }

    public async Task<HotelSettings> GetAsync(CancellationToken ct = default)
    {
        var d = await LoadAsync(ct);

        string S(string key, string fallback) =>
            d.TryGetValue(key, out var v) && !string.IsNullOrWhiteSpace(v) ? v : fallback;

        int I(string key, int fallback) =>
            d.TryGetValue(key, out var v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : fallback;

        decimal D(string key, decimal fallback) =>
            d.TryGetValue(key, out var v) && decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) ? n : fallback;

        bool B(string key, bool fallback) =>
            d.TryGetValue(key, out var v) && bool.TryParse(v, out var n) ? n : fallback;

        return new HotelSettings
        {
            HotelName = S(SettingKeys.HotelName, "The Meridian"),
            HotelTagline = S(SettingKeys.HotelTagline, "Where the city meets the sea"),
            HotelAddress = S(SettingKeys.HotelAddress, "12 Harbour Promenade, Singapore"),
            HotelPhone = S(SettingKeys.HotelPhone, "+65 6000 1200"),
            HotelEmail = S(SettingKeys.HotelEmail, "reservations@themeridian.example"),
            HotelDescription = S(SettingKeys.HotelDescription, ""),
            Currency = S(SettingKeys.Currency, "USD"),
            CurrencySymbol = S(SettingKeys.CurrencySymbol, "$"),
            HoldMinutes = I(SettingKeys.HoldMinutes, 10),
            MaxStayNights = I(SettingKeys.MaxStayNights, 30),
            MaxAdvanceDays = I(SettingKeys.MaxAdvanceDays, 365),
            CheckInTime = S(SettingKeys.CheckInTime, "14:00"),
            CheckOutTime = S(SettingKeys.CheckOutTime, "12:00"),
            LowAvailabilityThreshold = I(SettingKeys.LowAvailabilityThreshold, 5),
            TaxRate = D(SettingKeys.TaxRate, 10m),
            ServiceChargeRate = D(SettingKeys.ServiceChargeRate, 5m),
            DepositRate = D(SettingKeys.DepositRate, 30m),
            CancellationCutoffHours = I(SettingKeys.CancellationCutoffHours, 48),
            ModificationCutoffHours = I(SettingKeys.ModificationCutoffHours, 48),
            LateCancellationChargeNights = I(SettingKeys.LateCancellationChargeNights, 1),
            NoShowChargeFullStay = B(SettingKeys.NoShowChargeFullStay, true),
            CancellationPolicyText = S(SettingKeys.CancellationPolicyText, ""),
            StaffSessionMinutes = I(SettingKeys.StaffSessionMinutes, 15),
            GuestSessionMinutes = I(SettingKeys.GuestSessionMinutes, 30),
            LockoutMinutes = I(SettingKeys.LockoutMinutes, 15),
            MaxFailedAttempts = I(SettingKeys.MaxFailedAttempts, 5),
            RequireStaffMfa = B(SettingKeys.RequireStaffMfa, false),
            EmailEnabled = B(SettingKeys.EmailEnabled, true),
            SmsEnabled = B(SettingKeys.SmsEnabled, true),
            ReminderHoursBefore = I(SettingKeys.ReminderHoursBefore, 24),
            PaymentGateway = S(SettingKeys.PaymentGateway, "Sandbox"),
            PaymentSandboxMode = B(SettingKeys.PaymentSandboxMode, true)
        };
    }

    public async Task SetAsync(string key, string value, string? userId, CancellationToken ct = default)
    {
        var setting = await _db.Settings.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (setting is null)
        {
            setting = new Domain.Entities.Setting { Key = key, Value = value, Group = "General" };
            _db.Settings.Add(setting);
        }
        else
        {
            setting.Value = value;
        }
        setting.UpdatedUtc = DateTime.UtcNow;
        setting.UpdatedByUserId = userId;
        await _db.SaveChangesAsync(ct);
        Invalidate();
    }
}
