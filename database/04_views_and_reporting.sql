/* ============================================================================
   RRS - Room Reservation System
   04_views_and_reporting.sql
   ----------------------------------------------------------------------------
   Reporting views used by the SQL Server reporting layer and by anyone working
   in SSMS. The application's own reports are computed in the service layer so
   they can be filtered and exported consistently, but these views give the same
   numbers directly in SQL for reconciliation and ad-hoc analysis.

   Status values (stored as int):
     ReservationStatus: 0 Held, 1 PendingPayment, 2 Confirmed, 3 CheckedIn,
                        4 CheckedOut, 5 Cancelled, 6 NoShow
     PaymentStatus:     0 Unpaid, 1 Pending, 2 DepositPaid, 3 Paid, 4 Failed,
                        5 RefundPending, 6 PartiallyRefunded, 7 Refunded
     RoomStatus:        0 Clean, 1 Dirty, 2 Occupied, 3 OutOfService
     BookingSource:     0 Web, 1 Mobile, 2 Agent, 3 WalkIn
     PaymentMethod:     0 CreditCard, 1 DebitCard, 2 EWallet, 3 CashAtProperty,
                        4 CardAtProperty, 5 EWalletAtProperty

   Run after 02_schema_and_migrations.sql.
   ============================================================================ */

USE [RRS];
GO

SET NOCOUNT ON;
GO

/* ----------------------------------------------------------------------------
   vw_ReservationDetail - one row per reservation with its room type and room.
   ---------------------------------------------------------------------------- */
CREATE OR ALTER VIEW [dbo].[vw_ReservationDetail]
AS
SELECT
    r.[Id]                              AS ReservationId,
    r.[ConfirmationNumber],
    r.[GuestFirstName] + N' ' + r.[GuestLastName] AS GuestName,
    r.[GuestEmail],
    r.[GuestPhone],
    r.[GuestCountry],
    rt.[Name]                           AS RoomType,
    rt.[Id]                             AS RoomTypeId,
    rm.[RoomNumber],
    r.[CheckInDate],
    r.[CheckOutDate],
    r.[Nights],
    r.[Adults],
    r.[Children],
    r.[Status]                          AS StatusCode,
    CASE r.[Status]
        WHEN 0 THEN N'Held'          WHEN 1 THEN N'Pending Payment'
        WHEN 2 THEN N'Confirmed'     WHEN 3 THEN N'Checked-In'
        WHEN 4 THEN N'Checked-Out'   WHEN 5 THEN N'Cancelled'
        WHEN 6 THEN N'No-Show'       ELSE N'Unknown' END AS StatusName,
    r.[PaymentStatus]                   AS PaymentStatusCode,
    CASE r.[PaymentStatus]
        WHEN 0 THEN N'Unpaid'            WHEN 1 THEN N'Pending'
        WHEN 2 THEN N'Deposit Paid'      WHEN 3 THEN N'Paid'
        WHEN 4 THEN N'Failed'            WHEN 5 THEN N'Refund Pending'
        WHEN 6 THEN N'Partially Refunded' WHEN 7 THEN N'Refunded'
        ELSE N'Unknown' END AS PaymentStatusName,
    r.[BookingSource]                   AS SourceCode,
    CASE r.[BookingSource]
        WHEN 0 THEN N'Web' WHEN 1 THEN N'Mobile'
        WHEN 2 THEN N'Agent' WHEN 3 THEN N'Walk-in' ELSE N'Unknown' END AS SourceName,
    r.[RoomSubtotal],
    r.[TaxAmount],
    r.[ServiceChargeAmount],
    r.[TotalAmount],
    r.[AmountPaid],
    CAST(r.[TotalAmount] - r.[AmountPaid] AS decimal(18,2)) AS OutstandingBalance,
    r.[RefundedAmount],
    r.[Currency],
    r.[SpecialRequests],
    r.[CreatedUtc],
    r.[ConfirmedUtc],
    r.[CheckedInUtc],
    r.[CheckedOutUtc],
    r.[CancelledUtc],
    r.[CancellationReason],
    r.[CancellationFee]
FROM [dbo].[Reservations] r
JOIN [dbo].[RoomTypes] rt ON rt.[Id] = r.[RoomTypeId]
LEFT JOIN [dbo].[Rooms] rm ON rm.[Id] = r.[AssignedRoomId];
GO

/* ----------------------------------------------------------------------------
   vw_OccupiedNight - one row per reservation per occupied night.
   This is the basis of the occupancy report and of the integrity check.
   The check-out date is deliberately excluded (BR-03).
   ---------------------------------------------------------------------------- */
CREATE OR ALTER VIEW [dbo].[vw_OccupiedNight]
AS
WITH nights AS (
    SELECT r.[Id] AS ReservationId,
           r.[ConfirmationNumber],
           r.[RoomTypeId],
           r.[AssignedRoomId],
           r.[Status],
           r.[CheckInDate],
           r.[CheckOutDate],
           r.[TotalAmount],
           r.[Nights],
           r.[CheckInDate] AS [Night]
    FROM [dbo].[Reservations] r
    WHERE r.[Status] IN (2, 3, 4)          -- Confirmed, Checked-In, Checked-Out
      AND r.[CheckOutDate] > r.[CheckInDate]

    UNION ALL

    SELECT n.[ReservationId], n.[ConfirmationNumber], n.[RoomTypeId], n.[AssignedRoomId],
           n.[Status], n.[CheckInDate], n.[CheckOutDate], n.[TotalAmount], n.[Nights],
           DATEADD(day, 1, n.[Night])
    FROM nights n
    WHERE DATEADD(day, 1, n.[Night]) < n.[CheckOutDate]
)
SELECT [ReservationId], [ConfirmationNumber], [RoomTypeId], [AssignedRoomId],
       [Status], [CheckInDate], [CheckOutDate], [TotalAmount], [Nights], [Night]
FROM nights
WHERE [Night] < [CheckOutDate];
GO

/* ----------------------------------------------------------------------------
   vw_DailyOccupancy - occupancy, ADR and revenue per night.
   ---------------------------------------------------------------------------- */
CREATE OR ALTER VIEW [dbo].[vw_DailyOccupancy]
AS
WITH room_counts AS (
    SELECT COUNT(*) AS TotalRooms,
           SUM(CASE WHEN [Status] = 3 THEN 1 ELSE 0 END) AS OutOfService
    FROM [dbo].[Rooms] WHERE [IsActive] = 1
),
per_night AS (
    SELECT [Night],
           COUNT(*) AS Occupied,
           SUM(CASE WHEN [Nights] > 0
                    THEN CAST([TotalAmount] / [Nights] AS decimal(18,2)) ELSE 0 END) AS Revenue
    FROM [dbo].[vw_OccupiedNight]
    GROUP BY [Night]
)
SELECT p.[Night]                                   AS [Date],
       c.[TotalRooms],
       p.[Occupied],
       c.[TotalRooms] - c.[OutOfService] - p.[Occupied] AS [Available],
       c.[OutOfService],
       CAST(CASE WHEN c.[TotalRooms] - c.[OutOfService] = 0 THEN 0
                 ELSE p.[Occupied] * 100.0 / (c.[TotalRooms] - c.[OutOfService]) END AS decimal(5,1)) AS [OccupancyPercent],
       CAST(CASE WHEN p.[Occupied] = 0 THEN 0
                 ELSE p.[Revenue] / p.[Occupied] END AS decimal(18,2)) AS [ADR],
       p.[Revenue]
FROM per_night p CROSS JOIN room_counts c;
GO

/* ----------------------------------------------------------------------------
   vw_DailyRevenue - room revenue, tax, service charge, collections and refunds.
   ---------------------------------------------------------------------------- */
CREATE OR ALTER VIEW [dbo].[vw_DailyRevenue]
AS
WITH nights AS (
    SELECT [Night],
           SUM(CAST([TotalAmount] / NULLIF([Nights],0) AS decimal(18,2))) AS TotalPerNight
    FROM [dbo].[vw_OccupiedNight]
    GROUP BY [Night]
),
payments AS (
    SELECT CAST([CreatedUtc] AS date) AS [Day], SUM([Amount]) AS Collected
    FROM [dbo].[Payments] WHERE [Status] = 3      -- Paid
    GROUP BY CAST([CreatedUtc] AS date)
),
refunds AS (
    SELECT CAST([ProcessedUtc] AS date) AS [Day], SUM([Amount]) AS Refunded
    FROM [dbo].[Refunds] WHERE [Status] = 2       -- Processed
    GROUP BY CAST([ProcessedUtc] AS date)
)
SELECT n.[Night] AS [Date],
       n.[TotalPerNight] AS [Total],
       ISNULL(p.[Collected], 0) AS [Collected],
       ISNULL(r.[Refunded], 0)  AS [Refunds],
       ISNULL(p.[Collected], 0) - ISNULL(r.[Refunded], 0) AS [NetCollected]
FROM nights n
LEFT JOIN payments p ON p.[Day] = n.[Night]
LEFT JOIN refunds  r ON r.[Day] = n.[Night];
GO

/* ----------------------------------------------------------------------------
   vw_ReservationSource - bookings and revenue by source.
   ---------------------------------------------------------------------------- */
CREATE OR ALTER VIEW [dbo].[vw_ReservationSource]
AS
SELECT [BookingSource] AS SourceCode,
       CASE [BookingSource]
           WHEN 0 THEN N'Web' WHEN 1 THEN N'Mobile'
           WHEN 2 THEN N'Agent' WHEN 3 THEN N'Walk-in' ELSE N'Unknown' END AS SourceName,
       COUNT(*) AS [Count],
       CAST(SUM([TotalAmount]) AS decimal(18,2)) AS Revenue,
       CAST(COUNT(*) * 100.0 / NULLIF((SELECT COUNT(*) FROM [dbo].[Reservations] WHERE [Status] <> 0), 0)
            AS decimal(5,1)) AS SharePercent
FROM [dbo].[Reservations]
WHERE [Status] <> 0      -- exclude abandoned holds
GROUP BY [BookingSource];
GO

/* ----------------------------------------------------------------------------
   vw_Cancellation - cancellations with lead time, fee and refund.
   ---------------------------------------------------------------------------- */
CREATE OR ALTER VIEW [dbo].[vw_Cancellation]
AS
SELECT r.[ConfirmationNumber],
       r.[GuestFirstName] + N' ' + r.[GuestLastName] AS GuestName,
       rt.[Name] AS RoomType,
       r.[CheckInDate],
       r.[CancelledUtc],
       DATEDIFF(day, r.[CancelledUtc], r.[CheckInDate]) AS LeadDays,
       r.[CancellationReason],
       r.[CancellationFee],
       CAST(CASE WHEN r.[AmountPaid] - r.[CancellationFee] > 0
                 THEN r.[AmountPaid] - r.[CancellationFee] ELSE 0 END AS decimal(18,2)) AS RefundAmount,
       r.[BookingSource] AS SourceCode,
       CASE r.[BookingSource]
           WHEN 0 THEN N'Web' WHEN 1 THEN N'Mobile'
           WHEN 2 THEN N'Agent' WHEN 3 THEN N'Walk-in' ELSE N'Unknown' END AS SourceName
FROM [dbo].[Reservations] r
JOIN [dbo].[RoomTypes] rt ON rt.[Id] = r.[RoomTypeId]
WHERE r.[Status] = 5;      -- Cancelled
GO

/* ----------------------------------------------------------------------------
   vw_ReservationIntegrity - the daily integrity check (FR-RPT-05).
   Any row returned here is a double-booking violation and must be zero.
   ---------------------------------------------------------------------------- */
CREATE OR ALTER VIEW [dbo].[vw_ReservationIntegrity]
AS
SELECT n.[Night],
       n.[AssignedRoomId] AS RoomId,
       rm.[RoomNumber],
       COUNT(*) AS ReservationCount,
       STRING_AGG(n.[ConfirmationNumber], N', ') AS ConfirmationNumbers
FROM [dbo].[vw_OccupiedNight] n
JOIN [dbo].[Rooms] rm ON rm.[Id] = n.[AssignedRoomId]
WHERE n.[AssignedRoomId] IS NOT NULL
  AND n.[Status] IN (2, 3)          -- Confirmed, Checked-In
GROUP BY n.[Night], n.[AssignedRoomId], rm.[RoomNumber]
HAVING COUNT(*) > 1;
GO

/* ----------------------------------------------------------------------------
   vw_PaymentReconciliation - payments against gateway references.
   ---------------------------------------------------------------------------- */
CREATE OR ALTER VIEW [dbo].[vw_PaymentReconciliation]
AS
SELECT p.[PaymentReference],
       r.[ConfirmationNumber],
       p.[Method] AS MethodCode,
       CASE p.[Method]
           WHEN 0 THEN N'Credit card' WHEN 1 THEN N'Debit card'
           WHEN 2 THEN N'E-wallet'    WHEN 3 THEN N'Cash at property'
           WHEN 4 THEN N'Card at property' WHEN 5 THEN N'E-wallet at property'
           ELSE N'Unknown' END AS MethodName,
       p.[Amount],
       p.[Status] AS StatusCode,
       CASE p.[Status]
           WHEN 0 THEN N'Unpaid' WHEN 1 THEN N'Pending' WHEN 2 THEN N'Deposit Paid'
           WHEN 3 THEN N'Paid'   WHEN 4 THEN N'Failed'  WHEN 5 THEN N'Refund Pending'
           WHEN 6 THEN N'Partially Refunded' WHEN 7 THEN N'Refunded'
           ELSE N'Unknown' END AS StatusName,
       p.[CreatedUtc],
       p.[GatewayReference],
       p.[CardLast4],
       p.[CardBrand],
       CAST(CASE WHEN p.[Status] = 3 AND p.[GatewayReference] IS NOT NULL THEN 1 ELSE 0 END AS bit) AS Matched
FROM [dbo].[Payments] p
LEFT JOIN [dbo].[Reservations] r ON r.[Id] = p.[ReservationId];
GO

/* ----------------------------------------------------------------------------
   vw_RoomStatusBoard - the front desk board (SCR-08).
   ---------------------------------------------------------------------------- */
CREATE OR ALTER VIEW [dbo].[vw_RoomStatusBoard]
AS
SELECT rm.[Id] AS RoomId,
       rm.[RoomNumber],
       rm.[Floor],
       rt.[Name] AS RoomType,
       rm.[Status] AS StatusCode,
       CASE rm.[Status]
           WHEN 0 THEN N'Clean' WHEN 1 THEN N'Dirty'
           WHEN 2 THEN N'Occupied' WHEN 3 THEN N'Out of Service'
           ELSE N'Unknown' END AS StatusName,
       rm.[IsActive],
       (SELECT TOP 1 r.[ConfirmationNumber] FROM [dbo].[Reservations] r
        WHERE r.[AssignedRoomId] = rm.[Id] AND r.[Status] = 3) AS CurrentConfirmation,
       (SELECT TOP 1 r.[CheckOutDate] FROM [dbo].[Reservations] r
        WHERE r.[AssignedRoomId] = rm.[Id] AND r.[Status] = 3) AS CurrentDeparture
FROM [dbo].[Rooms] rm
JOIN [dbo].[RoomTypes] rt ON rt.[Id] = rm.[RoomTypeId];
GO

PRINT 'Reporting views created.';
GO
