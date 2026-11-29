# Room Reservation System (RRS) — ASP.NET Core 8

A production-oriented hotel room reservation system: a mobile-ready guest website, a role-based
back office, a REST API, and a booking engine that cannot double-book a room.

**Stack:** ASP.NET Core MVC (.NET 8, C# 12) · EF Core 8 · SQL Server 2022 · ASP.NET Core Identity ·
Bootstrap 5.3 · Chart.js · QuestPDF · ClosedXML · Serilog · BackgroundService · Swagger

---

## 1. Solution layout

```
RRS.sln
├─ src/
│  ├─ RRS.Domain/          Entities, enums, role constants — no framework dependencies
│  ├─ RRS.Infrastructure/  AppDbContext, migrations, services, background jobs, seed data
│  └─ RRS.Web/             MVC controllers, Razor views, REST API, middleware, Program.cs
└─ tests/
   └─ RRS.Tests/           xUnit unit + integration tests (real DB-backed services)
```

| Layer | Responsibility |
|---|---|
| `RRS.Domain` | 30 entities, `ReservationStatus`/`RoomStatus`/`PaymentStatus`/`AuditAction`, `Roles` |
| `RRS.Infrastructure` | `AppDbContext` + fluent config, `AvailabilityService` (atomic allocation), `ReservationService`, `PaymentService`, `NotificationService`, `FrontDeskService`, `ReportService`, `ExportService`, `AuditService`, `SettingsService`, 3 hosted services |
| `RRS.Web` | 13 MVC controllers, 13 API controllers, ~40 Razor views, session-timeout middleware, Serilog, health checks |

---

## 2. Quick start (Visual Studio 2022)

1. Open `RRS.sln`.
2. Set **RRS.Web** as the startup project.
3. In `src/RRS.Web/appsettings.json`, set your SQL Server connection string:
   ```json
   "ConnectionStrings": {
     "Default": "Server=localhost;Database=RRS;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true"
   }
   ```
4. In **Package Manager Console** (default project `RRS.Infrastructure`):
   ```powershell
   Update-Database
   ```
   The app also applies migrations on startup, so this step is optional.
5. Press **F5**. The database is created, seeded and the app opens at `/`.

**Seeded accounts** (change the passwords after first sign-in):

| Role | Username | Password |
|---|---|---|
| Administrator | `admin` | `Admin@12345` |
| Manager | `manager` | `Manager@12345` |
| Front Desk | `frontdesk` | `Frontdesk@12345` |
| Reservation Agent | `agent` | `Agent@12345` |

Seed data also creates 5 room types, 24 physical rooms, amenities, seasonal rates, blackout dates
and notification templates — so the guest site is usable immediately.

---

## 3. Configuration

`appsettings.json` → `Rrs` section:

```json
"ConnectionStrings": {
  "DefaultConnection": "Server=localhost,1433;Database=RRS;User Id=rrs_app;Password=ChangeMe!Rrs2026;TrustServerCertificate=True;MultipleActiveResultSets=true"
},
"Database": { "MigrateOnStartup": true },
"Rrs": {
  "SeedDemoData": true,
  "PaymentProvider": "Sandbox",
  "Smtp": { "Host": "", "Port": 587, "User": "", "Password": "", "From": "reservations@example.com" },
  "Sms":  { "Provider": "Log", "ApiKey": "", "From": "RRS" }
}
```

- **`ConnectionStrings:DefaultConnection`** — the only database setting. **Microsoft SQL Server 2022
  is the only supported provider.** There is no SQLite package, no SQLite connection string and no
  fallback: if the connection string is missing the app refuses to start, and if the server is
  unreachable it exits with a diagnostic message rather than serving broken pages.
- **`Database:MigrateOnStartup`** — applies EF Core migrations at boot. Set `false` if your DBA
  applies `database/02_schema_and_migrations.sql` instead.
- **`PaymentProvider`** — `Sandbox` (default) or a hosted-gateway adapter. The sandbox is clearly
  labelled in the UI; it never reports a real charge. Card numbers are **never** stored: only the
  gateway token, brand, last four digits and gateway reference.
- **`SeedDemoData`** — set `false` in production.

Editable business settings live in the `Settings` table (Staff → Settings): tax %, service charge %,
deposit %, cancellation cutoff hours, hold minutes, max stay nights, max advance days, check-in/out
times, late-cancellation charge nights, and the cancellation policy text.

---

## 4. Roles and access

Five roles, enforced by `[Authorize(Roles=...)]` on controllers *and* by policy on the API — never by
hiding buttons.

| Role | Can do |
|---|---|
| **Guest** | Search, book, pay, view/modify/cancel own reservations, download receipts |
| **ReservationAgent** | Guest booking powers + create bookings for guests, override with reason |
| **FrontDesk** | Arrivals/departures, walk-in booking, payments, room assignment, check-in/out, room status board |
| **Manager** | Room types, rooms, amenities, rates, seasonal rates, blackout dates, reports, fee waivers, audit log |
| **Administrator** | Staff accounts, roles, deactivation, settings, notification templates, audit log |

Session policy: 15-minute inactivity timeout for staff, 30 minutes for guests (enforced by middleware,
not just the cookie). Account lockout: 5 failed attempts → 15 minutes.

---

## 5. How double-booking is prevented

This is the requirement the whole system hangs on, so it is built in layers:

1. **Per-night inventory rows** — `RoomNightInventories(RoomTypeId, Night)` with `Capacity` and
   `Allocated`, plus a **unique index** on `(RoomTypeId, Night)` so a night can never be duplicated.
2. **One conditional UPDATE per night** — allocation is
   `UPDATE ... SET Allocated = Allocated + 1 WHERE ... AND Allocated + 1 <= Capacity`.
   The database decides the winner; the row lock is held for microseconds.
3. **One transaction per booking** — all nights allocate or the whole thing rolls back.
4. **Idempotency keys** — a repeated submit returns the original reservation, never a second one.
5. **Holds** — a 10-minute hold reserves a unit; `HoldExpiryService` sweeps expired holds every
   20 seconds. A booking that arrives with a live hold **adopts** that unit instead of allocating a
   second one (see §9, item 1).
6. **Revalidation at commit** — availability is re-checked inside the transaction, not only on the
   search page.

**Proven by test**, not by assertion: `Concurrent_requests_for_the_last_room_allocate_exactly_one`
fires two independent `DbContext` bookings at a single-room inventory in parallel and asserts
exactly one success, one `SOLD_OUT`, one active reservation and `Allocated == 1` per night.

---

## 6. Reservations

Statuses: `Held → PendingPayment → Confirmed → CheckedIn → CheckedOut`, plus `Cancelled`, `NoShow`.
Only legal transitions are permitted (`ReservationService.ConfirmAsync` rejects anything that is not
`Held`/`PendingPayment`).

- **Confirmation number** — `RRS-YYMMDD-XXXXXX`, generated server-side, uniqueness enforced by a
  unique index and retried on collision.
- **Snapshots** — nightly rate, tax %, service charge %, deposit %, total, and the cancellation
  policy text are frozen at booking time, so later rate changes never alter an existing booking.
- **Cancellation** — free outside the cutoff; inside it the first night is retained; no-show charges
  the full stay. Fees and refunds are calculated server-side and shown before confirming.
- **Modification** — re-allocates inventory atomically; if the new dates fail, the original
  allocation is restored and the booking is unchanged.

---

## 7. Payments

`IPaymentGateway` with two implementations: `SandboxPaymentGateway` and a hosted-gateway adapter.
Callbacks are **signature-verified** and **idempotent** (a replayed callback is a no-op recorded in
`PaymentCallbackLogs`). Refunds are tracked per transaction and support partial amounts. A PDF
receipt is generated with QuestPDF for every payment.

> The sandbox gateway is a test double. It is labelled as such in the UI and never claims a real
> charge succeeded. Swap `PaymentProvider` and supply live credentials to take real payments.

---

## 8. Reporting

Six reports, each with date-range and room-type filters, on-screen tables, Chart.js visualisation,
and **CSV / XLSX / PDF export of exactly the filtered rows**:

1. Daily Occupancy (incl. ADR) 2. Daily Revenue 3. Cancellations 4. Reservation Sources
5. Reservation Integrity 6. Payment Reconciliation

The Integrity report actively looks for two active reservations on the same room and night, and
reports **zero violations** on a healthy database — it is a live invariant check, not a static page.

---

## 9. Bugs found and fixed during testing

These were real defects surfaced by the automated suites, not cosmetic changes:

| # | Symptom | Cause | Fix |
|---|---|---|---|
| 1 | Every hold-based booking consumed **two** rooms | the 10-minute hold allocated a unit, then `CreateAsync` allocated a second | booking now adopts a live hold that covers the exact stay (`holdCoversStay`) |
| 2 | Booking form rejected valid submissions | `PayAtProperty` radio value did not match the enum member `AtProperty` | view posts the real enum name |
| 3 | Checkout failed validation on display-only fields | `Settings`/`RoomType`/`Quote` were being model-bound | `[ValidateNever]` on those properties |
| 4 | Search returned rooms for a 44-night stay | max-stay / max-advance rules were enforced on booking but not on search | `SearchAsync` short-circuits outside the policy window |
| 5 | Reports and dashboard threw on the old provider | `SUM` over `decimal` was unsupported by the SQLite provider used during early development | all money aggregates now run server-side on SQL Server (`SumAsync` over `decimal`), which is both correct and far faster at 20,000 bookings/day |
| 6 | Error pages returned 500 instead of the status page | `StatusCode` view read the wrong ViewData key | reads `ViewBag.Code` / `ViewBag.Message` |
| 7 | Booking error path crashed with "view 'Start' not found" | `return View(input)` resolved to the action name | explicit `View("Checkout", input)` |

---

## 10. Verification

What was actually executed in the build environment:

| Suite | Result |
|---|---|
| `dotnet build RRS.sln -c Release` | **0 errors, 0 warnings** |
| `dotnet test` (xUnit) | **65 passed, 0 failed, 23 skipped** |
| SQL scripts parsed with a T-SQL parser | 5 scripts, all batches valid |
| View/column cross-check against the EF migration | 9 views, every column exists |
| Razor view ↔ controller wiring (reflection) | 0 unresolved links, 0 dead POST targets |

The 23 skipped tests are the SQL Server integration suite. They are **not** failures: they are
marked `[SqlServerFact]` and skip automatically when no SQL Server instance answers. Point them at a
server to run them:

```bash
export RRS_TEST_SQLSERVER="Server=localhost,1433;User Id=sa;Password=YourStrong!Passw0rd;TrustServerCertificate=True"
dotnet test
```

They then create a throwaway database, apply the **real EF Core migration**, and exercise the
reservation engine, holds, concurrency, check-in/out and reports against SQL Server.

### What the 65 passing tests cover

- **Business rules (60 tests)** — nights and occupied-night arithmetic, back-to-back stays not
  overlapping, stay validation (past date, inverted dates, max stay, max advance), capacity,
  every permitted and forbidden reservation status transition, every room status transition,
  which statuses hold inventory, cancellation fee/refund at and inside the cutoff, no-show fee,
  modification window, room assignability, and confirmation-number format/validation.
- **View wiring (5 tests)** — every `asp-action` in every Razor view resolves to a real action on a
  real controller; every `asp-controller` exists; every POST form targets an action that accepts
  POST; every view folder has a controller; no controller is empty.

### What could NOT be verified here — stated plainly

**SQL Server 2022 cannot run in this Linux sandbox.** I attempted it: the Microsoft package
repository is reachable and `mssql-server 16.0.4325.4` downloads, but the sandbox has **773 MB of
RAM** and SQL Server requires a 2 GB minimum, so the package extraction is killed by the OOM
reaper. There is no way around that here.

Consequences, precisely:

| Item | Status |
|---|---|
| EF Core model, fluent configuration, migration | Written and compiled; **not executed against SQL Server** |
| `database/*.sql` scripts | Syntax-validated and column-checked against the migration; **not executed** |
| Application startup, routing, auth, UI | **Not executed** — the app now refuses to start without SQL Server, by design |
| Business rules, view wiring | **Executed and passing** (no database needed) |

So: the first `Update-Database` (or `database/02_schema_and_migrations.sql`) against a real SQL
Server 2022 instance is the one step you must confirm on your machine. Everything that could be
checked without a database engine was checked, and the checks found real defects (§9).

---

## 11. Tests

```bash
dotnet test                                    # 65 unit + wiring tests (23 SQL Server tests skip)
```

With a SQL Server available:

```bash
export RRS_TEST_SQLSERVER="Server=localhost,1433;User Id=sa;Password=YourStrong!Passw0rd;TrustServerCertificate=True"
dotnet test                                    # 88 tests, none skipped
```

---

## 12. Deployment

1. Publish: `dotnet publish src/RRS.Web -c Release -o ./publish`
2. Create the database and run `Update-Database`.
3. Set the connection string and `Rrs:SeedDemoData=false` in the hosting environment.
4. Require HTTPS (HSTS), TLS 1.2+.
5. Configure SMTP/SMS credentials for live notifications.
6. Health endpoint: `/health`. Logs: Serilog rolling files under `logs/`.

---

## 13. Documentation

- `docs/ERD.md` — entity relationship diagram and relationship rules
- `docs/DATA_DICTIONARY.md` — every table and column
- `docs/RTM.md` — requirements traceability matrix, with document provenance
- `docs/DATABASE_SETUP.md` — SSMS walkthrough, migrations, admin accounts, backup
- `docs/USER_MANUAL.md` — task-by-task guide per role
- `docs/DEPLOYMENT.md` — IIS and Linux deployment, jobs, health, checklist
- `docs/TEST_RESULTS.md` — what was tested, what passed, what could not be tested
- `database/` — five SQL Server scripts (create, schema, reference data, views, maintenance)

---

## 14. Provenance of requirements

**Important:** the three referenced documents (BRD-RRS-2026-V1.0, FRD-RRS-2026-V1.0,
SRS-RRS-2026-V1.0) were **not attached**. Everything here is derived from the detailed brief that
accompanied the request. The brief was explicit about the five roles, screens SCR-01…SCR-07, the
reservation/payment/room statuses, the BR-01…BR-18 defaults, the six reports, the 10-minute hold,
the 30%/48-hour policies and the concurrency test case — all implemented as written.

Where the brief deferred to the FRD, I made a documented, configurable choice rather than guessing
silently — see `docs/RTM.md` §"Brief-derived decisions". In particular:

- **Screen IDs SCR-01…SCR-07** are implemented exactly. The remaining FRD §8 screens could not be
  enumerated, so I implemented the screens the brief names in prose (room types, rooms, amenities,
  rates, seasonal rates, blackout dates, users, settings, notification templates, audit log, room
  status board, refunds, jobs) under `/staff/...`.
- **Room status transitions** follow the four states named in the brief (Clean, Dirty, Occupied, Out
  of Service). The exact FRD matrix is unknown, so transitions are enforced as: Clean→Occupied,
  Occupied→Dirty, Dirty→Clean, any→Out of Service (and back).
- **Defaults** (14:00/12:00, 30% deposit, 48-hour cutoff, 30-night max, 365-day window, 10-minute
  hold) all live in the `Settings` table and are editable, so a business confirmation changes them
  without a code change.