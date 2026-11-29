/* ============================================================================
   RRS - Room Reservation System
   01_create_database.sql
   ----------------------------------------------------------------------------
   Creates the RRS database on Microsoft SQL Server 2022.

   Run this in SQL Server Management Studio (SSMS) as a sysadmin or as a login
   with CREATE ANY DATABASE permission.

   The application itself also creates the schema on first run (EF Core
   migrations), so this script is only needed when you want to prepare the
   database ahead of time, or when the application login is not allowed to
   create databases.
   ============================================================================ */

USE master;
GO

IF DB_ID(N'RRS') IS NULL
BEGIN
    PRINT 'Creating database RRS...';
    CREATE DATABASE [RRS];
END
ELSE
BEGIN
    PRINT 'Database RRS already exists - nothing to do.';
END
GO

ALTER DATABASE [RRS] SET RECOVERY FULL;
GO

/* Read-committed snapshot keeps readers from blocking the reservation engine.
   This is the recommended isolation setting for an OLTP booking workload. */
ALTER DATABASE [RRS] SET READ_COMMITTED_SNAPSHOT ON WITH ROLLBACK IMMEDIATE;
GO

ALTER DATABASE [RRS] SET ALLOW_SNAPSHOT_ISOLATION ON;
GO

ALTER DATABASE [RRS] SET AUTO_CREATE_STATISTICS ON;
ALTER DATABASE [RRS] SET AUTO_UPDATE_STATISTICS ON;
ALTER DATABASE [RRS] SET AUTO_UPDATE_STATISTICS_ASYNC ON;
GO

/* ----------------------------------------------------------------------------
   Application login.
   Change the password before running this in any shared environment.
   The connection string in appsettings.json must match.
   ---------------------------------------------------------------------------- */
IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'rrs_app')
BEGIN
    PRINT 'Creating SQL login rrs_app...';
    CREATE LOGIN [rrs_app] WITH PASSWORD = N'ChangeMe!Rrs2026', CHECK_POLICY = ON;
END
GO

USE [RRS];
GO

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'rrs_app')
BEGIN
    CREATE USER [rrs_app] FOR LOGIN [rrs_app];
    ALTER ROLE [db_owner] ADD MEMBER [rrs_app];
END
GO

PRINT 'Database RRS is ready.';
PRINT 'Next: run 02_schema_and_migrations.sql, then 03_reference_data.sql.';
GO
