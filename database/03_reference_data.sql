/* ============================================================================
   RRS - Room Reservation System
   03_reference_data.sql
   ----------------------------------------------------------------------------
   Reference and configuration data that the application needs in order to run.

   This script is IDEMPOTENT: it inserts only what is missing, so it is safe to
   run more than once. It does NOT create staff accounts - ASP.NET Core Identity
   hashes passwords with PBKDF2 and those hashes must be produced by the
   application. Staff accounts are created by the application's seeder on first
   run (see README, "Administrator account setup").

   Run after 02_schema_and_migrations.sql.
   ============================================================================ */

USE [RRS];
GO

SET NOCOUNT ON;
GO

/* ----------------------------------------------------------------------------
   1. Roles (ASP.NET Core Identity)
   ---------------------------------------------------------------------------- */
DECLARE @now datetime2 = SYSUTCDATETIME();

INSERT INTO [AspNetRoles] ([Id], [Name], [NormalizedName], [ConcurrencyStamp], [Description])
SELECT v.Id, v.Name, UPPER(v.Name), NEWID(), v.Descr
FROM (VALUES
    (N'1f0a1b2c-0001-4a00-9000-000000000001', N'Guest',            N'Books rooms online and manages their own reservations.'),
    (N'1f0a1b2c-0002-4a00-9000-000000000002', N'ReservationAgent', N'Creates and manages reservations on behalf of guests.'),
    (N'1f0a1b2c-0003-4a00-9000-000000000003', N'FrontDesk',        N'Handles arrivals, departures, walk-ins and room status.'),
    (N'1f0a1b2c-0004-4a00-9000-000000000004', N'Manager',          N'Manages inventory, rates, policies, reports and overrides.'),
    (N'1f0a1b2c-0005-4a00-9000-000000000005', N'Administrator',    N'Full system administration, staff accounts and configuration.')
) AS v (Id, Name, Descr)
WHERE NOT EXISTS (SELECT 1 FROM [AspNetRoles] r WHERE r.[NormalizedName] = UPPER(v.Name));
GO

/* ----------------------------------------------------------------------------
   2. Application settings
   These are the configurable business parameters (FRD Section 12 / BR-18).
   The application reads them at runtime; changing a value here takes effect
   within two minutes (settings are cached) or immediately after a restart.
   ---------------------------------------------------------------------------- */
INSERT INTO [Settings] ([Key], [Value], [Description], [Group], [DataType], [IsEditable], [UpdatedUtc])
SELECT v.[Key], v.[Value], v.[Description], v.[Group], v.[DataType], 1, SYSUTCDATETIME()
FROM (VALUES
    (N'Hotel.Name',                    N'The Meridian',        N'Property name shown across the site.',                        N'Hotel',         N'string'),
    (N'Hotel.Tagline',                 N'Harbourside calm, city energy', N'Short tagline for the homepage hero.',               N'Hotel',         N'string'),
    (N'Hotel.Address',                 N'12 Harbour Promenade, Singapore 018956', N'Property address.',                          N'Hotel',         N'string'),
    (N'Hotel.Phone',                   N'+65 6000 1200',       N'Reservations telephone.',                                     N'Hotel',         N'string'),
    (N'Hotel.Email',                   N'reservations@themeridian.example', N'Reservations email.',                             N'Hotel',         N'string'),
    (N'Hotel.Description',             N'A 96-room harbourside hotel with rooftop pool, spa and two restaurants, five minutes from the waterfront promenade.', N'Property description.', N'Hotel', N'text'),

    (N'Booking.Currency',              N'USD',                 N'ISO currency code used for all pricing.',                     N'Booking',       N'string'),
    (N'Booking.CurrencySymbol',        N'$',                   N'Currency symbol for display.',                                N'Booking',       N'string'),
    (N'Booking.HoldMinutes',           N'10',                  N'Minutes an inventory hold is kept during checkout.',          N'Booking',       N'int'),
    (N'Booking.MaxStayNights',         N'30',                  N'Maximum nights per reservation.',                             N'Booking',       N'int'),
    (N'Booking.MaxAdvanceDays',        N'365',                 N'How far ahead bookings may be made.',                         N'Booking',       N'int'),
    (N'Booking.CheckInTime',           N'14:00',               N'Standard check-in time.',                                     N'Booking',       N'string'),
    (N'Booking.CheckOutTime',          N'12:00',               N'Standard check-out time.',                                    N'Booking',       N'string'),
    (N'Booking.LowAvailabilityThreshold', N'5',                N'Show "only N left" at or below this count.',                  N'Booking',       N'int'),

    (N'Pricing.TaxRate',               N'10',                  N'Tax percentage applied to room subtotal.',                    N'Pricing',       N'decimal'),
    (N'Pricing.ServiceChargeRate',     N'5',                   N'Service charge percentage.',                                  N'Pricing',       N'decimal'),
    (N'Pricing.DepositRate',           N'30',                  N'Deposit percentage for deposit payments.',                    N'Pricing',       N'decimal'),

    (N'Policy.CancellationCutoffHours',    N'48',              N'Free cancellation window before check-in.',                   N'Policy',        N'int'),
    (N'Policy.ModificationCutoffHours',    N'48',              N'Latest date change before arrival.',                          N'Policy',        N'int'),
    (N'Policy.LateCancellationChargeNights', N'1',             N'Nights charged for a late cancellation.',                     N'Policy',        N'int'),
    (N'Policy.NoShowChargeFullStay',       N'true',            N'Charge the full stay for a no-show.',                         N'Policy',        N'bool'),
    (N'Policy.CancellationPolicyText',     N'Free cancellation up to 48 hours before check-in. Cancellations made later are charged the first night. No-shows are charged the full stay.', N'Policy text shown to guests.', N'Policy', N'text'),

    (N'Security.StaffSessionMinutes',  N'15',                  N'Staff inactivity timeout.',                                   N'Security',      N'int'),
    (N'Security.GuestSessionMinutes',  N'30',                  N'Guest inactivity timeout.',                                   N'Security',      N'int'),
    (N'Security.LockoutMinutes',       N'15',                  N'Account lockout duration.',                                   N'Security',      N'int'),
    (N'Security.MaxFailedAttempts',    N'5',                   N'Failed sign-ins before lockout.',                             N'Security',      N'int'),
    (N'Security.RequireStaffMfa',      N'false',               N'Require two-factor authentication for staff.',                N'Security',      N'bool'),

    (N'Notifications.EmailEnabled',    N'true',                N'Send email notifications.',                                   N'Notifications', N'bool'),
    (N'Notifications.SmsEnabled',      N'true',                N'Send SMS notifications.',                                     N'Notifications', N'bool'),
    (N'Notifications.ReminderHoursBefore', N'24',              N'Hours before arrival to send the reminder.',                  N'Notifications', N'int'),

    (N'Payment.Gateway',               N'Sandbox',             N'Active payment gateway.',                                     N'Payment',       N'string'),
    (N'Payment.SandboxMode',           N'true',                N'Run the gateway in sandbox mode.',                            N'Payment',       N'bool')
) AS v ([Key], [Value], [Description], [Group], [DataType])
WHERE NOT EXISTS (SELECT 1 FROM [Settings] s WHERE s.[Key] = v.[Key]);
GO

/* ----------------------------------------------------------------------------
   3. Amenities
   ---------------------------------------------------------------------------- */
INSERT INTO [Amenities] ([Name], [Icon], [Category], [IsActive])
SELECT v.[Name], v.[Icon], v.[Category], 1
FROM (VALUES
    (N'Free Wi-Fi',              N'bi-wifi',        N'Technology'),
    (N'Smart TV',                N'bi-tv',          N'Technology'),
    (N'USB charging',            N'bi-usb-plug',    N'Technology'),
    (N'Air conditioning',        N'bi-snow',        N'Comfort'),
    (N'Blackout curtains',       N'bi-moon-stars',  N'Comfort'),
    (N'Coffee machine',          N'bi-cup-hot',     N'Comfort'),
    (N'Minibar',                 N'bi-cup-straw',   N'Comfort'),
    (N'Safe',                    N'bi-shield-lock', N'Comfort'),
    (N'Rain shower',             N'bi-droplet',     N'Bathroom'),
    (N'Bathtub',                 N'bi-water',       N'Bathroom'),
    (N'Bathrobes & slippers',    N'bi-bag-heart',   N'Bathroom'),
    (N'Hair dryer',              N'bi-wind',        N'Bathroom'),
    (N'Work desk',               N'bi-laptop',      N'Work'),
    (N'Iron & board',            N'bi-scissors',    N'Work'),
    (N'Balcony',                 N'bi-door-open',   N'View'),
    (N'Harbour view',            N'bi-water',       N'View'),
    (N'City view',               N'bi-buildings',   N'View'),
    (N'Lounge access',           N'bi-stars',       N'Extras'),
    (N'Complimentary breakfast', N'bi-egg-fried',   N'Extras'),
    (N'Airport transfer',        N'bi-airplane',    N'Extras')
) AS v ([Name], [Icon], [Category])
WHERE NOT EXISTS (SELECT 1 FROM [Amenities] a WHERE a.[Name] = v.[Name]);
GO

/* ----------------------------------------------------------------------------
   4. Room types
   ---------------------------------------------------------------------------- */
INSERT INTO [RoomTypes] ([Name], [Slug], [ShortDescription], [Description], [MaxAdults], [MaxChildren],
                         [BedConfiguration], [BaseRate], [SizeSqm], [IsActive], [SortOrder], [CreatedUtc])
SELECT v.[Name], v.[Slug], v.[Short], v.[Descr], v.[Adults], v.[Children],
       v.[Beds], v.[Rate], v.[Size], 1, v.[Sort], SYSUTCDATETIME()
FROM (VALUES
    (N'Deluxe King', N'deluxe-king',
     N'A calm harbour-facing room with a king bed and rain shower.',
     N'Our signature room. Floor-to-ceiling windows frame the harbour, a king bed dressed in Egyptian cotton anchors the space, and the marble bathroom has a walk-in rain shower. Ideal for couples or the single traveller who likes room to breathe.',
     2, 1, N'1 king bed', CAST(220.00 AS decimal(18,2)), 32, 1),

    (N'Premier Twin', N'premier-twin',
     N'Two queen beds, city outlook, generous workspace.',
     N'Designed for friends travelling together or a family with one child. Two queen beds, a generous desk, and a bathroom with both a rain shower and a deep tub. The city-facing windows catch the evening light beautifully.',
     2, 2, N'2 queen beds', CAST(245.00 AS decimal(18,2)), 36, 2),

    (N'Family Suite', N'family-suite',
     N'Two connected rooms, lounge area, sleeps four.',
     N'A proper suite: a king bedroom connected to a twin room, a separate lounge with sofa bed, and a dining nook. Sleeps four adults comfortably, or two adults and three children. Complimentary breakfast for all occupants.',
     4, 3, N'1 king + 2 twin beds', CAST(420.00 AS decimal(18,2)), 62, 3),

    (N'Harbour Penthouse', N'harbour-penthouse',
     N'Top-floor terrace, panoramic views, butler service.',
     N'The top floor, entirely yours. A wraparound terrace with outdoor seating, a king bed under a skylight, a freestanding tub positioned for the view, and a butler on call. The most requested room in the building.',
     2, 1, N'1 super-king bed', CAST(780.00 AS decimal(18,2)), 95, 4),

    (N'Compact Double', N'compact-double',
     N'Smart, efficient room for short city stays.',
     N'Everything you need and nothing you don''t. A double bed, a compact desk, a powerful shower and excellent blackout curtains. Popular with business travellers on a two-night stay.',
     2, 0, N'1 double bed', CAST(165.00 AS decimal(18,2)), 24, 5)
) AS v ([Name], [Slug], [Short], [Descr], [Adults], [Children], [Beds], [Rate], [Size], [Sort])
WHERE NOT EXISTS (SELECT 1 FROM [RoomTypes] t WHERE t.[Slug] = v.[Slug]);
GO

/* ----------------------------------------------------------------------------
   5. Room photos
   ---------------------------------------------------------------------------- */
INSERT INTO [RoomPhotos] ([RoomTypeId], [Url], [Caption], [IsPrimary], [SortOrder])
SELECT t.[Id], v.[Url], t.[Name], v.[IsPrimary], v.[SortOrder]
FROM (VALUES
    (N'deluxe-king', N'https://images.unsplash.com/photo-1611892440504-42a792e24d32?w=1200&q=80', 1, 0),
    (N'deluxe-king', N'https://images.unsplash.com/photo-1590490360182-c33d57733427?w=1200&q=80', 0, 1),
    (N'deluxe-king', N'https://images.unsplash.com/photo-1584132967334-10e028bd69f7?w=1200&q=80', 0, 2),
    (N'premier-twin', N'https://images.unsplash.com/photo-1566665797739-1674de7a421a?w=1200&q=80', 1, 0),
    (N'premier-twin', N'https://images.unsplash.com/photo-1595576508898-0ad5c879a061?w=1200&q=80', 0, 1),
    (N'premier-twin', N'https://images.unsplash.com/photo-1505693416388-ac5ce068fe85?w=1200&q=80', 0, 2),
    (N'family-suite', N'https://images.unsplash.com/photo-1582719478250-c89cae4dc85b?w=1200&q=80', 1, 0),
    (N'family-suite', N'https://images.unsplash.com/photo-1631049307264-da0ec9d70304?w=1200&q=80', 0, 1),
    (N'family-suite', N'https://images.unsplash.com/photo-1618773928121-c32242e63f39?w=1200&q=80', 0, 2),
    (N'harbour-penthouse', N'https://images.unsplash.com/photo-1591088398332-8a7791972843?w=1200&q=80', 1, 0),
    (N'harbour-penthouse', N'https://images.unsplash.com/photo-1560448204-e02f11c3d0e2?w=1200&q=80', 0, 1),
    (N'harbour-penthouse', N'https://images.unsplash.com/photo-1615874959474-d609969a20ed?w=1200&q=80', 0, 2),
    (N'compact-double', N'https://images.unsplash.com/photo-1522771739844-6a9f6d5f14af?w=1200&q=80', 1, 0),
    (N'compact-double', N'https://images.unsplash.com/photo-1560185007-cde436f6a4d0?w=1200&q=80', 0, 1)
) AS v ([Slug], [Url], [IsPrimary], [SortOrder])
JOIN [RoomTypes] t ON t.[Slug] = v.[Slug]
WHERE NOT EXISTS (SELECT 1 FROM [RoomPhotos] p WHERE p.[RoomTypeId] = t.[Id] AND p.[Url] = v.[Url]);
GO

/* ----------------------------------------------------------------------------
   6. Room type amenities
   ---------------------------------------------------------------------------- */
INSERT INTO [RoomTypeAmenities] ([RoomTypeId], [AmenityId])
SELECT t.[Id], a.[Id]
FROM (VALUES
    (N'deluxe-king', N'Free Wi-Fi'), (N'deluxe-king', N'Smart TV'), (N'deluxe-king', N'Air conditioning'),
    (N'deluxe-king', N'Coffee machine'), (N'deluxe-king', N'Rain shower'), (N'deluxe-king', N'Safe'),
    (N'deluxe-king', N'Harbour view'), (N'deluxe-king', N'Work desk'),

    (N'premier-twin', N'Free Wi-Fi'), (N'premier-twin', N'Smart TV'), (N'premier-twin', N'Air conditioning'),
    (N'premier-twin', N'Bathtub'), (N'premier-twin', N'Rain shower'), (N'premier-twin', N'Minibar'),
    (N'premier-twin', N'City view'), (N'premier-twin', N'Iron & board'),

    (N'family-suite', N'Free Wi-Fi'), (N'family-suite', N'Smart TV'), (N'family-suite', N'Air conditioning'),
    (N'family-suite', N'Complimentary breakfast'), (N'family-suite', N'Bathtub'), (N'family-suite', N'Coffee machine'),
    (N'family-suite', N'Balcony'), (N'family-suite', N'Safe'), (N'family-suite', N'Lounge access'),

    (N'harbour-penthouse', N'Free Wi-Fi'), (N'harbour-penthouse', N'Smart TV'), (N'harbour-penthouse', N'Air conditioning'),
    (N'harbour-penthouse', N'Balcony'), (N'harbour-penthouse', N'Harbour view'), (N'harbour-penthouse', N'Bathtub'),
    (N'harbour-penthouse', N'Coffee machine'), (N'harbour-penthouse', N'Lounge access'),
    (N'harbour-penthouse', N'Airport transfer'), (N'harbour-penthouse', N'Bathrobes & slippers'),

    (N'compact-double', N'Free Wi-Fi'), (N'compact-double', N'Smart TV'), (N'compact-double', N'Air conditioning'),
    (N'compact-double', N'Rain shower'), (N'compact-double', N'Blackout curtains'), (N'compact-double', N'USB charging')
) AS v ([Slug], [Amenity])
JOIN [RoomTypes] t ON t.[Slug] = v.[Slug]
JOIN [Amenities] a ON a.[Name] = v.[Amenity]
WHERE NOT EXISTS (SELECT 1 FROM [RoomTypeAmenities] x WHERE x.[RoomTypeId] = t.[Id] AND x.[AmenityId] = a.[Id]);
GO

/* ----------------------------------------------------------------------------
   7. Physical rooms - 6 per room type, floors 2 to 4
   Room numbers are derived from the room type id so they stay unique.
   ---------------------------------------------------------------------------- */
INSERT INTO [Rooms] ([RoomNumber], [RoomTypeId], [Floor], [Status], [IsActive], [CreatedUtc])
SELECT CONCAT(2 + (n.i / 3), RIGHT('00' + CAST(t.[Id] AS varchar(2)), 2), (n.i % 3) + 1),
       t.[Id], 2 + (n.i / 3), 0 /* Clean */, 1, SYSUTCDATETIME()
FROM [RoomTypes] t
CROSS JOIN (VALUES (0),(1),(2),(3),(4),(5)) AS n (i)
WHERE NOT EXISTS (
    SELECT 1 FROM [Rooms] r
    WHERE r.[RoomTypeId] = t.[Id]
      AND r.[RoomNumber] = CONCAT(2 + (n.i / 3), RIGHT('00' + CAST(t.[Id] AS varchar(2)), 2), (n.i % 3) + 1)
);
GO

/* ----------------------------------------------------------------------------
   8. Seasonal rates - peak season 20 Dec to 5 Jan at 135% of base
   ---------------------------------------------------------------------------- */
INSERT INTO [SeasonalRates] ([RoomTypeId], [Name], [StartDate], [EndDate], [NightlyRate], [IsActive], [CreatedUtc])
SELECT t.[Id], N'Peak season',
       DATEFROMPARTS(YEAR(SYSUTCDATETIME()), 12, 20),
       DATEFROMPARTS(YEAR(SYSUTCDATETIME()) + 1, 1, 5),
       CAST(ROUND(t.[BaseRate] * 1.35, 2) AS decimal(18,2)), 1, SYSUTCDATETIME()
FROM [RoomTypes] t
WHERE NOT EXISTS (
    SELECT 1 FROM [SeasonalRates] s
    WHERE s.[RoomTypeId] = t.[Id] AND s.[Name] = N'Peak season'
);
GO

/* ----------------------------------------------------------------------------
   9. Notification templates
   Placeholders: {{GuestName}} {{ConfirmationNumber}} {{RoomType}} {{CheckIn}}
                 {{CheckOut}} {{Nights}} {{Total}} {{Paid}} {{Balance}}
                 {{RoomNumber}} {{Policy}} {{HotelName}} {{HotelPhone}}
   ---------------------------------------------------------------------------- */
INSERT INTO [NotificationTemplates] ([Event], [Channel], [Name], [Subject], [BodyHtml], [BodyText], [IsActive], [UpdatedUtc])
SELECT v.[Event], v.[Channel], v.[Name], v.[Subject], v.[BodyHtml], v.[BodyText], 1, SYSUTCDATETIME()
FROM (VALUES
    (0 /* BookingConfirmation */, 0 /* Email */, N'Booking confirmation (email)',
     N'Your reservation {{ConfirmationNumber}} is confirmed',
     N'<h2>Your reservation is confirmed</h2><p>Dear {{GuestName}},</p><p>Thank you for booking with {{HotelName}}. Your reservation <strong>{{ConfirmationNumber}}</strong> is confirmed.</p><table cellpadding="6"><tr><td>Room</td><td>{{RoomType}}</td></tr><tr><td>Check-in</td><td>{{CheckIn}}</td></tr><tr><td>Check-out</td><td>{{CheckOut}}</td></tr><tr><td>Nights</td><td>{{Nights}}</td></tr><tr><td>Total</td><td>{{Total}}</td></tr><tr><td>Paid</td><td>{{Paid}}</td></tr><tr><td>Balance</td><td>{{Balance}}</td></tr></table><p>{{Policy}}</p><p>We look forward to welcoming you.<br/>{{HotelName}} &middot; {{HotelPhone}}</p>',
     N'Dear {{GuestName}}, your reservation {{ConfirmationNumber}} for {{RoomType}} from {{CheckIn}} to {{CheckOut}} is confirmed. Total {{Total}}, paid {{Paid}}, balance {{Balance}}.'),

    (0, 1 /* Sms */, N'Booking confirmation (SMS)',
     N'',
     N'',
     N'{{HotelName}}: booking {{ConfirmationNumber}} confirmed. {{RoomType}}, {{CheckIn}} to {{CheckOut}}. Total {{Total}}. Call {{HotelPhone}}.'),

    (1 /* BookingCancellation */, 0, N'Booking cancelled (email)',
     N'Reservation {{ConfirmationNumber}} cancelled',
     N'<h2>Your reservation has been cancelled</h2><p>Dear {{GuestName}},</p><p>Your reservation <strong>{{ConfirmationNumber}}</strong> for {{RoomType}} ({{CheckIn}} to {{CheckOut}}) has been cancelled.</p><p>Any refund due will be returned to your original payment method.</p>',
     N'Dear {{GuestName}}, your reservation {{ConfirmationNumber}} for {{RoomType}} ({{CheckIn}} to {{CheckOut}}) has been cancelled.'),

    (2 /* DateModification */, 0, N'Dates changed (email)',
     N'Your reservation {{ConfirmationNumber}} has new dates',
     N'<h2>Your dates have changed</h2><p>Dear {{GuestName}},</p><p>Reservation <strong>{{ConfirmationNumber}}</strong> now runs from {{CheckIn}} to {{CheckOut}} ({{Nights}} nights).</p><p>New total: {{Total}}. Balance: {{Balance}}.</p>',
     N'Dear {{GuestName}}, reservation {{ConfirmationNumber}} now runs from {{CheckIn}} to {{CheckOut}}. New total {{Total}}.'),

    (3 /* PaymentFailure */, 0, N'Payment failed (email)',
     N'We could not process your payment',
     N'<h2>Payment not completed</h2><p>Dear {{GuestName}},</p><p>We could not process the payment for reservation <strong>{{ConfirmationNumber}}</strong>. Your room is held for a short time - please try again or choose pay at property.</p>',
     N'Dear {{GuestName}}, we could not process the payment for {{ConfirmationNumber}}. Please try again while the room is still held.'),

    (4 /* RefundStatusUpdate */, 0, N'Refund status (email)',
     N'Refund update for {{ConfirmationNumber}}',
     N'<h2>Refund update</h2><p>Dear {{GuestName}},</p><p>There is an update to the refund for reservation <strong>{{ConfirmationNumber}}</strong>. Amount: {{Total}}.</p>',
     N'Dear {{GuestName}}, there is an update to the refund for {{ConfirmationNumber}}. Amount {{Total}}.'),

    (5 /* CheckInReminder */, 0, N'Check-in reminder (email)',
     N'Your stay starts tomorrow - {{ConfirmationNumber}}',
     N'<h2>See you tomorrow</h2><p>Dear {{GuestName}},</p><p>Your stay in the {{RoomType}} begins {{CheckIn}}. Check-in is from 14:00.</p><p>{{HotelName}} &middot; {{HotelAddress}}</p>',
     N'Dear {{GuestName}}, your stay in the {{RoomType}} begins {{CheckIn}}. Check-in from 14:00. {{HotelName}}.'),

    (5, 1, N'Check-in reminder (SMS)',
     N'',
     N'',
     N'{{HotelName}}: see you tomorrow. Booking {{ConfirmationNumber}}, {{RoomType}}, check-in {{CheckIn}} from 14:00.'),

    (6 /* PaymentReceipt */, 0, N'Payment receipt (email)',
     N'Your receipt for {{ConfirmationNumber}}',
     N'<h2>Payment received</h2><p>Dear {{GuestName}},</p><p>Thank you - we have received {{Paid}} for reservation <strong>{{ConfirmationNumber}}</strong>. Your itemised receipt is attached as a PDF.</p>',
     N'Dear {{GuestName}}, we have received {{Paid}} for reservation {{ConfirmationNumber}}. Your receipt is attached.')
) AS v ([Event], [Channel], [Name], [Subject], [BodyHtml], [BodyText])
WHERE NOT EXISTS (
    SELECT 1 FROM [NotificationTemplates] t
    WHERE t.[Event] = v.[Event] AND t.[Channel] = v.[Channel] AND t.[Name] = v.[Name]
);
GO

PRINT 'Reference data loaded.';
PRINT 'Staff accounts are created by the application on first run (see README).';
GO
