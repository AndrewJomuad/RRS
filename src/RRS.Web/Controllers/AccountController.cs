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

public class AccountController : Controller
{
    private readonly UserManager<AppUser> _users;
    private readonly SignInManager<AppUser> _signIn;
    private readonly AppDbContext _db;
    private readonly ISettingsService _settings;
    private readonly IAuditService _audit;
    private readonly CurrentUserService _current;
    private readonly ILogger<AccountController> _log;

    public AccountController(UserManager<AppUser> users, SignInManager<AppUser> signIn, AppDbContext db,
        ISettingsService settings, IAuditService audit, CurrentUserService current, ILogger<AccountController> log)
    {
        _users = users;
        _signIn = signIn;
        _db = db;
        _settings = settings;
        _audit = audit;
        _current = current;
        _log = log;
    }

    // ---------------- Register ----------------
    [HttpGet("/register")]
    public IActionResult Register(string? returnUrl = null)
    {
        ViewBag.ReturnUrl = returnUrl;
        return View(new RegisterViewModel());
    }

    [HttpPost("/register"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model, string? returnUrl, CancellationToken ct)
    {
        ViewBag.ReturnUrl = returnUrl;

        if (!ModelState.IsValid) return View(model);

        if (await _users.FindByEmailAsync(model.Email) is not null)
        {
            ModelState.AddModelError(nameof(model.Email), "An account with that email already exists.");
            return View(model);
        }

        var user = new AppUser
        {
            UserName = model.Email,
            Email = model.Email,
            EmailConfirmed = true,
            PhoneNumber = model.Phone,
            PhoneNumberConfirmed = true,
            FullName = $"{model.FirstName} {model.LastName}".Trim(),
            IsActive = true,
            IsStaff = false,
            CreatedUtc = DateTime.UtcNow
        };

        var result = await _users.CreateAsync(user, model.Password);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError("", e.Description);
            return View(model);
        }

        await _users.AddToRoleAsync(user, Roles.Guest);

        _db.Guests.Add(new Guest
        {
            UserId = user.Id,
            FirstName = model.FirstName,
            LastName = model.LastName,
            Email = model.Email,
            Phone = model.Phone,
            CreatedUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(ct);

        await _signIn.SignInAsync(user, isPersistent: false);
        await _audit.LogAsync(AuditAction.Create, "User", user.Id, null,
            new { user.Email, Role = Roles.Guest }, ct: ct);

        TempData["Success"] = "Welcome! Your account is ready.";
        return RedirectToLocal(returnUrl);
    }

    // ---------------- Login ----------------
    [HttpGet("/login")]
    public async Task<IActionResult> Login(string? returnUrl = null, bool timeout = false, CancellationToken ct = default)
    {
        if (_current.IsAuthenticated) return RedirectToAction("Index", "Home");

        ViewBag.Settings = await _settings.GetAsync(ct);
        return View(new LoginViewModel { ReturnUrl = returnUrl, TimedOut = timeout });
    }

    [HttpPost("/login"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken ct)
    {
        ViewBag.Settings = await _settings.GetAsync(ct);

        if (!ModelState.IsValid) return View(model);

        var user = model.UserName.Contains('@')
            ? await _users.FindByEmailAsync(model.UserName)
            : await _users.FindByNameAsync(model.UserName);

        if (user is null)
        {
            // Same message for unknown user and wrong password — no account enumeration.
            ModelState.AddModelError("", "Incorrect email or password.");
            await LogAttemptAsync(null, model.UserName, false, "Unknown account", ct);
            return View(model);
        }

        if (!user.IsActive)
        {
            ModelState.AddModelError("", "This account has been deactivated. Please contact the administrator.");
            await LogAttemptAsync(user.Id, model.UserName, false, "Account deactivated", ct);
            return View(model);
        }

        var result = await _signIn.PasswordSignInAsync(user, model.Password, model.RememberMe, lockoutOnFailure: true);

        if (result.Succeeded)
        {
            user.LastLoginUtc = DateTime.UtcNow;
            await _users.UpdateAsync(user);
            await LogAttemptAsync(user.Id, model.UserName, true, null, ct);
            await _audit.LogAsync(AuditAction.Login, "User", user.Id, ct: ct);

            // Staff with MFA enabled are sent to the second factor.
            if (user.IsStaff && user.TwoFactorEnabled)
                return RedirectToAction(nameof(Mfa), new { returnUrl = model.ReturnUrl });

            return RedirectToLocal(model.ReturnUrl);
        }

        if (result.RequiresTwoFactor)
            return RedirectToAction(nameof(Mfa), new { returnUrl = model.ReturnUrl });

        if (result.IsLockedOut)
        {
            ModelState.AddModelError("", "Too many failed attempts. This account is locked for 15 minutes.");
            await LogAttemptAsync(user.Id, model.UserName, false, "Locked out", ct);
            return View(model);
        }

        ModelState.AddModelError("", "Incorrect email or password.");
        await LogAttemptAsync(user.Id, model.UserName, false, "Bad password", ct);
        return View(model);
    }

    // ---------------- MFA ----------------
    [HttpGet("/login/mfa")]
    public IActionResult Mfa(string? returnUrl = null)
    {
        ViewBag.ReturnUrl = returnUrl;
        return View();
    }

    [HttpPost("/login/mfa"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Mfa(string code, string? returnUrl, CancellationToken ct)
    {
        var user = await _signIn.GetTwoFactorAuthenticationUserAsync();
        if (user is null) return RedirectToAction(nameof(Login));

        var result = await _signIn.TwoFactorAuthenticatorSignInAsync(code, false, false);
        if (result.Succeeded)
        {
            await _audit.LogAsync(AuditAction.Login, "User", user.Id, null, new { Mfa = true }, ct: ct);
            return RedirectToLocal(returnUrl);
        }

        ModelState.AddModelError("", "That code is not valid. Please try again.");
        ViewBag.ReturnUrl = returnUrl;
        return View();
    }

    // ---------------- Logout ----------------
    [HttpPost("/logout"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        var id = _current.UserId;
        await _signIn.SignOutAsync();
        HttpContext.Session.Clear();
        if (id is not null) await _audit.LogAsync(AuditAction.Logout, "User", id, ct: ct);
        return RedirectToAction("Index", "Home");
    }

    // ---------------- Password reset ----------------
    [HttpGet("/forgot-password")]
    public IActionResult ForgotPassword() => View(new ForgotPasswordViewModel());

    [HttpPost("/forgot-password"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await _users.FindByEmailAsync(model.Email);

        // Always show the same confirmation — never reveal whether an account exists.
        if (user is not null && user.IsActive)
        {
            var token = await _users.GeneratePasswordResetTokenAsync(user);
            var link = Url.Action(nameof(ResetPassword), "Account",
                new { email = model.Email, token }, Request.Scheme);

            _log.LogInformation("Password reset link for {Email}: {Link}", model.Email, link);
            TempData["ResetLink"] = link;
        }

        TempData["Success"] = "If that email is registered, a reset link has been sent.";
        return RedirectToAction(nameof(ForgotPasswordConfirmation));
    }

    [HttpGet("/forgot-password/confirmation")]
    public IActionResult ForgotPasswordConfirmation() => View();

    [HttpGet("/reset-password")]
    public IActionResult ResetPassword(string email, string token)
    {
        if (string.IsNullOrEmpty(email) || string.IsNullOrEmpty(token))
            return RedirectToAction(nameof(Login));

        return View(new ResetPasswordViewModel { Email = email, Token = token });
    }

    [HttpPost("/reset-password"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model, CancellationToken ct)
    {
        if (!ModelState.IsValid) return View(model);

        var user = await _users.FindByEmailAsync(model.Email);
        if (user is null)
        {
            TempData["Success"] = "Your password has been reset. Please sign in.";
            return RedirectToAction(nameof(Login));
        }

        var result = await _users.ResetPasswordAsync(user, model.Token, model.Password);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError("", e.Description);
            return View(model);
        }

        await _audit.LogAsync(AuditAction.Update, "User", user.Id, null, new { PasswordReset = true }, ct: ct);
        TempData["Success"] = "Your password has been reset. Please sign in.";
        return RedirectToAction(nameof(Login));
    }

    // ---------------- Access denied ----------------
    [HttpGet("/access-denied")]
    public IActionResult AccessDenied() => View();

    // ---------------- Helpers ----------------
    private IActionResult RedirectToLocal(string? returnUrl)
    {
        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)) return Redirect(returnUrl);

        if (_current.IsStaff) return RedirectToAction("Index", "Dashboard");
        return RedirectToAction("Index", "Home");
    }

    private async Task LogAttemptAsync(string? userId, string userName, bool success, string? reason, CancellationToken ct)
    {
        _db.LoginHistories.Add(new LoginHistory
        {
            UserId = userId,
            UserName = userName,
            Success = success,
            FailureReason = reason,
            TimestampUtc = DateTime.UtcNow,
            IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString(),
            UserAgent = Request.Headers.UserAgent.ToString() is { Length: > 0 } ua
                ? ua[..Math.Min(ua.Length, 400)] : null
        });
        await _db.SaveChangesAsync(ct);
    }
}
