namespace RRS.Infrastructure.Services;

public static class SettingKeys
{
    public const string HotelName = "Hotel.Name";
    public const string HotelTagline = "Hotel.Tagline";
    public const string HotelAddress = "Hotel.Address";
    public const string HotelPhone = "Hotel.Phone";
    public const string HotelEmail = "Hotel.Email";
    public const string HotelDescription = "Hotel.Description";
    public const string Currency = "Booking.Currency";
    public const string CurrencySymbol = "Booking.CurrencySymbol";

    public const string HoldMinutes = "Booking.HoldMinutes";
    public const string MaxStayNights = "Booking.MaxStayNights";
    public const string MaxAdvanceDays = "Booking.MaxAdvanceDays";
    public const string CheckInTime = "Booking.CheckInTime";
    public const string CheckOutTime = "Booking.CheckOutTime";
    public const string LowAvailabilityThreshold = "Booking.LowAvailabilityThreshold";

    public const string TaxRate = "Pricing.TaxRate";
    public const string ServiceChargeRate = "Pricing.ServiceChargeRate";
    public const string DepositRate = "Pricing.DepositRate";

    public const string CancellationCutoffHours = "Policy.CancellationCutoffHours";
    public const string ModificationCutoffHours = "Policy.ModificationCutoffHours";
    public const string LateCancellationChargeNights = "Policy.LateCancellationChargeNights";
    public const string NoShowChargeFullStay = "Policy.NoShowChargeFullStay";
    public const string CancellationPolicyText = "Policy.CancellationPolicyText";

    public const string StaffSessionMinutes = "Security.StaffSessionMinutes";
    public const string GuestSessionMinutes = "Security.GuestSessionMinutes";
    public const string LockoutMinutes = "Security.LockoutMinutes";
    public const string MaxFailedAttempts = "Security.MaxFailedAttempts";
    public const string RequireStaffMfa = "Security.RequireStaffMfa";

    public const string EmailEnabled = "Notifications.EmailEnabled";
    public const string SmsEnabled = "Notifications.SmsEnabled";
    public const string ReminderHoursBefore = "Notifications.ReminderHoursBefore";

    public const string PaymentGateway = "Payment.Gateway";
    public const string PaymentSandboxMode = "Payment.SandboxMode";
}

public sealed class HotelSettings
{
    public string HotelName { get; init; } = "The Meridian";
    public string HotelTagline { get; init; } = "";
    public string HotelAddress { get; init; } = "";
    public string HotelPhone { get; init; } = "";
    public string HotelEmail { get; init; } = "";
    public string HotelDescription { get; init; } = "";
    public string Currency { get; init; } = "USD";
    public string CurrencySymbol { get; init; } = "$";
    public int HoldMinutes { get; init; } = 10;
    public int MaxStayNights { get; init; } = 30;
    public int MaxAdvanceDays { get; init; } = 365;
    public string CheckInTime { get; init; } = "14:00";
    public string CheckOutTime { get; init; } = "12:00";
    public int LowAvailabilityThreshold { get; init; } = 5;
    public decimal TaxRate { get; init; } = 10m;
    public decimal ServiceChargeRate { get; init; } = 5m;
    public decimal DepositRate { get; init; } = 30m;
    public int CancellationCutoffHours { get; init; } = 48;
    public int ModificationCutoffHours { get; init; } = 48;
    public int LateCancellationChargeNights { get; init; } = 1;
    public bool NoShowChargeFullStay { get; init; } = true;
    public string CancellationPolicyText { get; init; } = "";
    public int StaffSessionMinutes { get; init; } = 15;
    public int GuestSessionMinutes { get; init; } = 30;
    public int LockoutMinutes { get; init; } = 15;
    public int MaxFailedAttempts { get; init; } = 5;
    public bool RequireStaffMfa { get; init; } = false;
    public bool EmailEnabled { get; init; } = true;
    public bool SmsEnabled { get; init; } = true;
    public int ReminderHoursBefore { get; init; } = 24;
    public string PaymentGateway { get; init; } = "Sandbox";
    public bool PaymentSandboxMode { get; init; } = true;
}
