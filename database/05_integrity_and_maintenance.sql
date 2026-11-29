/* ============================================================================
   RRS - Room Reservation System
   05_integrity_and_maintenance.sql
   ----------------------------------------------------------------------------
   Operational scripts for SSMS: the daily integrity check, hold cleanup,
   backup, and the audit-log protection check.

   These are the SQL equivalents of the application's background jobs. The
   application runs them itself; these scripts exist so an operator can run them
   on demand or schedule them with SQL Server Agent.
   ============================================================================ */

USE [RRS];
GO

SET NOCOUNT ON;
GO

/* ----------------------------------------------------------------------------
   1. DAILY RESERVATION INTEGRITY CHECK  (FR-RPT-05, REL-02)
   Must return ZERO rows. Any row is a double-booking violation.
   ---------------------------------------------------------------------------- */
PRINT '--- Reservation integrity check ---';

SELECT [Night], [RoomNumber], [ReservationCount], [ConfirmationNumbers]
FROM [dbo].[vw_ReservationIntegrity]
ORDER BY [Night], [RoomNumber];

IF EXISTS (SELECT 1 FROM [dbo].[vw_ReservationIntegrity])
    PRINT '*** VIOLATION FOUND - escalate to Operations (severity 1) ***';
ELSE
    PRINT 'OK - no room carries more than one active reservation on any night.';
GO

/* ----------------------------------------------------------------------------
   2. INVENTORY CONSISTENCY CHECK
   Allocated must never exceed Capacity, and must never be negative.
   ---------------------------------------------------------------------------- */
PRINT '--- Inventory consistency check ---';

SELECT [RoomTypeId], [Night], [Capacity], [Allocated]
FROM [dbo].[RoomNightInventories]
WHERE [Allocated] > [Capacity] OR [Allocated] < 0
ORDER BY [Night];

IF EXISTS (SELECT 1 FROM [dbo].[RoomNightInventories] WHERE [Allocated] > [Capacity] OR [Allocated] < 0)
    PRINT '*** INVENTORY INCONSISTENCY ***';
ELSE
    PRINT 'OK - every night is within capacity.';
GO

/* ----------------------------------------------------------------------------
   3. RELEASE EXPIRED HOLDS  (SR-BKG-03)
   The application's HoldExpiryJob runs every 20 seconds. This is the manual
   equivalent, useful when the app is stopped.
   ---------------------------------------------------------------------------- */
PRINT '--- Releasing expired holds ---';

UPDATE h
SET h.[IsReleased] = 1,
    h.[ReleasedUtc] = SYSUTCDATETIME()
FROM [dbo].[ReservationHolds] h
WHERE h.[IsReleased] = 0
  AND h.[ExpiresUtc] < SYSUTCDATETIME();

PRINT CONCAT('Released ', @@ROWCOUNT, ' expired hold(s).');
GO

/* ----------------------------------------------------------------------------
   4. AUDIT LOG IS APPEND-ONLY  (SR-ACC-03)
   The application never issues UPDATE or DELETE against AuditLogs. This block
   proves it at the database level by denying those rights to the app login.
   Run once after creating the login.
   ---------------------------------------------------------------------------- */
PRINT '--- Protecting the audit log ---';

IF EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'rrs_app')
BEGIN
    -- The app needs INSERT and SELECT only. UPDATE and DELETE are explicitly denied.
    DENY UPDATE ON [dbo].[AuditLogs] TO [rrs_app];
    DENY DELETE ON [dbo].[AuditLogs] TO [rrs_app];
    PRINT 'AuditLogs: UPDATE and DELETE denied to rrs_app.';
END
ELSE
    PRINT 'Login rrs_app not found - run 01_create_database.sql first.';
GO

/* ----------------------------------------------------------------------------
   5. BACKUP  (REL-04: RPO 15 minutes, RTO 4 hours)
   Adjust the path to a folder the SQL Server service account can write to.
   Schedule the FULL backup nightly and the LOG backup every 15 minutes with
   SQL Server Agent to meet the RPO.
   ---------------------------------------------------------------------------- */
-- Nightly full backup (schedule with SQL Server Agent):
--
--   BACKUP DATABASE [RRS]
--   TO DISK = N'C:\Backups\RRS_FULL.bak'
--   WITH INIT, COMPRESSION, CHECKSUM, STATS = 10;
--
-- Log backup every 15 minutes (meets the 15-minute RPO):
--
--   BACKUP LOG [RRS]
--   TO DISK = N'C:\Backups\RRS_LOG.trn'
--   WITH INIT, COMPRESSION, CHECKSUM, STATS = 10;
--
-- Point-in-time restore to a moment before a bad change:
--
--   RESTORE DATABASE [RRS] FROM DISK = N'C:\Backups\RRS_FULL.bak' WITH NORECOVERY, REPLACE;
--   RESTORE LOG [RRS] FROM DISK = N'C:\Backups\RRS_LOG.trn'
--   WITH STOPAT = '2026-11-29T14:30:00', RECOVERY;

/* ----------------------------------------------------------------------------
   6. HOUSEKEEPING  (DR-05: expired holds and sessions purged after 24 hours)
   ---------------------------------------------------------------------------- */
PRINT '--- Housekeeping ---';

DELETE FROM [dbo].[ReservationHolds]
WHERE [IsReleased] = 1
  AND [ReleasedUtc] < DATEADD(day, -1, SYSUTCDATETIME());

PRINT CONCAT('Purged ', @@ROWCOUNT, ' released hold(s) older than 24 hours.');
GO

/* ----------------------------------------------------------------------------
   7. QUICK OPERATIONAL SNAPSHOT
   ---------------------------------------------------------------------------- */
PRINT '--- Today at a glance ---';

DECLARE @today date = CAST(SYSUTCDATETIME() AS date);

SELECT
    (SELECT COUNT(*) FROM [dbo].[Reservations])                                        AS TotalReservations,
    (SELECT COUNT(*) FROM [dbo].[Reservations] WHERE [CheckInDate] = @today AND [Status] IN (1,2)) AS ArrivalsToday,
    (SELECT COUNT(*) FROM [dbo].[Reservations] WHERE [CheckOutDate] = @today AND [Status] = 3)     AS DeparturesToday,
    (SELECT COUNT(*) FROM [dbo].[Rooms] WHERE [IsActive] = 1 AND [Status] = 2)          AS OccupiedRooms,
    (SELECT COUNT(*) FROM [dbo].[Rooms] WHERE [IsActive] = 1 AND [Status] = 0)          AS CleanRooms,
    (SELECT COUNT(*) FROM [dbo].[Rooms] WHERE [IsActive] = 1 AND [Status] = 1)          AS DirtyRooms,
    (SELECT COUNT(*) FROM [dbo].[Rooms] WHERE [IsActive] = 1 AND [Status] = 3)          AS OutOfServiceRooms,
    (SELECT COUNT(*) FROM [dbo].[Reservations] WHERE [Status] IN (2,3) AND [TotalAmount] > [AmountPaid]) AS ReservationsWithBalance;
GO
