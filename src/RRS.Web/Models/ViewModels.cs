using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using System.ComponentModel.DataAnnotations;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Services;

namespace RRS.Web.Models;

// ---------------- Home / search ----------------
public class HomeViewModel
{
    public HotelSettings Settings { get; set; } = new();
    public IReadOnlyList<RoomType> FeaturedRoomTypes { get; set; } = Array.Empty<RoomType>();
    public SearchFormModel Search { get; set; } = new();
    public int TotalRooms { get; set; }
    public int RoomTypeCount { get; set; }
}

public class SearchFormModel
{
    [Required, DataType(DataType.Date)]
    public DateOnly CheckIn { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));

    [Required, DataType(DataType.Date)]
    public DateOnly CheckOut { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3));

    [Range(1, 12, ErrorMessage = "Select between 1 and 12 adults.")]
    public int Adults { get; set; } = 2;

    [Range(0, 8, ErrorMessage = "Select between 0 and 8 children.")]
    public int Children { get; set; }

    public int? RoomTypeId { get; set; }
    public string? Sort { get; set; }
    public decimal? MinPrice { get; set; }
    public decimal? MaxPrice { get; set; }
    public int? MinCapacity { get; set; }
}

public class SearchResultsViewModel
{
    public HotelSettings Settings { get; set; } = new();
    public SearchFormModel Form { get; set; } = new();
    public AvailabilityResult Result { get; set; } = null!;
    public IReadOnlyList<RoomTypeAvailability> Items { get; set; } = Array.Empty<RoomTypeAvailability>();
    public IReadOnlyList<RoomType> AllRoomTypes { get; set; } = Array.Empty<RoomType>();
    public string? Error { get; set; }
}

public class RoomDetailsViewModel
{
    public HotelSettings Settings { get; set; } = new();
    public RoomType RoomType { get; set; } = null!;
    public SearchFormModel Form { get; set; } = new();
    public PriceQuote? Quote { get; set; }
    public int Remaining { get; set; }
    public IReadOnlyList<RoomType> OtherRoomTypes { get; set; } = Array.Empty<RoomType>();
    public IReadOnlyList<SeasonalRate> SeasonalRates { get; set; } = Array.Empty<SeasonalRate>();
}

// ---------------- Booking / checkout ----------------
public class BookingStartViewModel
{
    public HotelSettings Settings { get; set; } = new();
    public RoomType RoomType { get; set; } = null!;
    public SearchFormModel Form { get; set; } = new();
    public PriceQuote Quote { get; set; } = null!;
    public string HoldToken { get; set; } = "";
    public DateTime HoldExpiresUtc { get; set; }
    public int HoldMinutes { get; set; }
}

public class GuestDetailsInput
{
    [Required(ErrorMessage = "First name is required."), StringLength(100)]
    [Display(Name = "First name")]
    public string FirstName { get; set; } = "";

    [Required(ErrorMessage = "Last name is required."), StringLength(100)]
    [Display(Name = "Last name")]
    public string LastName { get; set; } = "";

    [Required(ErrorMessage = "Email is required."), EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(256)]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Phone number is required."), Phone(ErrorMessage = "Enter a valid phone number.")]
    [StringLength(40)]
    [Display(Name = "Phone")]
    public string Phone { get; set; } = "";

    [StringLength(100)]
    public string? Country { get; set; }

    [StringLength(1000)]
    [Display(Name = "Special requests")]
    public string? SpecialRequests { get; set; }

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please accept the terms and cancellation policy.")]
    [Display(Name = "I accept the terms and cancellation policy")]
    public bool AcceptTerms { get; set; }

    [Display(Name = "Create an account so I can manage this booking online")]
    public bool CreateAccount { get; set; }

    [StringLength(100, MinimumLength = 8)]
    [DataType(DataType.Password)]
    public string? Password { get; set; }
}

public class CheckoutViewModel
{
    // Display-only data supplied by the controller; never bound from the request.
    [ValidateNever] public HotelSettings Settings { get; set; } = new();
    [ValidateNever] public RoomType RoomType { get; set; } = null!;
    [ValidateNever] public SearchFormModel Form { get; set; } = new();
    [ValidateNever] public PriceQuote Quote { get; set; } = null!;
    public string HoldToken { get; set; } = "";
    public DateTime HoldExpiresUtc { get; set; }
    public GuestDetailsInput Guest { get; set; } = new();
    public PaymentKind PaymentKind { get; set; } = PaymentKind.Full;
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.CreditCard;
    public bool IsSignedIn { get; set; }
    public string? Error { get; set; }
}

public class ConfirmationViewModel
{
    public HotelSettings Settings { get; set; } = new();
    public Reservation Reservation { get; set; } = null!;
    public bool JustCreated { get; set; }
    public bool IsSandboxPayment { get; set; }
}

// ---------------- Guest account ----------------
public class RegisterViewModel
{
    [Required, StringLength(100), Display(Name = "First name")]
    public string FirstName { get; set; } = "";

    [Required, StringLength(100), Display(Name = "Last name")]
    public string LastName { get; set; } = "";

    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = "";

    [Required, Phone, StringLength(40)]
    public string Phone { get; set; } = "";

    [Required, StringLength(100, MinimumLength = 8)]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Required, DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = "";

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please accept the terms.")]
    public bool AcceptTerms { get; set; }
}

public class LoginViewModel
{
    [Required, Display(Name = "Email or username")]
    public string UserName { get; set; } = "";

    [Required, DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Display(Name = "Remember me")]
    public bool RememberMe { get; set; }

    public string? ReturnUrl { get; set; }
    public bool TimedOut { get; set; }
}

public class ForgotPasswordViewModel
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";
}

public class ResetPasswordViewModel
{
    [Required] public string Email { get; set; } = "";
    [Required] public string Token { get; set; } = "";

    [Required, StringLength(100, MinimumLength = 8), DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Required, DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
    public string ConfirmPassword { get; set; } = "";
}

public class ProfileViewModel
{
    public AppUser User { get; set; } = null!;
    public Guest? Guest { get; set; }
    public int ReservationCount { get; set; }
    public IReadOnlyList<Reservation> RecentReservations { get; set; } = Array.Empty<Reservation>();
}

public class ProfileInput
{
    [Required, StringLength(100)] public string FirstName { get; set; } = "";
    [Required, StringLength(100)] public string LastName { get; set; } = "";
    [Required, Phone, StringLength(40)] public string Phone { get; set; } = "";
    [StringLength(100)] public string? Country { get; set; }
    [StringLength(300)] public string? Address { get; set; }
    [StringLength(100)] public string? City { get; set; }
    [StringLength(30)] public string? PostalCode { get; set; }
}

public class ChangePasswordInput
{
    [Required, DataType(DataType.Password), Display(Name = "Current password")]
    public string CurrentPassword { get; set; } = "";

    [Required, StringLength(100, MinimumLength = 8), DataType(DataType.Password), Display(Name = "New password")]
    public string NewPassword { get; set; } = "";

    [Required, DataType(DataType.Password), Compare(nameof(NewPassword), ErrorMessage = "Passwords do not match.")]
    [Display(Name = "Confirm new password")]
    public string ConfirmPassword { get; set; } = "";
}

public class MyReservationsViewModel
{
    public HotelSettings Settings { get; set; } = new();
    public IReadOnlyList<Reservation> Reservations { get; set; } = Array.Empty<Reservation>();
    public string? Status { get; set; }
    public string? Query { get; set; }
}

public class ReservationDetailViewModel
{
    public HotelSettings Settings { get; set; } = new();
    public Reservation Reservation { get; set; } = null!;
    public bool CanModify { get; set; }
    public bool CanCancel { get; set; }
    public CancellationQuote? CancellationQuote { get; set; }
    public string? Error { get; set; }
    public string? Success { get; set; }
    public bool IsStaffView { get; set; }
}

public class ModifyDatesInput
{
    [Required, DataType(DataType.Date), Display(Name = "New check-in")]
    public DateOnly CheckIn { get; set; }

    [Required, DataType(DataType.Date), Display(Name = "New check-out")]
    public DateOnly CheckOut { get; set; }

    [StringLength(500)]
    public string? Reason { get; set; }
}

public class CancelInput
{
    [Required(ErrorMessage = "Please tell us why you are cancelling."), StringLength(500)]
    public string Reason { get; set; } = "";

    [Range(typeof(bool), "true", "true", ErrorMessage = "Please confirm the cancellation.")]
    public bool Confirm { get; set; }

    public bool WaiveFee { get; set; }
    public string? OverrideReason { get; set; }
}

// ---------------- Payment ----------------
public class SandboxCheckoutViewModel
{
    public HotelSettings Settings { get; set; } = new();
    public Payment Payment { get; set; } = null!;
    public Reservation Reservation { get; set; } = null!;
    public string Reference { get; set; } = "";
    public string ReturnUrl { get; set; } = "";
    public string Payload { get; set; } = "";
    public string Signature { get; set; } = "";
}

// ---------------- Staff / admin ----------------
public class StaffDashboardViewModel
{
    public HotelSettings Settings { get; set; } = new();
    public DashboardStats Stats { get; set; } = null!;
    public IReadOnlyList<Reservation> Arrivals { get; set; } = Array.Empty<Reservation>();
    public IReadOnlyList<Reservation> Departures { get; set; } = Array.Empty<Reservation>();
    public IReadOnlyList<AuditLog> RecentActivity { get; set; } = Array.Empty<AuditLog>();
}

public class ReservationListViewModel
{
    public HotelSettings Settings { get; set; } = new();
    public IReadOnlyList<Reservation> Reservations { get; set; } = Array.Empty<Reservation>();
    public string? Query { get; set; }
    public string? Status { get; set; }
    public string? PaymentStatus { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public int TotalCount { get; set; }
    public int TotalPages => PageSize <= 0 ? 1 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public class FrontDeskViewModel
{
    public HotelSettings Settings { get; set; } = new();
    public IReadOnlyList<Reservation> Arrivals { get; set; } = Array.Empty<Reservation>();
    public IReadOnlyList<Reservation> Departures { get; set; } = Array.Empty<Reservation>();
    public IReadOnlyList<Reservation> InHouse { get; set; } = Array.Empty<Reservation>();
    public IReadOnlyList<Room> Rooms { get; set; } = Array.Empty<Room>();
    public DateOnly Today { get; set; }
    public int OccupiedCount { get; set; }
    public int AvailableCount { get; set; }
    public int DirtyCount { get; set; }
    public int OutOfServiceCount { get; set; }
}

public class CheckInViewModel
{
    public HotelSettings Settings { get; set; } = new();
    public Reservation Reservation { get; set; } = null!;
    public IReadOnlyList<Room> AvailableRooms { get; set; } = Array.Empty<Room>();
    public int? RoomId { get; set; }
    public string IdDocumentType { get; set; } = "Passport";
    public string IdDocumentNumber { get; set; } = "";
    public bool IdVerified { get; set; }
    public string? Notes { get; set; }
    public string? Error { get; set; }
}

public class CheckOutViewModel
{
    public HotelSettings Settings { get; set; } = new();
    public Reservation Reservation { get; set; } = null!;
    public decimal Balance { get; set; }
    public bool OverrideBalance { get; set; }
    public string? OverrideReason { get; set; }
    public string? Error { get; set; }
}

public class WalkInViewModel
{
    public HotelSettings Settings { get; set; } = new();
    public SearchFormModel Form { get; set; } = new();
    public IReadOnlyList<RoomTypeAvailability> Available { get; set; } = Array.Empty<RoomTypeAvailability>();
    public GuestDetailsInput Guest { get; set; } = new();
    public int? RoomTypeId { get; set; }
    public PaymentMethod PaymentMethod { get; set; } = PaymentMethod.CashAtProperty;
    public decimal AmountPaid { get; set; }
    public bool CheckInImmediately { get; set; }
    public string? Error { get; set; }
    public bool Searched { get; set; }
}

public class RoomBoardViewModel
{
    public HotelSettings Settings { get; set; } = new();
    public IReadOnlyList<Room> Rooms { get; set; } = Array.Empty<Room>();
    public IReadOnlyList<RoomType> RoomTypes { get; set; } = Array.Empty<RoomType>();
    public Dictionary<int, Reservation> Occupants { get; set; } = new();
    public DateTime GeneratedUtc { get; set; }
}

public class RoomTypeEditViewModel
{
    public RoomType RoomType { get; set; } = new();
    public IReadOnlyList<Amenity> AllAmenities { get; set; } = Array.Empty<Amenity>();
    public List<int> SelectedAmenityIds { get; set; } = new();
    public string? PhotoUrls { get; set; }
    public bool IsNew { get; set; }
}

public class RoomEditViewModel
{
    public Room Room { get; set; } = new();
    public IReadOnlyList<RoomType> RoomTypes { get; set; } = Array.Empty<RoomType>();
    public bool IsNew { get; set; }
}

public class RateManagementViewModel
{
    public HotelSettings Settings { get; set; } = new();
    public IReadOnlyList<RoomType> RoomTypes { get; set; } = Array.Empty<RoomType>();
    public IReadOnlyList<SeasonalRate> SeasonalRates { get; set; } = Array.Empty<SeasonalRate>();
    public IReadOnlyList<BlackoutDate> BlackoutDates { get; set; } = Array.Empty<BlackoutDate>();
    public string? Error { get; set; }
    public string? Success { get; set; }
}

public class SeasonalRateInput
{
    [Required] public int RoomTypeId { get; set; }
    [Required, StringLength(120)] public string Name { get; set; } = "";
    [Required, DataType(DataType.Date)] public DateOnly StartDate { get; set; }
    [Required, DataType(DataType.Date)] public DateOnly EndDate { get; set; }
    [Range(0, 1000000, ErrorMessage = "Enter a valid nightly rate.")] public decimal NightlyRate { get; set; }
}

public class BlackoutInput
{
    public int? RoomTypeId { get; set; }
    [Required, DataType(DataType.Date)] public DateOnly StartDate { get; set; }
    [Required, DataType(DataType.Date)] public DateOnly EndDate { get; set; }
    [Required, StringLength(300)] public string Reason { get; set; } = "";
}

public class ReportViewModel
{
    public HotelSettings Settings { get; set; } = new();
    public string ReportKey { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public int? RoomTypeId { get; set; }
    public IReadOnlyList<RoomType> RoomTypes { get; set; } = Array.Empty<RoomType>();
    public IReadOnlyList<string> Headers { get; set; } = Array.Empty<string>();
    public IReadOnlyList<IReadOnlyList<string>> Rows { get; set; } = Array.Empty<IReadOnlyList<string>>();
    public IReadOnlyList<(string Label, string Value)> Summary { get; set; } = Array.Empty<(string, string)>();
    public IReadOnlyList<(string Label, decimal Value)> ChartData { get; set; } = Array.Empty<(string, decimal)>();
    public string ChartLabel { get; set; } = "";
    public bool HasViolations { get; set; }
}

public class UserListViewModel
{
    public IReadOnlyList<AppUser> Users { get; set; } = Array.Empty<AppUser>();
    public Dictionary<string, IList<string>> Roles { get; set; } = new();
    public string? Query { get; set; }
    public string? Role { get; set; }
}

public class UserEditViewModel
{
    public AppUser User { get; set; } = new();
    public string Role { get; set; } = Roles.Guest;
    public bool IsNew { get; set; }
    public string? Password { get; set; }
    public string? Error { get; set; }
}

public class SettingsViewModel
{
    public IReadOnlyList<Setting> Settings { get; set; } = Array.Empty<Setting>();
    public Dictionary<string, string> Values { get; set; } = new();
    public string? Success { get; set; }
    public string? Error { get; set; }
}

public class AuditLogViewModel
{
    public IReadOnlyList<AuditLog> Logs { get; set; } = Array.Empty<AuditLog>();
    public string? Query { get; set; }
    public string? Entity { get; set; }
    public DateOnly? From { get; set; }
    public DateOnly? To { get; set; }
    public int Page { get; set; } = 1;
    public int TotalCount { get; set; }
    public int PageSize { get; set; } = 50;
    public int TotalPages => PageSize <= 0 ? 1 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}

public class NotificationLogViewModel
{
    public IReadOnlyList<NotificationLog> Logs { get; set; } = Array.Empty<NotificationLog>();
    public IReadOnlyList<NotificationTemplate> Templates { get; set; } = Array.Empty<NotificationTemplate>();
    public string? Status { get; set; }
    public int FailedCount { get; set; }
}

public class TemplateEditViewModel
{
    public NotificationTemplate Template { get; set; } = new();
    public bool IsNew { get; set; }
}

public class RefundListViewModel
{
    public HotelSettings Settings { get; set; } = new();
    public IReadOnlyList<Refund> Refunds { get; set; } = Array.Empty<Refund>();
    public string? Status { get; set; }
    public decimal PendingTotal { get; set; }
}

public class PagerModel
{
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
    public int TotalCount { get; set; }
    public int TotalPages => PageSize <= 0 ? 1 : Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
    public string BaseUrl { get; set; } = "";
    public string PageParam { get; set; } = "page";

    public string UrlFor(int page)
    {
        var p = Math.Clamp(page, 1, TotalPages);
        if (string.IsNullOrEmpty(BaseUrl)) return $"?{PageParam}={p}";
        var sep = BaseUrl.Contains('?') ? "&" : "?";
        return $"{BaseUrl}{sep}{PageParam}={p}";
    }
}
