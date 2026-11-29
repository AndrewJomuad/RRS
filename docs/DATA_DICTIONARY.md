# RRS — Data Dictionary

All timestamps are UTC. All money is `decimal(18,2)`. All dates are `date`.

## Users & identity

| Table | Column | Type | Notes |
|---|---|---|---|
| Users | Id | nvarchar(450) PK | Identity user id |
| | UserName / Email | nvarchar(256) | unique |
| | PasswordHash | nvarchar | PBKDF2 (Identity default) |
| | FirstName, LastName | nvarchar(100) | |
| | IsActive | bit | deactivated users cannot sign in |
| | LastLoginUtc | datetime2 | login history |
| | LockoutEnd, AccessFailedCount | | 5 failures → 15 min |
| Roles | Id, Name | | Guest, ReservationAgent, FrontDesk, Manager, Administrator |
| UserRoles | UserId, RoleId | composite PK | RBAC |
| Guests | Id PK, UserId FK→Users, FirstName, LastName, Email, Phone, Country, CreatedUtc | | profile for signed-in guests |

## Inventory

| Table | Column | Type | Notes |
|---|---|---|---|
| RoomTypes | Id PK, Name, Slug (unique), ShortDescription, Description, MaxAdults, MaxChildren, BedConfiguration, BaseRate decimal, IsActive, SortOrder | | |
| Rooms | Id PK, RoomNumber (unique), Floor, RoomTypeId FK, Status (Clean/Dirty/Occupied/OutOfService), IsActive, Notes | | |
| Amenities | Id PK, Name, Icon, Category, IsActive | | |
| RoomTypeAmenities | RoomTypeId FK, AmenityId FK | composite PK | |
| RoomPhotos | Id PK, RoomTypeId FK, Url, Caption, SortOrder | | |
| SeasonalRates | Id PK, RoomTypeId FK, Name, StartDate, EndDate, NightlyRate decimal, IsActive | | non-overlapping per type |
| BlackoutDates | Id PK, RoomTypeId FK (null = all types), StartDate, EndDate, Reason, IsActive | | |
| RoomNightInventories | Id PK, RoomTypeId FK, Night date, Capacity int, Allocated int | **unique (RoomTypeId, Night)** | the concurrency guard |
| RoomStatusHistory | Id PK, RoomId FK, FromStatus, ToStatus, ChangedUtc, ChangedByUserId, Note | | |

## Reservations

| Table | Column | Type | Notes |
|---|---|---|---|
| Reservations | Id PK | | |
| | ConfirmationNumber | nvarchar(24) unique | `RRS-YYMMDD-XXXXXX` |
| | GuestId FK→Guests (nullable) | | null for anonymous guest checkout |
| | GuestFirstName, GuestLastName, GuestEmail, GuestPhone, GuestCountry | | captured on the booking |
| | RoomTypeId FK, RoomId FK (nullable) | | room assigned at check-in |
| | CheckInDate, CheckOutDate | date | checkout is not an occupied night |
| | Adults, Children | int | ≤ type capacity |
| | SpecialRequests, Notes | nvarchar | |
| | BookingSource | int | Web, Mobile, Agent, WalkIn |
| | Status | int | Held, PendingPayment, Confirmed, CheckedIn, CheckedOut, Cancelled, NoShow |
| | PaymentStatus | int | Unpaid, Pending, DepositPaid, Paid, Failed, RefundPending, PartiallyRefunded, Refunded |
| | NightlyRateSnapshot, TaxRateSnapshot, ServiceChargeRateSnapshot, DepositRateSnapshot | decimal | frozen at booking |
| | CancellationPolicySnapshot | nvarchar | frozen policy text |
| | CancellationCutoffHoursSnapshot | int | |
| | RoomSubtotal, TaxAmount, ServiceChargeAmount, TotalAmount, AmountPaid | decimal(18,2) | `TotalAmount = RoomSubtotal + Tax + ServiceCharge` |
| | Currency | nvarchar(3) | single configurable currency |
| | Nights | int | |
| | CreatedUtc, ConfirmedUtc, CancelledUtc, CreatedByUserId | | |
| ReservationRateSnapshots | Id PK, ReservationId FK, Night, NightlyRate, RateSource, SeasonalRateId | | one row per night |
| ReservationHolds | Id PK, HoldToken (unique), RoomTypeId FK, CheckInDate, CheckOutDate, Quantity, CreatedUtc, ExpiresUtc, IsReleased, ReleasedUtc, SessionKey, ReservationId FK | | 10-minute default |
| RoomAssignments | Id PK, ReservationId FK, RoomId FK, AssignedUtc, AssignedByUserId, ReleasedUtc | | reassignment history |
| CheckInRecords | Id PK, ReservationId FK unique, RoomId, IdType, IdNumber, IdVerified bit, CheckedInUtc, CheckedInByUserId | | |
| CheckOutRecords | Id PK, ReservationId FK unique, OutstandingBalance, OverrideUsed bit, OverrideReason, CheckedOutUtc, CheckedOutByUserId | | |

## Money

| Table | Column | Notes |
|---|---|---|
| Payments | Id, ReservationId FK, Amount, Currency, Method, Kind (Full/Deposit/Balance), Status, GatewayName, GatewayReference, GatewayToken, CardBrand, CardLast4, ProcessedUtc, CreatedUtc, CreatedByUserId | never stores PAN or CVV |
| PaymentTransactions | Id, PaymentId FK, Type (Charge/Refund), Amount, Status, GatewayReference, RequestJson, ResponseJson, CreatedUtc | audit of gateway calls |
| Refunds | Id, PaymentId FK, ReservationId FK, Amount, Reason, Status (Pending/Approved/Processed/Failed), RequestedUtc, ProcessedUtc, ApprovedByUserId | partial refunds allowed |
| PaymentCallbackLogs | Id, GatewayReference, PayloadHash, SignatureValid, ProcessedUtc | idempotent callback ledger |
| IdempotencyKeys | Key PK, Scope, ResponseJson, StatusCode, CreatedUtc, ExpiresUtc | duplicate-submit protection |

## Ops

| Table | Column | Notes |
|---|---|---|
| NotificationTemplates | Id, Code (unique), Channel (Email/Sms), Subject, Body, IsActive | `{{Placeholder}}` syntax |
| NotificationLogs | Id, ReservationId FK, TemplateCode, Channel, Recipient, Subject, Body, Status (Pending/Sent/Failed), Attempts, LastAttemptUtc, Error, SentUtc | retries with backoff, max 3 |
| AuditLogs | Id, UserId, UserRole, Action (enum), Entity, EntityId, TimestampUtc, SourceIp, OldValues, NewValues, Reason | **append-only** |
| Settings | Key PK, Value, Description, UpdatedUtc, UpdatedByUserId | all business defaults |
| BackgroundJobRuns | Id, JobName, StartedUtc, FinishedUtc, Success, Message | job telemetry |

## Settings keys

`Booking.HoldMinutes` (10), `Booking.MaxStayNights` (30), `Booking.MaxAdvanceDays` (365),
`Booking.CheckInTime` (14:00), `Booking.CheckOutTime` (12:00),
`Pricing.TaxRate` (10), `Pricing.ServiceChargeRate` (5), `Pricing.DepositRate` (30),
`Pricing.Currency` (SGD),
`Cancellation.CutoffHours` (48), `Cancellation.LateChargeNights` (1), `Cancellation.PolicyText`,
`Security.StaffIdleMinutes` (15), `Security.GuestIdleMinutes` (30).
