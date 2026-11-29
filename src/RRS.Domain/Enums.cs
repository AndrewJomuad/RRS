namespace RRS.Domain;

public enum ReservationStatus
{
    Held = 0,
    PendingPayment = 1,
    Confirmed = 2,
    CheckedIn = 3,
    CheckedOut = 4,
    Cancelled = 5,
    NoShow = 6
}

public enum PaymentStatus
{
    Unpaid = 0,
    Pending = 1,
    DepositPaid = 2,
    Paid = 3,
    Failed = 4,
    RefundPending = 5,
    PartiallyRefunded = 6,
    Refunded = 7
}

public enum RoomStatus
{
    Clean = 0,
    Dirty = 1,
    Occupied = 2,
    OutOfService = 3
}

public enum BookingSource
{
    Web = 0,
    Mobile = 1,
    Agent = 2,
    WalkIn = 3
}

public enum PaymentMethod
{
    CreditCard = 0,
    DebitCard = 1,
    EWallet = 2,
    CashAtProperty = 3,
    CardAtProperty = 4,
    EWalletAtProperty = 5
}

public enum PaymentKind
{
    Full = 0,
    Deposit = 1,
    Balance = 2,
    AtProperty = 3
}

public enum PaymentTransactionStatus
{
    Initiated = 0,
    Succeeded = 1,
    Failed = 2,
    Cancelled = 3
}

public enum RefundStatus
{
    Pending = 0,
    Approved = 1,
    Processed = 2,
    Rejected = 3
}

public enum NotificationChannel
{
    Email = 0,
    Sms = 1
}

public enum NotificationStatus
{
    Queued = 0,
    Sent = 1,
    Failed = 2,
    Abandoned = 3
}

public enum NotificationEvent
{
    BookingConfirmation = 0,
    BookingCancellation = 1,
    DateModification = 2,
    PaymentFailure = 3,
    RefundStatusUpdate = 4,
    CheckInReminder = 5,
    PaymentReceipt = 6
}

public enum AuditAction
{
    Create = 0,
    Update = 1,
    Delete = 2,
    Login = 3,
    Logout = 4,
    LoginFailed = 5,
    Override = 6,
    Export = 7,
    Refund = 8,
    CheckIn = 9,
    CheckOut = 10,
    Cancel = 11
}

public static class Roles
{
    public const string Guest = "Guest";
    public const string ReservationAgent = "ReservationAgent";
    public const string FrontDesk = "FrontDesk";
    public const string Manager = "Manager";
    public const string Administrator = "Administrator";

    public static readonly string[] All =
    {
        Guest, ReservationAgent, FrontDesk, Manager, Administrator
    };

    public static readonly string[] Staff =
    {
        ReservationAgent, FrontDesk, Manager, Administrator
    };

    public static string Display(string role) => role switch
    {
        Guest => "Guest",
        ReservationAgent => "Reservation Agent",
        FrontDesk => "Front Desk",
        Manager => "Manager",
        Administrator => "Administrator",
        _ => role
    };
}

public static class Policies
{
    public const string StaffOnly = "StaffOnly";
    public const string FrontDeskOrAbove = "FrontDeskOrAbove";
    public const string ManagerOrAdmin = "ManagerOrAdmin";
    public const string AdminOnly = "AdminOnly";
    public const string AgentOrAbove = "AgentOrAbove";
}
