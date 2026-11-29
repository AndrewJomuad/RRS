using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using RRS.Domain;
using RRS.Domain.Entities;

namespace RRS.Web.Services;

public class CurrentUserService
{
    private readonly IHttpContextAccessor _http;
    private readonly UserManager<AppUser> _users;

    public CurrentUserService(IHttpContextAccessor http, UserManager<AppUser> users)
    {
        _http = http;
        _users = users;
    }

    public ClaimsPrincipal? Principal => _http.HttpContext?.User;
    public bool IsAuthenticated => Principal?.Identity?.IsAuthenticated == true;
    public string? UserId => Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
    public string? UserName => Principal?.Identity?.Name;

    public bool IsInRole(string role) => Principal?.IsInRole(role) == true;
    public bool IsStaff => Roles.Staff.Any(IsInRole);
    public bool IsAdmin => IsInRole(Roles.Administrator);
    public bool IsManager => IsInRole(Roles.Manager);
    public bool IsFrontDesk => IsInRole(Roles.FrontDesk);
    public bool IsAgent => IsInRole(Roles.ReservationAgent);
    public bool IsGuest => IsInRole(Roles.Guest);

    public string DisplayRole =>
        Roles.All.FirstOrDefault(IsInRole) is { } r ? Roles.Display(r) : "Guest";

    public string PrimaryRole => DisplayRole;

    public string DisplayName =>
        Principal?.FindFirstValue("rrs_fullname") is { Length: > 0 } n ? n
        : UserName ?? "Guest";

    public string Initials
    {
        get
        {
            var parts = DisplayName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "?";
            if (parts.Length == 1) return parts[0][..1].ToUpperInvariant();
            return (parts[0][..1] + parts[^1][..1]).ToUpperInvariant();
        }
    }

    public async Task<AppUser?> GetUserAsync()
        => UserId is null ? null : await _users.FindByIdAsync(UserId);
}

/// <summary>
/// Adds the display name and staff flag as claims so views and policies can use them
/// without a database round-trip.
/// </summary>
public class RoleClaimsTransformation : IClaimsTransformation
{
    private readonly UserManager<AppUser> _users;

    public RoleClaimsTransformation(UserManager<AppUser> users) => _users = users;

    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true) return principal;
        if (principal.HasClaim(c => c.Type == "rrs_fullname")) return principal;

        var user = await _users.GetUserAsync(principal);
        if (user is null) return principal;

        var identity = (ClaimsIdentity)principal.Identity;
        identity.AddClaim(new Claim("rrs_fullname", user.FullName));
        identity.AddClaim(new Claim("rrs_staff", user.IsStaff ? "true" : "false"));
        return principal;
    }
}
