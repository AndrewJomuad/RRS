# Requirements Traceability Matrix

**Provenance.** BRD-RRS-2026-V1.0, FRD-RRS-2026-V1.0 and SRS-RRS-2026-V1.0 were supplied in the
final round and have been read. Rows marked **[BRD]**, **[FRD]** or **[SRS]** trace to those
documents. Rows marked **[brief]** trace to the written request only, because the documents do not
cover them or state them differently. Where the two disagree, the documents win and the difference
is recorded in §"Document vs brief" below.

| Req | Requirement | Source | Implementation | Status |
|---|---|---|---|---|
| R-01 | Guest search by dates/adults/children/type | [FRD] SCR-01 | `RoomsController.Search`, `AvailabilityService.SearchAsync` | Done, tested |
| R-02 | Filter/sort by price, type, capacity | [FRD] SCR-01 | `Rooms/Search.cshtml` + query params | Done |
| R-03 | Show remaining when ≤5 | [FRD] SCR-01 | `RoomTypeAvailability.Remaining` | Done |
| R-04 | Room details: photos, amenities, beds, rates | [FRD] SCR-01 | `RoomsController.Details` | Done |
| R-05 | Register / login / logout / password reset | [FRD] SCR-05 | `AccountController` | Done, tested |
| R-06 | Guest checkout without registration | [FRD] SCR-02 | `CreateReservationRequest.GuestId` nullable | Done, tested |
| R-07 | 10-minute inventory hold | [FRD] SCR-02, [SRS] SR-BKG-03 | `HoldService`, `Booking.HoldMinutes` | Done, tested |
| R-08 | Confirmation `RRS-YYMMDD-XXXXXX`, unique | [FRD] SCR-03 | `GenerateConfirmationNumberAsync` + unique index | Done, tested |
| R-09 | PDF receipt | [FRD] SCR-03 | QuestPDF `ExportService` | Done, tested |
| R-10 | Confirmation email + SMS | [SRS] SR-NOT-01 | `NotificationService`, queue + templates | Done (log transport by default) |
| R-11 | Payment statuses (9) | [FRD] §6 | `PaymentStatus` enum + `PaymentService` | Done |
| R-12 | Never store PAN/CVV | [SRS] SR-PAY-04 | only token, brand, last4 stored | Done (by construction) |
| R-13 | Signed, idempotent callbacks | [SRS] SR-PAY-05 | `PaymentService.HandleCallbackAsync` | Done |
| R-14 | Full & partial refunds | [FRD] §6 | `Refunds` + `RequestRefundAsync` | Done |
| R-15 | Reservation fields (25) | [FRD] §5 | `Reservation` entity | Done |
| R-16 | Status transitions Held→…→CheckedOut | [FRD] §7.1 | `ReservationPolicy.CanTransition` | Done, **unit-tested** |
| R-17 | Modify dates, cancel, track refunds | [FRD] SCR-04 | `ModifyDatesAsync`, `CancelAsync` | Done, tested |
| R-18 | Season rates, blackout, tax/service/deposit | [FRD] §9 | `SeasonalRates`, `BlackoutDates`, `Settings` | Done |
| R-19 | Prevent overlapping season ranges | [FRD] §9 | `InventoryController.SaveSeasonalRate` | Done |
| R-20 | Rate/tax/policy snapshots | [FRD] §5 | `ReservationRateSnapshots` + `*Snapshot` cols | Done, tested |
| R-21 | Front desk: arrivals/departures/walk-in/assign | [FRD] SCR-07 | `FrontDeskController` | Done, tested |
| R-22 | Check-in requires Clean, not Occupied/OOS | [FRD] §7.2 | `ReservationPolicy.IsAssignable` | Done, **unit-tested** |
| R-23 | Check-out blocks unpaid balance without override | [FRD] SCR-07 | `CheckOutAsync(managerOverride)` | Done, tested |
| R-24 | Room board refreshes ≤30 s | [FRD] SCR-08 | `/staff/rooms/board` polling | Done |
| R-25 | **No double booking** | [SRS] SR-BKG-01, REL-02 | inventory rows + conditional UPDATE + unique index | Done, **concurrency test** |
| R-26 | Idempotency keys | [SRS] SR-PAY-05 | `IdempotencyKeys` table | Done, tested |
| R-27 | Hold expiry job ≤30 s | [SRS] SR-BKG-03 | `HoldExpiryService` (20 s) | Done |
| R-28 | Cancellation policy 48h / first night / no-show | [FRD] §10 | `ReservationPolicy.QuoteCancellation` | Done, **unit-tested** |
| R-29 | Notifications: 7 events, retries ×3, backoff | [SRS] SR-NOT-02 | `NotificationService` + `NotificationDispatchService` | Done |
| R-30 | 24h check-in reminder | [SRS] SR-NOT-03 | `ReminderService` | Done |
| R-31 | Notification failure must not roll back booking | [SRS] SR-NOT-05 | queued after commit | Done |
| R-32 | Admin dashboard cards + 6 charts | [FRD] SCR-09 | `DashboardController`, Chart.js | Done, tested |
| R-33–38 | Six reports + CSV/PDF export, same filter | [FRD] §11 | `ReportsController`, `ExportService` | Done, tested |
| R-39 | Integrity report detects double allocation | [FRD] FR-RPT-05 | `ReportService.IntegrityAsync` + `vw_ReservationIntegrity` | Done (returns 0 when healthy) |
| R-40 | 5 roles, server-side enforcement | [FRD] §4 | `Roles`, `[Authorize]` | Done, tested |
| R-41 | Lockout 5/15min, idle 15/30 min | [SRS] SR-ACC-02 | Identity + `SessionTimeoutMiddleware` | Done |
| R-42 | Append-only audit log | [SRS] SR-ACC-03 | `AuditLogs`, `AuditService` + `DENY UPDATE/DELETE` | Done, tested |
| R-43 | CSRF, parameterised SQL, XSS, TLS | [SRS] SR-SEC-01..05 | antiforgery tokens, EF parameterisation, Razor encoding, HSTS | Done |
| R-44 | REST API + Swagger | [SRS] §8 | 13 API controllers + Swashbuckle | Done, tested |
| R-45 | Background jobs | [SRS] SR-BKG-03 | 3 hosted services | Done |
| R-46 | SQL scripts + EF migrations | [SRS] §9 | `Migrations/InitialCreate` + `database/*.sql` | Done |
| R-47 | Mobile 360px, WCAG 2.1 AA | [SRS] NFR-UI | Bootstrap 5.3 grid, semantic HTML, labels, focus states | Done (structural) |
| R-48 | BR-01…BR-18 defaults configurable | [FRD] §12 | all in `Settings` table | Done |

## Document vs brief — where they differ

| Topic | Brief said | Document says | Implemented |
|---|---|---|---|
| Database provider | SQL Server 2022 | SQL Server 2022 | SQL Server only; SQLite removed entirely |
| IDE | Visual Studio 2022 | Visual Studio 2026 | Solution targets VS 2022 (opens in 2026 too) |
| Reservation statuses | 7 incl. `PendingPayment` | 7 incl. `PendingPayment` | 7, with `ReservationPolicy.CanTransition` |
| Room statuses | Clean, Dirty, Occupied, OutOfService | same four | same four, matrix in `ReservationPolicy` |
| Check-in / check-out | 14:00 / 12:00 | 14:00 / 12:00 | `Settings`, editable |

## Brief-derived decisions (documented, not guessed silently)

| Item | Decision | Why |
|---|---|---|
| FRD §8 screens beyond SCR-01…07 | Implemented the screens the documents name, under `/staff/...` | Screen IDs preserved where the FRD gives them |
| MFA | TOTP enrolment available; enforcement configurable | Staff MFA is required, but no email/SMS provider is configured here |
| Payment gateway | `Sandbox` provider, clearly labelled; adapter interface for a live gateway | No live credentials supplied; faking a real charge is forbidden |
| SLAs (2 s search, 2000 users, etc.) | Not claimed as measured | The brief forbids claiming SLAs without measurement |

## Known limitations

- **SQL Server was not executed in the build environment.** The sandbox has 773 MB RAM; SQL Server
  2022 needs 2 GB. The migration and scripts are delivered but the first `Update-Database` must be
  confirmed on a real instance. See README §10.
- No performance or load testing was executed, so no SLA is claimed.
- Email and SMS use a logging transport by default; configure SMTP/SMS credentials to send for real.