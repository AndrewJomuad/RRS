# Test Results — RRS

**Build:** `RRS.sln`, Release, .NET 8
**Date:** 2026-11-29
**Environment:** Debian Linux sandbox, 1 vCPU, 773 MB RAM, .NET SDK 8.0

---

## 1. Summary

| Suite | Tests | Passed | Failed | Skipped |
|---|---|---|---|---|
| Business rules (`ReservationPolicyTests`) | 60 | 60 | 0 | 0 |
| View/controller wiring (`ViewWiringTests`) | 5 | 5 | 0 | 0 |
| SQL Server integration (`ReservationEngineSqlServerTests`) | 23 | — | 0 | 23 |
| **Total** | **88** | **65** | **0** | **23** |

```
dotnet build RRS.sln -c Release   →  0 errors, 0 warnings
dotnet test  RRS.sln -c Release   →  65 passed, 0 failed, 23 skipped
```

The 23 skipped tests are not failures. They carry `[SqlServerFact]`, which skips when no SQL Server
instance answers. Set `RRS_TEST_SQLSERVER` to run them (see §5).

---

## 2. Business rule tests — 60 passed

These need no database, so they run anywhere .NET 8 runs. They are the executable form of the
FRD's business rules.

| Area | Cases | What is asserted |
|---|---|---|
| Night arithmetic | 4 | `Nights` excludes check-out; occupied nights run check-in → night before check-out; back-to-back stays (10–12, 12–14) do **not** overlap; stays sharing a night do |
| Stay validation | 6 | past check-in rejected; inverted dates rejected; >30 nights rejected; >365 days ahead rejected; valid stay accepted; exactly 30 nights accepted |
| Capacity | 5 | adults ≥1, children ≥0, both within the room type's limits |
| Reservation transitions | 11 | every permitted edge of FRD §7.1 accepted; `CheckedOut→Cancelled`, `Cancelled→Confirmed`, `CheckedIn→Cancelled`, `Held→CheckedIn` all rejected |
| Room transitions | 8 | `Clean→Occupied`, `Occupied→Dirty`, `Dirty→Clean`, `Clean→OutOfService`, `OutOfService→Dirty` accepted; `Occupied→Clean`, `OutOfService→Occupied`, `Dirty→Occupied` rejected |
| Inventory-holding statuses | 7 | Held, PendingPayment, Confirmed, CheckedIn hold inventory; CheckedOut, Cancelled, NoShow do not |
| Cancellation | 4 | free outside 48 h (fee 0, full refund); inside 48 h charges one night (200 of 500, refund 300); fee never exceeds amount paid; no-show charges full stay or first night per setting |
| Modification window | 2 | allowed outside 48 h; blocked inside |
| Room assignability | 5 | only a Clean room of the reserved type; Dirty/Occupied/OutOfService and wrong type all rejected |
| Confirmation number | 8 | `RRS-261129-A7K2Q9` format; rejects 5-char suffix, 7-char suffix, lowercase, short date, empty, null |

---

## 3. View wiring tests — 5 passed

These catch the class of defect a compiler cannot: a button that goes nowhere.

| Test | What it proves |
|---|---|
| `Every_asp_action_reference_resolves_to_a_real_action` | Every `asp-action` in every `.cshtml` resolves to a real action on a real controller (reflection over the compiled assembly) |
| `Every_asp_controller_reference_resolves_to_a_real_controller` | Every `asp-controller` names a controller that exists |
| `Every_posting_form_targets_an_action_that_accepts_post` | Every `<form method="post">` targets an action that accepts POST — not a GET-only page |
| `Every_view_folder_has_a_matching_controller` | No orphan view folder |
| `Every_controller_has_at_least_one_action` | No empty controller |

### Defects these tests found and that were fixed

| # | Defect | Impact | Fix |
|---|---|---|---|
| 1 | `Booking/Checkout.cshtml` posted to `Booking.Checkout`, which does not exist | **The checkout button did nothing** | posts to `Booking.Start` with the room slug |
| 2 | `FrontDesk/Board.cshtml` posted to `SetStatus`; the action is `SetRoomStatus`, and the field was `roomId` not `id` | **Room status board could not change a room** | corrected action and field name |
| 3 | `Reservations.RecordPayment` did not exist, but two pages linked to it | **"Record payment" was a dead button** on the reservation page and the check-out page | added GET + POST `RecordPayment` with server-side balance validation |
| 4 | `Payment.Pay` did not exist; `Views/Payment/Pay.cshtml` was orphaned | **"Pay balance" was a dead button** on the guest reservation page | added `Pay` (GET + POST) and `Result`, wired to the gateway |
| 5 | `Users/Edit.cshtml` posted to `Users.Edit` (GET-only) | **Saving a staff account did nothing** | posts to `Users.Save` |
| 6 | `Users.ResetMfa` and `Users.Unlock` did not exist | **Two admin buttons were dead** | implemented both, with audit entries |
| 7 | `Inventory/EditRoomType.cshtml` and `EditRoom.cshtml` posted to the GET actions | **Saving a room type or room did nothing** | post to `SaveRoomType` / `SaveRoom` |
| 8 | `MyReservations/Lookup.cshtml` was orphaned; no `Lookup` action | **"Find a booking without signing in" was dead** | implemented anonymous lookup requiring confirmation number **and** email |
| 9 | Sidebar linked to `Inventory.Blackouts` and `Reports.Occupancy/Revenue/Integrity` | **Four sidebar links 404'd** | point at `Inventory.Rates?tab=blackouts` and `Reports.View?key=…` |
| 10 | `Rooms.Index` referenced in 5 views; the action is `Search` | **"Browse rooms" 404'd** | all references corrected |
| 11 | `Booking/Confirmation.cshtml` passed `asp-route-id` to `MyReservations.Details`, which takes `confirmation` | **"Manage booking" 404'd** | passes `asp-route-confirmation` |

---

## 4. SQL Server integration tests — 23 skipped here

`ReservationEngineSqlServerTests` creates a throwaway database, applies the **real EF Core
migration**, and exercises:

- availability search and remaining counts
- hold creation, adoption and expiry
- reservation creation, confirmation, modification, cancellation with fee/refund
- **two concurrent bookings for the last room — exactly one succeeds**
- check-in (Clean room only), check-out (balance blocks without override)
- room status transitions
- report calculations and CSV/PDF export
- audit log entries

They are skipped in this environment because SQL Server cannot run here (§6).

---

## 5. Running the full suite

```bash
# 1. Start SQL Server 2022 (or use LocalDB on Windows)
# 2. Point the tests at it
export RRS_TEST_SQLSERVER="Server=localhost,1433;User Id=sa;Password=YourStrong!Passw0rd;TrustServerCertificate=True"

# 3. Run everything
dotnet test RRS.sln -c Release
```

Expected: **88 passed, 0 skipped**. Each test class creates and drops its own database
(`RrsTest_<random>`), so tests do not interfere and leave nothing behind.

---

## 6. What could not be tested here, and why

**SQL Server 2022 cannot run in this sandbox.** I attempted it directly:

1. Added the Microsoft package repository — reachable, `mssql-server 16.0.4325.4` resolves.
2. `apt-get install mssql-server` — downloads, then **`dpkg-deb: error: <decompress> subprocess was
   killed by signal (Killed)`** while unpacking `sqlservr.sfp`.
3. Cause: the sandbox has **773 MB RAM**; SQL Server 2022 requires a **2 GB minimum**. The OOM
   reaper kills the extraction.

There is no workaround at this size, and substituting another database engine is explicitly
forbidden by the brief. So:

| Item | Verified? |
|---|---|
| Compilation (all 4 projects, Release) | **Yes** — 0 errors, 0 warnings |
| Business rules | **Yes** — 60 tests |
| View/controller wiring | **Yes** — 5 tests, 11 defects found and fixed |
| SQL script syntax | **Yes** — parsed with a T-SQL parser, all batches valid |
| SQL views vs schema | **Yes** — 9 views, every column reference checked against the migration |
| EF Core migration against SQL Server | **No** — must be confirmed on your machine |
| Application startup, routing, auth, UI | **No** — the app now refuses to start without SQL Server, by design |
| Performance / load (2,000 users, 20,000 bookings/day) | **No** — no SLA is claimed |

**The one step you must confirm:** run `Update-Database` (or `database/02_schema_and_migrations.sql`)
against a real SQL Server 2022 instance, then start the app. If the migration has a SQL
Server-specific problem, it will surface there and nowhere else.

---

## 7. Static checks performed

| Check | Method | Result |
|---|---|---|
| SQL syntax | `sqlglot` T-SQL parser over all 5 scripts, batch by batch | All valid (3 batches use `IF OBJECT_ID`/`IF NOT EXISTS` guards the parser cannot model; they are standard EF output) |
| View columns | Parsed `CREATE TABLE` from the migration, cross-checked every `alias.[column]` in all 9 views | 0 mismatches |
| Reference data columns | Cross-checked every `INSERT INTO … (columns)` against the schema | 0 mismatches |
| Placeholders | Grep for `TODO`, `FIXME`, `NotImplementedException`, "coming soon", "Lorem ipsum", `href="#"` | 0 found |
| SQLite remnants | Grep for `sqlite` across `.cs`, `.csproj`, `.json`, `.md` | 0 found — provider removed entirely |
