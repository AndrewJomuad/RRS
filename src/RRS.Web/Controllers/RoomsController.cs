using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RRS.Domain;
using RRS.Infrastructure.Data;
using RRS.Infrastructure.Services;
using RRS.Web.Models;

namespace RRS.Web.Controllers;

public class RoomsController : Controller
{
    private readonly AppDbContext _db;
    private readonly ISettingsService _settings;
    private readonly IAvailabilityService _availability;
    private readonly IPricingService _pricing;

    public RoomsController(AppDbContext db, ISettingsService settings,
        IAvailabilityService availability, IPricingService pricing)
    {
        _db = db;
        _settings = settings;
        _availability = availability;
        _pricing = pricing;
    }

    /// <summary>SCR-01 Search and Results.</summary>
    [HttpGet("/rooms")]
    public async Task<IActionResult> Search([FromQuery] SearchFormModel form, CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);

        if (form.CheckIn == default) form.CheckIn = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));
        if (form.CheckOut == default) form.CheckOut = form.CheckIn.AddDays(2);
        if (form.Adults < 1) form.Adults = 2;

        var vm = new SearchResultsViewModel
        {
            Settings = settings,
            Form = form,
            AllRoomTypes = await _db.RoomTypes.AsNoTracking().Where(r => r.IsActive)
                .OrderBy(r => r.SortOrder).ToListAsync(ct)
        };

        if (form.CheckOut <= form.CheckIn)
        {
            vm.Error = "Check-out must be after check-in.";
            vm.Result = new AvailabilityResult(form.CheckIn, form.CheckOut, 0, form.Adults, form.Children,
                Array.Empty<RoomTypeAvailability>());
            return View(vm);
        }

        if (form.CheckIn < DateOnly.FromDateTime(DateTime.UtcNow))
        {
            vm.Error = "Check-in cannot be in the past.";
            vm.Result = new AvailabilityResult(form.CheckIn, form.CheckOut, 0, form.Adults, form.Children,
                Array.Empty<RoomTypeAvailability>());
            return View(vm);
        }

        var result = await _availability.SearchAsync(form.CheckIn, form.CheckOut, form.Adults, form.Children,
            form.RoomTypeId, ct);

        var items = result.RoomTypes.AsEnumerable();

        if (form.MinPrice.HasValue) items = items.Where(i => i.Quote.Total >= form.MinPrice.Value);
        if (form.MaxPrice.HasValue) items = items.Where(i => i.Quote.Total <= form.MaxPrice.Value);
        if (form.MinCapacity.HasValue) items = items.Where(i => i.RoomType.TotalCapacity >= form.MinCapacity.Value);

        items = form.Sort switch
        {
            "price_asc" => items.OrderBy(i => i.Quote.Total),
            "price_desc" => items.OrderByDescending(i => i.Quote.Total),
            "capacity" => items.OrderByDescending(i => i.RoomType.TotalCapacity),
            "name" => items.OrderBy(i => i.RoomType.Name),
            _ => items.OrderByDescending(i => i.IsAvailable).ThenBy(i => i.RoomType.SortOrder)
        };

        vm.Result = result;
        vm.Items = items.ToList();
        return View(vm);
    }

    /// <summary>Room details page with live availability and pricing.</summary>
    [HttpGet("/rooms/{slug}")]
    public async Task<IActionResult> Details(string slug, [FromQuery] SearchFormModel form, CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);

        var roomType = await _db.RoomTypes.AsNoTracking()
            .Include(r => r.Photos)
            .Include(r => r.RoomTypeAmenities).ThenInclude(a => a.Amenity)
            .Include(r => r.SeasonalRates)
            .FirstOrDefaultAsync(r => r.Slug == slug && r.IsActive, ct);

        if (roomType is null) return NotFound();

        if (form.CheckIn == default) form.CheckIn = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));
        if (form.CheckOut == default) form.CheckOut = form.CheckIn.AddDays(2);
        if (form.Adults < 1) form.Adults = 2;

        var nights = form.CheckOut.DayNumber - form.CheckIn.DayNumber;
        PriceQuote? quote = null;
        var remaining = 0;

        if (nights > 0 && form.CheckIn >= DateOnly.FromDateTime(DateTime.UtcNow))
        {
            quote = _pricing.Quote(roomType, roomType.SeasonalRates, form.CheckIn, form.CheckOut,
                settings.TaxRate, settings.ServiceChargeRate, settings.DepositRate);
            remaining = await _availability.GetRemainingAsync(roomType.Id, form.CheckIn, form.CheckOut, ct);
        }

        var vm = new RoomDetailsViewModel
        {
            Settings = settings,
            RoomType = roomType,
            Form = form,
            Quote = quote,
            Remaining = remaining,
            SeasonalRates = roomType.SeasonalRates.Where(r => r.IsActive).OrderBy(r => r.StartDate).ToList(),
            OtherRoomTypes = await _db.RoomTypes.AsNoTracking()
                .Include(r => r.Photos)
                .Where(r => r.IsActive && r.Id != roomType.Id)
                .OrderBy(r => r.SortOrder).Take(3).ToListAsync(ct)
        };

        return View(vm);
    }

    /// <summary>Live availability check used by the search form (AJAX).</summary>
    [HttpGet("/api/availability")]
    public async Task<IActionResult> AvailabilityApi(DateOnly checkIn, DateOnly checkOut, int adults = 2,
        int children = 0, int? roomTypeId = null, CancellationToken ct = default)
    {
        if (checkOut <= checkIn)
            return BadRequest(new { error = "Check-out must be after check-in." });

        var result = await _availability.SearchAsync(checkIn, checkOut, adults, children, roomTypeId, ct);

        return Ok(new
        {
            checkIn, checkOut, nights = result.Nights,
            roomTypes = result.RoomTypes.Select(r => new
            {
                id = r.RoomType.Id,
                name = r.RoomType.Name,
                slug = r.RoomType.Slug,
                available = r.IsAvailable,
                remaining = r.Remaining,
                reason = r.UnavailableReason,
                total = r.Quote.Total,
                nightly = r.Quote.AverageNightlyRate
            })
        });
    }
}
