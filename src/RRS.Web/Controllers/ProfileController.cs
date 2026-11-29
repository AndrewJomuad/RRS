using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;
using RRS.Infrastructure.Services;
using RRS.Web.Models;
using RRS.Web.Services;

namespace RRS.Web.Controllers;

[Authorize]
public class ProfileController : Controller
{
    private readonly UserManager<AppUser> _users;
    private readonly SignInManager<AppUser> _signIn;
    private readonly AppDbContext _db;
    private readonly ISettingsService _settings;
    private readonly IAuditService _audit;
    private readonly CurrentUserService _current;

    public ProfileController(UserManager<AppUser> users, SignInManager<AppUser> signIn, AppDbContext db,
        ISettingsService settings, IAuditService audit, CurrentUserService current)
    {
        _users = users;
        _signIn = signIn;
        _db = db;
        _settings = settings;
        _audit = audit;
        _current = current;
    }

    [HttpGet("/profile")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var user = await _current.GetUserAsync();
        if (user is null) return Challenge();

        var guest = await _db.Guests.FirstOrDefaultAsync(g => g.UserId == user.Id, ct);

        var recent = guest is null
            ? new List<Reservation>()
            : await _db.Reservations.AsNoTracking()
                .Include(r => r.RoomType)
                .Where(r => r.GuestId == guest.Id || r.GuestEmail == guest.Email)
                .OrderByDescending(r => r.CheckInDate).Take(5).ToListAsync(ct);

        return View(new ProfileViewModel
        {
            User = user,
            Guest = guest,
            ReservationCount = recent.Count,
            RecentReservations = recent
        });
    }

    [HttpPost("/profile"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(ProfileInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Please correct the highlighted fields.";
            return RedirectToAction(nameof(Index));
        }

        var user = await _current.GetUserAsync();
        if (user is null) return Challenge();

        user.FullName = $"{input.FirstName} {input.LastName}".Trim();
        user.PhoneNumber = input.Phone;
        await _users.UpdateAsync(user);

        var guest = await _db.Guests.FirstOrDefaultAsync(g => g.UserId == user.Id, ct);
        if (guest is null)
        {
            guest = new Guest { UserId = user.Id, Email = user.Email!, CreatedUtc = DateTime.UtcNow };
            _db.Guests.Add(guest);
        }

        guest.FirstName = input.FirstName;
        guest.LastName = input.LastName;
        guest.Phone = input.Phone;
        guest.Country = input.Country;
        guest.Address = input.Address;
        guest.City = input.City;
        guest.PostalCode = input.PostalCode;

        await _db.SaveChangesAsync(ct);
        await _audit.LogAsync(AuditAction.Update, "User", user.Id, null, new { Profile = true }, ct: ct);

        TempData["Success"] = "Your profile has been updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("/profile/password"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Please correct the highlighted fields.";
            return RedirectToAction(nameof(Index));
        }

        var user = await _current.GetUserAsync();
        if (user is null) return Challenge();

        var result = await _users.ChangePasswordAsync(user, input.CurrentPassword, input.NewPassword);
        if (!result.Succeeded)
        {
            TempData["Error"] = string.Join(" ", result.Errors.Select(e => e.Description));
            return RedirectToAction(nameof(Index));
        }

        await _signIn.RefreshSignInAsync(user);
        await _audit.LogAsync(AuditAction.Update, "User", user.Id, null, new { PasswordChanged = true }, ct: ct);

        TempData["Success"] = "Your password has been changed.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Enable or disable two-factor authentication for staff accounts.</summary>
    [HttpPost("/profile/mfa"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleMfa(bool enable, CancellationToken ct)
    {
        var user = await _current.GetUserAsync();
        if (user is null) return Challenge();

        if (!user.IsStaff)
        {
            TempData["Error"] = "Two-factor authentication is available for staff accounts.";
            return RedirectToAction(nameof(Index));
        }

        await _users.SetTwoFactorEnabledAsync(user, enable);
        await _audit.LogAsync(AuditAction.Update, "User", user.Id, null, new { TwoFactor = enable }, ct: ct);

        TempData["Success"] = enable
            ? "Two-factor authentication enabled. You will be asked for a code at next sign-in."
            : "Two-factor authentication disabled.";

        return RedirectToAction(nameof(Index));
    }
}
