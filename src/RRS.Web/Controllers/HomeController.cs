using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RRS.Domain;
using RRS.Infrastructure.Data;
using RRS.Infrastructure.Services;
using RRS.Web.Models;

namespace RRS.Web.Controllers;

public class HomeController : Controller
{
    private readonly AppDbContext _db;
    private readonly ISettingsService _settings;

    public HomeController(AppDbContext db, ISettingsService settings)
    {
        _db = db;
        _settings = settings;
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);

        var featured = await _db.RoomTypes.AsNoTracking()
            .Include(r => r.Photos)
            .Include(r => r.RoomTypeAmenities).ThenInclude(a => a.Amenity)
            .Where(r => r.IsActive)
            .OrderBy(r => r.SortOrder)
            .Take(4)
            .ToListAsync(ct);

        var vm = new HomeViewModel
        {
            Settings = settings,
            FeaturedRoomTypes = featured,
            Search = new SearchFormModel(),
            TotalRooms = await _db.Rooms.CountAsync(r => r.IsActive, ct),
            RoomTypeCount = await _db.RoomTypes.CountAsync(r => r.IsActive, ct)
        };

        return View(vm);
    }

    [HttpGet("/about")]
    public async Task<IActionResult> About(CancellationToken ct)
    {
        ViewBag.Settings = await _settings.GetAsync(ct);
        return View();
    }

    [HttpGet("/contact")]
    public async Task<IActionResult> Contact(CancellationToken ct)
    {
        ViewBag.Settings = await _settings.GetAsync(ct);
        return View();
    }

    [HttpGet("/privacy")]
    public async Task<IActionResult> Privacy(CancellationToken ct)
    {
        ViewBag.Settings = await _settings.GetAsync(ct);
        return View();
    }

    [HttpGet("/terms")]
    public async Task<IActionResult> Terms(CancellationToken ct)
    {
        ViewBag.Settings = await _settings.GetAsync(ct);
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Error(CancellationToken ct)
    {
        ViewBag.Settings = await _settings.GetAsync(ct);
        return View();
    }

    [HttpGet("/Home/StatusCode")]
    [ApiExplorerSettings(IgnoreApi = true)]
    public async Task<IActionResult> StatusCode(int code, CancellationToken ct)
    {
        ViewBag.Settings = await _settings.GetAsync(ct);
        ViewBag.Code = code;
        ViewBag.Message = code switch
        {
            400 => "That request could not be understood.",
            401 => "You need to sign in to see this page.",
            403 => "You do not have permission to view this page.",
            404 => "We could not find the page you were looking for.",
            500 => "Something went wrong on our side.",
            _ => "Something went wrong."
        };
        Response.StatusCode = code;
        return View();
    }
}
