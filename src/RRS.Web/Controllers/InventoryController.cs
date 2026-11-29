using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;
using RRS.Infrastructure.Services;
using RRS.Web.Models;
using RRS.Web.Services;

namespace RRS.Web.Controllers;

[Authorize(Policy = Policies.ManagerOrAdmin)]
public class InventoryController : Controller
{
    private readonly AppDbContext _db;
    private readonly ISettingsService _settings;
    private readonly IAuditService _audit;
    private readonly CurrentUserService _current;

    public InventoryController(AppDbContext db, ISettingsService settings, IAuditService audit, CurrentUserService current)
    {
        _db = db;
        _settings = settings;
        _audit = audit;
        _current = current;
    }

    // ---------------- Room types ----------------
    [HttpGet("/staff/room-types")]
    public async Task<IActionResult> RoomTypes(CancellationToken ct)
    {
        ViewBag.Settings = await _settings.GetAsync(ct);
        var types = await _db.RoomTypes.AsNoTracking()
            .Include(t => t.Photos)
            .Include(t => t.Rooms)
            .OrderBy(t => t.SortOrder).ToListAsync(ct);
        return View(types);
    }

    [HttpGet("/staff/room-types/new")]
    public async Task<IActionResult> CreateRoomType(CancellationToken ct)
    {
        return View("EditRoomType", new RoomTypeEditViewModel
        {
            RoomType = new RoomType { IsActive = true, MaxAdults = 2, MaxChildren = 0, SortOrder = 10 },
            AllAmenities = await _db.Amenities.AsNoTracking().Where(a => a.IsActive).OrderBy(a => a.Category).ToListAsync(ct),
            IsNew = true
        });
    }

    [HttpGet("/staff/room-types/{id:int}/edit")]
    public async Task<IActionResult> EditRoomType(int id, CancellationToken ct)
    {
        var rt = await _db.RoomTypes
            .Include(t => t.Photos)
            .Include(t => t.RoomTypeAmenities)
            .FirstOrDefaultAsync(t => t.Id == id, ct);

        if (rt is null) return NotFound();

        return View("EditRoomType", new RoomTypeEditViewModel
        {
            RoomType = rt,
            AllAmenities = await _db.Amenities.AsNoTracking().Where(a => a.IsActive).OrderBy(a => a.Category).ToListAsync(ct),
            SelectedAmenityIds = rt.RoomTypeAmenities.Select(a => a.AmenityId).ToList(),
            PhotoUrls = string.Join("\n", rt.Photos.OrderBy(p => p.SortOrder).Select(p => p.Url)),
            IsNew = false
        });
    }

    [HttpPost("/staff/room-types/save"), ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveRoomType(RoomTypeEditViewModel input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.RoomType.Name))
            ModelState.AddModelError("RoomType.Name", "Name is required.");
        if (input.RoomType.BaseRate < 0)
            ModelState.AddModelError("RoomType.BaseRate", "Base rate cannot be negative.");
        if (input.RoomType.MaxAdults < 1)
            ModelState.AddModelError("RoomType.MaxAdults", "At least one adult must be allowed.");

        if (!ModelState.IsValid)
        {
            input.AllAmenities = await _db.Amenities.AsNoTracking().Where(a => a.IsActive).ToListAsync(ct);
            return View("EditRoomType", input);
        }

        RoomType entity;
        if (input.RoomType.Id == 0)
        {
            entity = new RoomType { CreatedUtc = DateTime.UtcNow };
            _db.RoomTypes.Add(entity);
        }
        else
        {
            entity = await _db.RoomTypes.Include(t => t.Photos).Include(t => t.RoomTypeAmenities)
                .FirstOrDefaultAsync(t => t.Id == input.RoomType.Id, ct)
                ?? throw new InvalidOperationException("Room type not found.");
        }

        entity.Name = input.RoomType.Name.Trim();
        entity.Slug = string.IsNullOrWhiteSpace(input.RoomType.Slug)
            ? Slugify(entity.Name)
            : Slugify(input.RoomType.Slug);
        entity.ShortDescription = input.RoomType.ShortDescription ?? "";
        entity.Description = input.RoomType.Description ?? "";
        entity.MaxAdults = input.RoomType.MaxAdults;
        entity.MaxChildren = input.RoomType.MaxChildren;
        entity.BedConfiguration = input.RoomType.BedConfiguration ?? "";
        entity.BaseRate = input.RoomType.BaseRate;
        entity.SizeSqm = input.RoomType.SizeSqm;
        entity.IsActive = input.RoomType.IsActive;
        entity.SortOrder = input.RoomType.SortOrder;

        // Amenities
        _db.RoomTypeAmenities.RemoveRange(entity.RoomTypeAmenities);
        entity.RoomTypeAmenities.Clear();
        foreach (var aid in input.SelectedAmenityIds.Distinct())
            entity.RoomTypeAmenities.Add(new RoomTypeAmenity { AmenityId = aid });

        // Photos
        _db.RoomPhotos.RemoveRange(entity.Photos);
        entity.Photos.Clear();
        var urls = (input.PhotoUrls ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        for (var i = 0; i < urls.Length; i++)
            entity.Photos.Add(new RoomPhoto { Url = urls[i], IsPrimary = i == 0, SortOrder = i, Caption = entity.Name });

        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(input.RoomType.Id == 0 ? AuditAction.Create : AuditAction.Update,
            "RoomType", entity.Id.ToString(), null, new { entity.Name, entity.BaseRate }, ct: ct);

        TempData["Success"] = $"Room type “{entity.Name}” saved.";
        return RedirectToAction(nameof(RoomTypes));
    }

    [HttpPost("/staff/room-types/{id:int}/toggle"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleRoomType(int id, CancellationToken ct)
    {
        var rt = await _db.RoomTypes.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (rt is null) return NotFound();

        rt.IsActive = !rt.IsActive;
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(AuditAction.Update, "RoomType", id.ToString(),
            new { IsActive = !rt.IsActive }, new { IsActive = rt.IsActive }, ct: ct);

        TempData["Success"] = $"“{rt.Name}” is now {(rt.IsActive ? "active" : "inactive")}.";
        return RedirectToAction(nameof(RoomTypes));
    }

    // ---------------- Physical rooms ----------------
    [HttpGet("/staff/rooms")]
    public async Task<IActionResult> Rooms(CancellationToken ct)
    {
        ViewBag.Settings = await _settings.GetAsync(ct);
        var rooms = await _db.Rooms.AsNoTracking().Include(r => r.RoomType)
            .OrderBy(r => r.RoomNumber).ToListAsync(ct);
        return View(rooms);
    }

    [HttpGet("/staff/rooms/new")]
    public async Task<IActionResult> CreateRoom(CancellationToken ct)
    {
        return View("EditRoom", new RoomEditViewModel
        {
            Room = new Room { IsActive = true, Status = RoomStatus.Clean, Floor = 2 },
            RoomTypes = await _db.RoomTypes.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.SortOrder).ToListAsync(ct),
            IsNew = true
        });
    }

    [HttpGet("/staff/rooms/{id:int}/edit")]
    public async Task<IActionResult> EditRoom(int id, CancellationToken ct)
    {
        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (room is null) return NotFound();

        return View("EditRoom", new RoomEditViewModel
        {
            Room = room,
            RoomTypes = await _db.RoomTypes.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.SortOrder).ToListAsync(ct),
            IsNew = false
        });
    }

    [HttpPost("/staff/rooms/save"), ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveRoom(RoomEditViewModel input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.Room.RoomNumber))
            ModelState.AddModelError("Room.RoomNumber", "Room number is required.");

        var duplicate = await _db.Rooms.AnyAsync(r => r.RoomNumber == input.Room.RoomNumber
                                                      && r.Id != input.Room.Id, ct);
        if (duplicate)
            ModelState.AddModelError("Room.RoomNumber", "That room number already exists.");

        if (!ModelState.IsValid)
        {
            input.RoomTypes = await _db.RoomTypes.AsNoTracking().Where(t => t.IsActive).ToListAsync(ct);
            return View("EditRoom", input);
        }

        Room entity;
        if (input.Room.Id == 0)
        {
            entity = new Room { CreatedUtc = DateTime.UtcNow };
            _db.Rooms.Add(entity);
        }
        else
        {
            entity = await _db.Rooms.FirstOrDefaultAsync(r => r.Id == input.Room.Id, ct)
                ?? throw new InvalidOperationException("Room not found.");
        }

        entity.RoomNumber = input.Room.RoomNumber.Trim();
        entity.RoomTypeId = input.Room.RoomTypeId;
        entity.Floor = input.Room.Floor;
        entity.Status = input.Room.Status;
        entity.IsActive = input.Room.IsActive;
        entity.Notes = input.Room.Notes;

        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(input.Room.Id == 0 ? AuditAction.Create : AuditAction.Update,
            "Room", entity.Id.ToString(), null, new { entity.RoomNumber, entity.Floor }, ct: ct);

        TempData["Success"] = $"Room {entity.RoomNumber} saved.";
        return RedirectToAction(nameof(Rooms));
    }

    [HttpPost("/staff/rooms/{id:int}/delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteRoom(int id, CancellationToken ct)
    {
        var room = await _db.Rooms.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (room is null) return NotFound();

        // A room with future reservations must not be deleted.
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var future = await _db.Reservations.AnyAsync(r => r.AssignedRoomId == id
            && r.CheckOutDate >= today
            && (r.Status == ReservationStatus.Confirmed || r.Status == ReservationStatus.CheckedIn
                || r.Status == ReservationStatus.PendingPayment), ct);

        if (future)
        {
            TempData["Error"] = $"Room {room.RoomNumber} has future reservations and cannot be deleted. Deactivate it instead.";
            return RedirectToAction(nameof(Rooms));
        }

        room.IsActive = false;
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(AuditAction.Delete, "Room", id.ToString(),
            new { room.RoomNumber, IsActive = true }, new { IsActive = false }, ct: ct);

        TempData["Success"] = $"Room {room.RoomNumber} deactivated.";
        return RedirectToAction(nameof(Rooms));
    }

    // ---------------- Rates ----------------
    [HttpGet("/staff/rates")]
    public async Task<IActionResult> Rates(CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);

        return View(new RateManagementViewModel
        {
            Settings = settings,
            RoomTypes = await _db.RoomTypes.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.SortOrder).ToListAsync(ct),
            SeasonalRates = await _db.SeasonalRates.AsNoTracking().Include(r => r.RoomType)
                .OrderByDescending(r => r.StartDate).ToListAsync(ct),
            BlackoutDates = await _db.BlackoutDates.AsNoTracking().Include(b => b.RoomType)
                .OrderByDescending(b => b.StartDate).ToListAsync(ct),
            Success = TempData["Success"] as string,
            Error = TempData["Error"] as string
        });
    }

    [HttpPost("/staff/rates/seasonal"), ValidateAntiForgeryToken]
    public async Task<IActionResult> AddSeasonalRate(SeasonalRateInput input, CancellationToken ct)
    {
        if (input.EndDate < input.StartDate)
        {
            TempData["Error"] = "The end date must be on or after the start date.";
            return RedirectToAction(nameof(Rates));
        }

        // Overlapping seasonal ranges for the same room type are rejected.
        var overlap = await _db.SeasonalRates.AnyAsync(r => r.RoomTypeId == input.RoomTypeId
            && r.IsActive
            && r.StartDate <= input.EndDate && r.EndDate >= input.StartDate, ct);

        if (overlap)
        {
            TempData["Error"] = "That date range overlaps an existing seasonal rate for this room type.";
            return RedirectToAction(nameof(Rates));
        }

        _db.SeasonalRates.Add(new SeasonalRate
        {
            RoomTypeId = input.RoomTypeId,
            Name = input.Name,
            StartDate = input.StartDate,
            EndDate = input.EndDate,
            NightlyRate = input.NightlyRate,
            IsActive = true,
            CreatedUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(AuditAction.Create, "SeasonalRate", null, null,
            new { input.RoomTypeId, input.Name, input.StartDate, input.EndDate, input.NightlyRate }, ct: ct);

        TempData["Success"] = "Seasonal rate added.";
        return RedirectToAction(nameof(Rates));
    }

    [HttpPost("/staff/rates/seasonal/{id:int}/delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSeasonalRate(int id, CancellationToken ct)
    {
        var rate = await _db.SeasonalRates.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rate is null) return NotFound();

        _db.SeasonalRates.Remove(rate);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(AuditAction.Delete, "SeasonalRate", id.ToString(), new { rate.Name }, null, ct: ct);
        TempData["Success"] = "Seasonal rate removed.";
        return RedirectToAction(nameof(Rates));
    }

    [HttpPost("/staff/rates/blackout"), ValidateAntiForgeryToken]
    public async Task<IActionResult> AddBlackout(BlackoutInput input, CancellationToken ct)
    {
        if (input.EndDate < input.StartDate)
        {
            TempData["Error"] = "The end date must be on or after the start date.";
            return RedirectToAction(nameof(Rates));
        }

        _db.BlackoutDates.Add(new BlackoutDate
        {
            RoomTypeId = input.RoomTypeId,
            StartDate = input.StartDate,
            EndDate = input.EndDate,
            Reason = input.Reason,
            IsActive = true
        });
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(AuditAction.Create, "BlackoutDate", null, null,
            new { input.RoomTypeId, input.StartDate, input.EndDate, input.Reason }, ct: ct);

        TempData["Success"] = "Blackout period added.";
        return RedirectToAction(nameof(Rates));
    }

    [HttpPost("/staff/rates/blackout/{id:int}/delete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteBlackout(int id, CancellationToken ct)
    {
        var b = await _db.BlackoutDates.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (b is null) return NotFound();

        _db.BlackoutDates.Remove(b);
        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(AuditAction.Delete, "BlackoutDate", id.ToString(), new { b.Reason }, null, ct: ct);
        TempData["Success"] = "Blackout period removed.";
        return RedirectToAction(nameof(Rates));
    }

    // ---------------- Amenities ----------------
    [HttpGet("/staff/amenities")]
    public async Task<IActionResult> Amenities(CancellationToken ct)
    {
        ViewBag.Settings = await _settings.GetAsync(ct);
        return View(await _db.Amenities.AsNoTracking().OrderBy(a => a.Category).ThenBy(a => a.Name).ToListAsync(ct));
    }

    [HttpPost("/staff/amenities/save"), ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveAmenity(int id, string name, string icon, string? category, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            TempData["Error"] = "Amenity name is required.";
            return RedirectToAction(nameof(Amenities));
        }

        Amenity entity;
        if (id == 0)
        {
            entity = new Amenity();
            _db.Amenities.Add(entity);
        }
        else
        {
            entity = await _db.Amenities.FirstOrDefaultAsync(a => a.Id == id, ct)
                ?? throw new InvalidOperationException("Amenity not found.");
        }

        entity.Name = name.Trim();
        entity.Icon = string.IsNullOrWhiteSpace(icon) ? "bi-check2" : icon.Trim();
        entity.Category = category;
        entity.IsActive = true;

        await _db.SaveChangesAsync(ct);
        TempData["Success"] = $"Amenity “{entity.Name}” saved.";
        return RedirectToAction(nameof(Amenities));
    }

    private static string Slugify(string value)
    {
        var lower = value.Trim().ToLowerInvariant();
        var chars = lower.Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray();
        var slug = new string(chars);
        while (slug.Contains("--")) slug = slug.Replace("--", "-");
        return slug.Trim('-');
    }
}
