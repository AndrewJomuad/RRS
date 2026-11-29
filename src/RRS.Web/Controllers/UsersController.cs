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

[Authorize(Policy = Policies.AdminOnly)]
public class UsersController : Controller
{
    private readonly UserManager<AppUser> _users;
    private readonly AppDbContext _db;
    private readonly IAuditService _audit;
    private readonly CurrentUserService _current;

    public UsersController(UserManager<AppUser> users, AppDbContext db, IAuditService audit, CurrentUserService current)
    {
        _users = users;
        _db = db;
        _audit = audit;
        _current = current;
    }

    [HttpGet("/staff/users")]
    public async Task<IActionResult> Index(string? q, string? role, CancellationToken ct)
    {
        var query = _users.Users.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(u => u.Email!.Contains(term) || u.FullName.Contains(term) || u.UserName!.Contains(term));
        }

        var list = await query.OrderBy(u => u.FullName).ToListAsync(ct);

        var roles = new Dictionary<string, IList<string>>();
        foreach (var u in list)
            roles[u.Id] = await _users.GetRolesAsync(u);

        if (!string.IsNullOrWhiteSpace(role))
            list = list.Where(u => roles.TryGetValue(u.Id, out var r) && r.Contains(role)).ToList();

        return View(new UserListViewModel { Users = list, Roles = roles, Query = q, Role = role });
    }

    [HttpGet("/staff/users/new")]
    public IActionResult Create() => View("Edit", new UserEditViewModel
    {
        User = new AppUser { IsActive = true, IsStaff = true },
        Role = Roles.FrontDesk,
        IsNew = true
    });

    [HttpGet("/staff/users/{id}/edit")]
    public async Task<IActionResult> Edit(string id, CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(id);
        if (user is null) return NotFound();

        var roles = await _users.GetRolesAsync(user);

        return View(new UserEditViewModel
        {
            User = user,
            Role = roles.FirstOrDefault() ?? Roles.Guest,
            IsNew = false
        });
    }

    [HttpPost("/staff/users/save"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(UserEditViewModel input, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(input.User.Email))
            ModelState.AddModelError("User.Email", "Email is required.");

        if (input.IsNew && string.IsNullOrWhiteSpace(input.Password))
            ModelState.AddModelError(nameof(input.Password), "A password is required for a new account.");

        if (!ModelState.IsValid) return View("Edit", input);

        if (input.IsNew)
        {
            if (await _users.FindByEmailAsync(input.User.Email!) is not null)
            {
                ModelState.AddModelError("User.Email", "An account with that email already exists.");
                return View("Edit", input);
            }

            var user = new AppUser
            {
                UserName = input.User.Email,
                Email = input.User.Email,
                EmailConfirmed = true,
                PhoneNumber = input.User.PhoneNumber,
                FullName = input.User.FullName,
                IsActive = true,
                IsStaff = input.Role != Roles.Guest,
                CreatedUtc = DateTime.UtcNow
            };

            var created = await _users.CreateAsync(user, input.Password!);
            if (!created.Succeeded)
            {
                foreach (var e in created.Errors) ModelState.AddModelError("", e.Description);
                return View("Edit", input);
            }

            await _users.AddToRoleAsync(user, input.Role);

            if (input.Role == Roles.Guest)
            {
                var parts = (user.FullName ?? "").Split(' ', 2);
                _db.Guests.Add(new Guest
                {
                    UserId = user.Id,
                    FirstName = parts.ElementAtOrDefault(0) ?? "Guest",
                    LastName = parts.ElementAtOrDefault(1) ?? "",
                    Email = user.Email!,
                    Phone = user.PhoneNumber ?? "",
                    CreatedUtc = DateTime.UtcNow
                });
                await _db.SaveChangesAsync(ct);
            }

            await _audit.LogAsync(AuditAction.Create, "User", user.Id, null,
                new { user.Email, Role = input.Role }, ct: ct);

            TempData["Success"] = $"Account for {user.Email} created.";
            return RedirectToAction(nameof(Index));
        }

        var existing = await _users.FindByIdAsync(input.User.Id);
        if (existing is null) return NotFound();

        existing.FullName = input.User.FullName;
        existing.PhoneNumber = input.User.PhoneNumber;
        existing.IsActive = input.User.IsActive;
        existing.IsStaff = input.Role != Roles.Guest;

        var update = await _users.UpdateAsync(existing);
        if (!update.Succeeded)
        {
            foreach (var e in update.Errors) ModelState.AddModelError("", e.Description);
            return View("Edit", input);
        }

        // Role change: remove old roles, add the new one.
        var currentRoles = await _users.GetRolesAsync(existing);
        if (!currentRoles.Contains(input.Role))
        {
            await _users.RemoveFromRolesAsync(existing, currentRoles);
            await _users.AddToRoleAsync(existing, input.Role);
        }

        if (!string.IsNullOrWhiteSpace(input.Password))
        {
            var token = await _users.GeneratePasswordResetTokenAsync(existing);
            await _users.ResetPasswordAsync(existing, token, input.Password);
        }

        await _audit.LogAsync(AuditAction.Update, "User", existing.Id,
            new { Roles = string.Join(",", currentRoles) },
            new { Role = input.Role, existing.IsActive }, ct: ct);

        TempData["Success"] = $"Account for {existing.Email} updated.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("/staff/users/{id}/toggle"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(string id, string? reason, CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(id);
        if (user is null) return NotFound();

        if (user.Id == _current.UserId)
        {
            TempData["Error"] = "You cannot deactivate your own account.";
            return RedirectToAction(nameof(Index));
        }

        user.IsActive = !user.IsActive;
        user.DeactivatedUtc = user.IsActive ? null : DateTime.UtcNow;
        user.DeactivationReason = user.IsActive ? null : reason;
        await _users.UpdateAsync(user);

        await _audit.LogAsync(AuditAction.Update, "User", id,
            new { IsActive = !user.IsActive }, new { user.IsActive }, reason, ct: ct);

        TempData["Success"] = $"{user.Email} is now {(user.IsActive ? "active" : "deactivated")}.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>
    /// Clears a staff member's two-factor authentication so they can re-enrol.
    /// Used when a phone is lost or replaced.
    /// </summary>
    [HttpPost("/staff/users/{id}/reset-mfa"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetMfa(string id, CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(id);
        if (user is null) return NotFound();

        await _users.SetTwoFactorEnabledAsync(user, false);
        await _users.ResetAuthenticatorKeyAsync(user);

        await _audit.LogAsync(AuditAction.Update, "User", id,
            new { TwoFactorEnabled = true }, new { TwoFactorEnabled = false },
            "Two-factor authentication reset by administrator", ct: ct);

        TempData["Success"] = $"Two-factor authentication reset for {user.Email}. They must enrol again at next sign-in.";
        return RedirectToAction(nameof(Edit), new { id });
    }

    /// <summary>Clears a lockout so a staff member can sign in again immediately.</summary>
    [HttpPost("/staff/users/{id}/unlock"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Unlock(string id, CancellationToken ct)
    {
        var user = await _users.FindByIdAsync(id);
        if (user is null) return NotFound();

        await _users.SetLockoutEndDateAsync(user, null);
        await _users.ResetAccessFailedCountAsync(user);

        await _audit.LogAsync(AuditAction.Update, "User", id,
            new { LockoutEnd = user.LockoutEnd }, new { LockoutEnd = (DateTimeOffset?)null },
            "Account unlocked by administrator", ct: ct);

        TempData["Success"] = $"{user.Email} has been unlocked.";
        return RedirectToAction(nameof(Edit), new { id });
    }

    [HttpGet("/staff/users/login-history")]
    public async Task<IActionResult> LoginHistory(string? q, CancellationToken ct)
    {
        var query = _db.LoginHistories.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(q)) query = query.Where(l => l.UserName.Contains(q));

        ViewBag.Query = q;
        return View(await query.OrderByDescending(l => l.TimestampUtc).Take(200).ToListAsync(ct));
    }
}
