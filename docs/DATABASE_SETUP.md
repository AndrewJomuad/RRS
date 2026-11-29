# Database Setup Guide — RRS

Microsoft SQL Server 2022 is the **only** supported database. The application has no SQLite
package, no SQLite connection string and no fallback provider.

---

## 1. Prerequisites

| Component | Version |
|---|---|
| SQL Server | 2022 (Developer, Standard or Enterprise) |
| SQL Server Management Studio | 19.x or later |
| .NET SDK | 8.0 |
| Visual Studio | 2022 (17.8+) |

SQL Server Express and LocalDB also work for development; the scripts below are written for a
standard instance and need no changes for either.

---

## 2. Create the database (SSMS)

Open SSMS, connect to your instance, and run the scripts in order:

| Order | Script | What it does |
|---|---|---|
| 1 | `database/01_create_database.sql` | Creates `RRS`, sets `READ_COMMITTED_SNAPSHOT ON`, creates the `rrs_app` login |
| 2 | `database/02_schema_and_migrations.sql` | Creates all 38 tables (30 domain + 7 Identity + migration history), keys, indexes and constraints (generated from the EF Core migration) |
| 3 | `database/03_reference_data.sql` | Roles, settings, amenities, 5 room types, 30 rooms, photos, seasonal rate, notification templates |
| 4 | `database/04_views_and_reporting.sql` | 9 reporting views |
| 5 | `database/05_integrity_and_maintenance.sql` | Integrity check, hold cleanup, audit-log protection, backup commands |

Each script is idempotent — running one twice is safe.

### Or let the application do it

If `Database:MigrateOnStartup` is `true` (the default), the application applies the EF Core
migration itself on first run. You then only need step 1 (or a database the login can create).

---

## 3. Connection string

`src/RRS.Web/appsettings.json`:

```json
"ConnectionStrings": {
  "DefaultConnection": "Server=localhost,1433;Database=RRS;User Id=rrs_app;Password=ChangeMe!Rrs2026;TrustServerCertificate=True;MultipleActiveResultSets=true"
}
```

Variants:

```text
-- LocalDB (Visual Studio default install)
Server=(localdb)\MSSQLLocalDB;Database=RRS;Trusted_Connection=True;MultipleActiveResultSets=true

-- SQL Express
Server=.\SQLEXPRESS;Database=RRS;Trusted_Connection=True;TrustServerCertificate=True

-- Named instance with SQL auth
Server=MYHOST\RRS;Database=RRS;User Id=rrs_app;Password=...;TrustServerCertificate=True
```

`TrustServerCertificate=True` is needed only when the server uses a self-signed certificate
(typical for local development). In production, install a proper certificate and remove it.

---

## 4. EF Core migrations

The migration `InitialCreate` is already in `src/RRS.Infrastructure/Migrations/`.

```powershell
# Package Manager Console, default project = RRS.Infrastructure
Update-Database
```

```bash
# or the CLI
dotnet tool install --global dotnet-ef --version 8.0.11
dotnet ef database update --project src/RRS.Infrastructure --startup-project src/RRS.Web
```

To regenerate the SQL script after a model change:

```bash
dotnet ef migrations script --idempotent \
  --project src/RRS.Infrastructure --startup-project src/RRS.Web \
  --output database/02_schema_and_migrations.sql
```

---

## 5. Verify the install

Run in SSMS:

```sql
USE RRS;

-- 38 tables (30 domain + 7 Identity + __EFMigrationsHistory)
SELECT COUNT(*) AS Tables FROM sys.tables;

-- 5 roles
SELECT Name FROM AspNetRoles ORDER BY Name;

-- 5 room types, 30 rooms
SELECT COUNT(*) FROM RoomTypes;
SELECT COUNT(*) FROM Rooms;

-- settings
SELECT COUNT(*) FROM Settings;

-- integrity: must return ZERO rows
SELECT * FROM vw_ReservationIntegrity;

-- inventory: must return ZERO rows
SELECT * FROM RoomNightInventories WHERE Allocated > Capacity OR Allocated < 0;
```

---

## 6. Administrator account

ASP.NET Core Identity hashes passwords with PBKDF2, so staff accounts **cannot** be inserted by a
SQL script — the hash must be produced by the application. The seeder creates them on first run:

| Account | Password | Role |
|---|---|---|
| `admin` / `admin@rrs.local` | `Admin@12345` | Administrator |
| `manager` / `manager@rrs.local` | `Manager@12345` | Manager |
| `frontdesk` / `frontdesk@rrs.local` | `FrontDesk@12345` | FrontDesk |
| `agent` / `agent@rrs.local` | `Agent@12345` | ReservationAgent |
| `guest` / `guest@rrs.local` | `Guest@12345` | Guest |

**Change every password immediately after first sign-in.** Set `Rrs:SeedDemoData` to `false` in
production so the demo accounts and sample reservations are not created.

To create an administrator without demo data, sign in as the seeded admin once, then deactivate the
other accounts under **Staff → Users**.

---

## 7. Backup and recovery

Targets from the SRS: **RPO 15 minutes, RTO 4 hours.**

```sql
-- Nightly full backup
BACKUP DATABASE [RRS] TO DISK = N'C:\Backups\RRS_FULL.bak'
WITH INIT, COMPRESSION, CHECKSUM, STATS = 10;

-- Log backup every 15 minutes (SQL Server Agent job)
BACKUP LOG [RRS] TO DISK = N'C:\Backups\RRS_LOG.trn'
WITH INIT, COMPRESSION, CHECKSUM, STATS = 10;
```

Point-in-time restore:

```sql
RESTORE DATABASE [RRS] FROM DISK = N'C:\Backups\RRS_FULL.bak' WITH NORECOVERY, REPLACE;
RESTORE LOG [RRS] FROM DISK = N'C:\Backups\RRS_LOG.trn'
WITH STOPAT = '2026-11-29T14:30:00', RECOVERY;
```

The database must be in `FULL` recovery model for log backups — `01_create_database.sql` sets this.

---

## 8. Audit log protection

`05_integrity_and_maintenance.sql` denies `UPDATE` and `DELETE` on `AuditLogs` to the application
login:

```sql
DENY UPDATE ON [dbo].[AuditLogs] TO [rrs_app];
DENY DELETE ON [dbo].[AuditLogs] TO [rrs_app];
```

This enforces append-only at the database level, not just in application code. Re-run it after
creating the login on a new server.

---

## 9. Troubleshooting

| Symptom | Cause | Fix |
|---|---|---|
| App exits with "SQL Server database is not reachable" | Server down, wrong connection string, or TCP/IP disabled | Check the printed server name; enable TCP/IP in SQL Server Configuration Manager |
| `Login failed for user 'rrs_app'` | Login missing or password changed | Re-run the login block in `01_create_database.sql` |
| `Cannot open database "RRS"` | Database not created and login lacks `CREATE DATABASE` | Run `01_create_database.sql` as sysadmin |
| `The certificate chain was issued by an authority that is not trusted` | Self-signed certificate | Add `TrustServerCertificate=True` (development only) |
| Migration fails on `CREATE INDEX` | An index already exists from a manual script | Drop the database and re-run, or apply only the missing migration |
| `READ_COMMITTED_SNAPSHOT` not enabled | Script run without `ROLLBACK IMMEDIATE` while connections were open | Re-run the `ALTER DATABASE` line during a maintenance window |
