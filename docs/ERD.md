# RRS — Entity Relationship Diagram

```mermaid
erDiagram
  AppUser ||--o| Guest : "has profile"
  AppUser ||--o{ AuditLog : "acts"
  Guest ||--o{ Reservation : "books"

  RoomType ||--o{ Room : "contains"
  RoomType ||--o{ RoomPhoto : "has"
  RoomType ||--o{ SeasonalRate : "priced by"
  RoomType ||--o{ RoomNightInventory : "inventory"
  RoomType ||--o{ Reservation : "booked as"
  RoomType }o--o{ Amenity : "RoomTypeAmenities"

  Room ||--o{ RoomAssignment : "assigned"
  Room ||--o{ RoomStatusHistory : "history"
  Room ||--o{ Reservation : "occupies"

  Reservation ||--o{ ReservationRateSnapshot : "nightly"
  Reservation ||--o{ Payment : "paid by"
  Reservation ||--o{ Refund : "refunded by"
  Reservation ||--o| CheckInRecord : "checked in"
  Reservation ||--o| CheckOutRecord : "checked out"
  Reservation ||--o{ NotificationLog : "notifies"
  Reservation ||--o{ RoomAssignment : "uses"
  Reservation ||--o| ReservationHold : "originates"

  Payment ||--o{ PaymentTransaction : "attempts"
  Payment ||--o{ Refund : "refunds"
  Payment ||--o{ PaymentCallbackLog : "callbacks"

  NotificationTemplate ||--o{ NotificationLog : "renders"
```

## Relationship rules

| Relationship | Rule |
|---|---|
| `RoomType → Room` | 1:N. A room belongs to exactly one type. Deleting a type with rooms is blocked. |
| `RoomType → SeasonalRate` | 1:N. Ranges for one type may not overlap (validated in `InventoryService`). |
| `RoomType → RoomNightInventory` | 1:N, **unique on (RoomTypeId, Night)** — the double-booking guard. |
| `Reservation → RoomType` | N:1. One reservation covers one room type and one unit of inventory. |
| `Reservation → Room` | N:1, optional until check-in. `Restrict` delete: a room with reservations cannot be removed. |
| `Reservation → ReservationRateSnapshot` | 1:N, one row per night, immutable price history. |
| `Reservation → Payment` | 1:N (retries create new payments). Each payment owns its transactions. |
| `Payment → Refund` | 1:N, allows partial refunds. |
| `AuditLog` | No FK to users by design (append-only, survives user deletion). |

## Indexes that matter

- `UX_RoomNightInventories_RoomTypeId_Night` — unique; prevents a duplicate night row.
- `UX_Rooms_RoomNumber` — unique; prevents duplicate room numbers.
- `UX_Reservations_ConfirmationNumber` — unique; guarantees RRS-YYMMDD-XXXXXX uniqueness.
- `IX_Reservations_CheckInDate_CheckOutDate_Status` — availability and arrivals queries.
- `UX_SeasonalRates_RoomTypeId_StartDate_EndDate` — overlapping season detection.
