# User Manual — RRS

A guide to every screen, for guests and for each staff role.

---

## Part 1 — Guests

### Finding a room

Open the site. The homepage has a search bar: **check-in**, **check-out**, **adults**, **children**.
Pick your dates and press **Search availability**.

You land on the results page. Each room card shows the photograph, name, short description, key
amenities, maximum occupancy, the nightly rate, the number of nights, taxes, service charge and the
**total for the stay**. If five or fewer rooms of a type remain, the card says so.

Use the filters on the left to narrow by **price**, **room type** and **capacity**, and the sort
control to order by price or capacity. If nothing is free for your dates, the page suggests the
nearest available dates.

### Room details

Press **View & book** on a card. The detail page shows the full description, a photo gallery, bed
configuration, maximum adults and children, every amenity, the base rate and any seasonal rate that
applies to your dates, and live availability. Change the dates here and the price updates.

### Booking

1. Press **Book this room**. A **10-minute hold** starts — the countdown is shown at the top. The
   room is reserved for you while you complete checkout; if the timer runs out the hold is released.
2. Enter guest details: first name, last name, email, phone, country, and any special requests.
3. Choose a payment method:
   - **Pay in full online** — card or e-wallet through the gateway
   - **Pay a 30% deposit online** — the balance is due at the property
   - **Pay at property** — nothing is charged now
4. Review the summary: room, dates, nights, guests, subtotal, tax, service charge, total, amount due
   now, balance later, and the cancellation policy.
5. Tick the terms box and press **Confirm reservation**.

You receive a **confirmation number** in the form `RRS-YYMMDD-XXXXXX`. The confirmation page offers
a **PDF receipt** download. A confirmation email and SMS are queued.

> You do **not** need an account to book. Creating one later lets you see all your bookings in one
> place.

### Managing your booking

**Signed in:** **My reservations** in the top bar lists every booking with its status and balance.

**Not signed in:** **Find a booking** asks for the confirmation number **and** the email address you
booked with. Both must match.

From a booking you can:

| Action | Rules |
|---|---|
| **Change dates** | Allowed up to 48 hours before check-in, subject to availability. Any price difference is shown before you confirm; an increase is charged, a decrease becomes a refund. |
| **Cancel** | The page shows the fee and the refund **before** you confirm. Free up to 48 hours before check-in; later, the first night is charged. |
| **Pay balance** | Pay the outstanding amount online at any time before check-out. |
| **Download receipt** | Itemised PDF, available once a payment has been taken. |

### Your account

**Register** with an email and password. **Forgot password** sends a reset link. **Profile** lets you
change your name, phone and password.

---

## Part 2 — Staff

Sign in at `/account/login`. Staff land on the **console** (dashboard), not the guest site.

> Staff sessions expire after **15 minutes** of inactivity; guest sessions after **30**. Five failed
> sign-ins lock the account for 15 minutes.

### Dashboard

Cards across the top: total reservations, today's arrivals, today's departures, occupied rooms,
available rooms, dirty rooms, out-of-service rooms, occupancy %, today's revenue, month-to-date
revenue, pending payments, pending refunds. Below: six charts (daily reservations, monthly revenue,
occupancy trend, booking sources, cancellations, payment methods) and lists of recent reservations
and recent activity.

### Front desk

**Front desk → Today** shows four columns: arrivals, in-house, departures, and rooms needing
attention. Each row links to the reservation.

**Room board** shows every room as a tile coloured by status — Clean, Dirty, Occupied, Out of
Service — with the current guest and departure date. It refreshes every 20 seconds. Use the form at
the top to change a room's status; only legal transitions are accepted.

**Walk-in booking** creates a reservation for a guest standing in front of you: pick dates and room
type, enter guest details, take payment, and optionally check them in immediately. It follows the
same availability and pricing rules as an online booking.

**Check-in** requires: guest identification verified, a **Clean** room of the reserved type, not
Occupied, not Out of Service. The page lists only assignable rooms. On success the reservation
becomes **Checked-In** and the room becomes **Occupied**.

**Check-out** shows the outstanding balance. If it is not zero you must either **record a payment**
or, as a Manager, record an **override with a reason**. On success the reservation becomes
**Checked-Out**, the room becomes **Dirty**, and a final receipt is generated.

### Reservations

**Reservations** lists every booking with search by confirmation number, guest name or email, and
filters by status, payment status and date range. Open one to see the full record, its payment
history, its audit trail, and the actions available to your role.

**Record payment** takes cash, card or e-wallet at the desk. The amount is validated against the
outstanding balance server-side.

**Modify** and **Cancel** behave as they do for guests, except that staff may apply an **override**
with a mandatory reason, and a **fee waiver** requires Manager approval.

### Inventory (Manager, Administrator)

| Screen | What you manage |
|---|---|
| **Room types** | Name, description, photos, max adults/children, bed configuration, amenities, base rate, active flag |
| **Rooms** | Room number (unique), floor, room type, operational status. A room with future reservations cannot be deleted. |
| **Rates & seasons** | Base rates, seasonal rates with date ranges (overlaps for the same room type are rejected), blackout dates, tax %, service charge %, deposit % |
| **Amenities** | The amenity catalogue used by room types |

### Reports (Manager, Administrator)

Six reports, each with a date range and room-type filter:

1. **Daily Occupancy** — rooms sold against sellable inventory, occupancy %, ADR, nightly revenue
2. **Daily Revenue** — room revenue, tax, service charge, collections by method, refunds, net
3. **Cancellation** — count, lead time, reason, fee charged, refund, source, room type
4. **Reservation Source** — Web, Mobile, Agent, Walk-in
5. **Daily Reservation Integrity** — any room/night with more than one active reservation. **Must
   return zero rows.**
6. **Payment Reconciliation** — payments against gateway references, matched or unmatched

Every report exports to **CSV** and **PDF**, and the export contains exactly the rows on screen.

### Staff and roles (Administrator)

**Staff → Users** lists accounts with role and status. Create a staff member, assign one of the five
roles, deactivate an account, **reset two-factor authentication** (for a lost phone) and **unlock**
a locked account. You cannot deactivate your own account.

**Staff → Login history** shows every sign-in attempt with IP and outcome.

**Staff → Audit log** is append-only: who did what, to which entity, when (UTC), from which IP, with
old and new values. No role can edit or delete an entry — the database denies `UPDATE` and `DELETE`
on that table to the application login.

### Settings (Administrator)

Every configurable business parameter lives here: hotel name and contact details, currency, hold
minutes, max stay, max advance booking, check-in/out times, tax %, service charge %, deposit %,
cancellation cutoff, modification cutoff, late-cancellation charge, no-show policy, session
timeouts, lockout policy, notification toggles, reminder lead time, payment gateway mode.

Changes take effect within two minutes (settings are cached) or immediately after a restart.

---

## Part 3 — Status reference

### Reservation

| Status | Meaning | Can move to |
|---|---|---|
| Held | Inventory held during checkout | Pending Payment, Confirmed, Cancelled |
| Pending Payment | Awaiting online payment | Confirmed, Cancelled |
| Confirmed | Booked and paid (or pay-at-property) | Checked-In, Cancelled, No-Show |
| Checked-In | Guest is in the room | Checked-Out |
| Checked-Out | Stay complete | — |
| Cancelled | Cancelled by guest or staff | — |
| No-Show | Guest never arrived | — |

### Payment

Unpaid → Pending → Deposit Paid / Paid → Refund Pending → Partially Refunded / Refunded.
Failed is terminal for that attempt; a retry creates a new payment.

### Room

| Status | Meaning | Can move to |
|---|---|---|
| Clean | Ready for a guest | Occupied, Out of Service |
| Occupied | A guest is in it | Dirty |
| Dirty | Needs housekeeping | Clean, Out of Service |
| Out of Service | Not sellable | Dirty |

---

## Part 4 — Troubleshooting

| Problem | What to do |
|---|---|
| "No rooms available" for dates that look free | Check blackout dates and out-of-service rooms under Inventory |
| Cannot check a guest in | The room must be **Clean** and of the reserved type. Change its status on the room board first. |
| Cannot check a guest out | There is an outstanding balance. Record a payment, or have a Manager record an override with a reason. |
| Cannot change dates | Inside the 48-hour cutoff. A Manager can override with a reason. |
| Confirmation email not received | Check **Notification log**; the default transport logs rather than sends until SMTP is configured |
| Report totals look wrong | Run the **Integrity** report first — a double allocation would distort occupancy and revenue |
