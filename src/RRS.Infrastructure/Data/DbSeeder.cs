using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;

namespace RRS.Infrastructure.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(AppDbContext db, UserManager<AppUser> users, RoleManager<AppRole> roles,
        ILogger log, bool seedDemoData = true)
    {
        await SeedRolesAsync(roles, log);
        await SeedSettingsAsync(db);
        await SeedTemplatesAsync(db);
        await SeedAmenitiesAsync(db);
        await SeedRoomTypesAsync(db, seedDemoData);
        await SeedUsersAsync(users, log);
        await SeedDemoReservationsAsync(db, seedDemoData, log);
        await db.SaveChangesAsync();
    }

    private static async Task SeedRolesAsync(RoleManager<AppRole> roles, ILogger log)
    {
        var descriptions = new Dictionary<string, string>
        {
            [Roles.Guest] = "Books rooms online and manages their own reservations.",
            [Roles.ReservationAgent] = "Creates and manages reservations on behalf of guests.",
            [Roles.FrontDesk] = "Handles arrivals, departures, walk-ins and room status.",
            [Roles.Manager] = "Manages inventory, rates, policies, reports and overrides.",
            [Roles.Administrator] = "Full system administration, staff accounts and configuration."
        };

        foreach (var role in Roles.All)
        {
            if (await roles.RoleExistsAsync(role)) continue;
            var result = await roles.CreateAsync(new AppRole { Name = role, Description = descriptions[role] });
            if (!result.Succeeded)
                log.LogWarning("Could not create role {Role}: {Errors}", role,
                    string.Join("; ", result.Errors.Select(e => e.Description)));
        }
    }

    private static async Task SeedSettingsAsync(AppDbContext db)
    {
        if (await db.Settings.AnyAsync()) return;

        var defaults = new (string Key, string Value, string Group, string Type, string Description)[]
        {
            (Services.SettingKeys.HotelName, "The Meridian", "Hotel", "string", "Property name shown across the site."),
            (Services.SettingKeys.HotelTagline, "Harbourside calm, city energy", "Hotel", "string", "Short tagline for the homepage hero."),
            (Services.SettingKeys.HotelAddress, "12 Harbour Promenade, Singapore 018956", "Hotel", "string", "Property address."),
            (Services.SettingKeys.HotelPhone, "+65 6000 1200", "Hotel", "string", "Reservations telephone."),
            (Services.SettingKeys.HotelEmail, "reservations@themeridian.example", "Hotel", "string", "Reservations email."),
            (Services.SettingKeys.HotelDescription, "A 96-room harbourside hotel with rooftop pool, spa and two restaurants, five minutes from the waterfront promenade.", "Hotel", "text", "Property description."),

            (Services.SettingKeys.Currency, "USD", "Booking", "string", "ISO currency code used for all pricing."),
            (Services.SettingKeys.CurrencySymbol, "$", "Booking", "string", "Currency symbol for display."),
            (Services.SettingKeys.HoldMinutes, "10", "Booking", "int", "Minutes an inventory hold is kept during checkout."),
            (Services.SettingKeys.MaxStayNights, "30", "Booking", "int", "Maximum nights per reservation."),
            (Services.SettingKeys.MaxAdvanceDays, "365", "Booking", "int", "How far ahead bookings may be made."),
            (Services.SettingKeys.CheckInTime, "14:00", "Booking", "string", "Standard check-in time."),
            (Services.SettingKeys.CheckOutTime, "12:00", "Booking", "string", "Standard check-out time."),
            (Services.SettingKeys.LowAvailabilityThreshold, "5", "Booking", "int", "Show 'only N left' at or below this count."),

            (Services.SettingKeys.TaxRate, "10", "Pricing", "decimal", "Tax percentage applied to room subtotal."),
            (Services.SettingKeys.ServiceChargeRate, "5", "Pricing", "decimal", "Service charge percentage."),
            (Services.SettingKeys.DepositRate, "30", "Pricing", "decimal", "Deposit percentage for deposit payments."),

            (Services.SettingKeys.CancellationCutoffHours, "48", "Policy", "int", "Free cancellation window before check-in."),
            (Services.SettingKeys.ModificationCutoffHours, "48", "Policy", "int", "Latest date change before arrival."),
            (Services.SettingKeys.LateCancellationChargeNights, "1", "Policy", "int", "Nights charged for a late cancellation."),
            (Services.SettingKeys.NoShowChargeFullStay, "true", "Policy", "bool", "Charge the full stay for a no-show."),
            (Services.SettingKeys.CancellationPolicyText,
                "Free cancellation up to 48 hours before check-in. Cancellations made later are charged the first night. No-shows are charged the full stay.",
                "Policy", "text", "Policy text shown to guests and snapshotted onto reservations."),

            (Services.SettingKeys.StaffSessionMinutes, "15", "Security", "int", "Staff inactivity timeout."),
            (Services.SettingKeys.GuestSessionMinutes, "30", "Security", "int", "Guest inactivity timeout."),
            (Services.SettingKeys.LockoutMinutes, "15", "Security", "int", "Account lockout duration."),
            (Services.SettingKeys.MaxFailedAttempts, "5", "Security", "int", "Failed sign-ins before lockout."),
            (Services.SettingKeys.RequireStaffMfa, "false", "Security", "bool", "Require two-factor authentication for staff."),

            (Services.SettingKeys.EmailEnabled, "true", "Notifications", "bool", "Send email notifications."),
            (Services.SettingKeys.SmsEnabled, "true", "Notifications", "bool", "Send SMS notifications."),
            (Services.SettingKeys.ReminderHoursBefore, "24", "Notifications", "int", "Hours before arrival to send the reminder."),

            (Services.SettingKeys.PaymentGateway, "Sandbox", "Payment", "string", "Active payment gateway."),
            (Services.SettingKeys.PaymentSandboxMode, "true", "Payment", "bool", "Run the gateway in sandbox mode.")
        };

        foreach (var (key, value, group, type, description) in defaults)
        {
            db.Settings.Add(new Setting
            {
                Key = key, Value = value, Group = group, DataType = type,
                Description = description, IsEditable = true, UpdatedUtc = DateTime.UtcNow
            });
        }

        await db.SaveChangesAsync();
    }

    private static async Task SeedTemplatesAsync(AppDbContext db)
    {
        if (await db.NotificationTemplates.AnyAsync()) return;

        string Wrap(string heading, string body) => $@"<!DOCTYPE html>
<html><body style=""margin:0;padding:0;background:#f4f5f7;font-family:Segoe UI,Helvetica,Arial,sans-serif;"">
<table width=""100%"" cellpadding=""0"" cellspacing=""0"" style=""background:#f4f5f7;padding:24px 0;"">
<tr><td align=""center"">
<table width=""600"" cellpadding=""0"" cellspacing=""0"" style=""background:#ffffff;border-radius:10px;overflow:hidden;"">
<tr><td style=""background:#0F3D3E;padding:22px 28px;color:#ffffff;"">
<div style=""font-size:19px;font-weight:600;"">The Meridian</div>
<div style=""font-size:12px;opacity:.75;margin-top:2px;"">Harbourside calm, city energy</div>
</td></tr>
<tr><td style=""padding:26px 28px;color:#1f2937;font-size:14px;line-height:1.6;"">
<h2 style=""margin:0 0 14px;font-size:18px;color:#0F3D3E;"">{heading}</h2>
{body}
</td></tr>
<tr><td style=""padding:18px 28px;background:#f9fafb;color:#6b7280;font-size:11px;"">
The Meridian · 12 Harbour Promenade, Singapore · +65 6000 1200
</td></tr>
</table></td></tr></table></body></html>";

        var templates = new List<NotificationTemplate>
        {
            new()
            {
                Event = NotificationEvent.BookingConfirmation, Channel = NotificationChannel.Email,
                Name = "Booking confirmation (email)",
                Subject = "Your reservation {{ConfirmationNumber}} is confirmed",
                BodyHtml = Wrap("Your reservation is confirmed",
                    @"<p>Dear {{GuestName}},</p>
<p>Thank you for choosing The Meridian. Your reservation is confirmed.</p>
<table cellpadding=""6"" style=""border-collapse:collapse;font-size:13px;margin:14px 0;"">
<tr><td style=""color:#6b7280;"">Confirmation</td><td><strong>{{ConfirmationNumber}}</strong></td></tr>
<tr><td style=""color:#6b7280;"">Room</td><td>{{RoomType}}</td></tr>
<tr><td style=""color:#6b7280;"">Check-in</td><td>{{CheckIn}} from 14:00</td></tr>
<tr><td style=""color:#6b7280;"">Check-out</td><td>{{CheckOut}} by 12:00</td></tr>
<tr><td style=""color:#6b7280;"">Guests</td><td>{{Adults}} adult(s), {{Children}} child(ren)</td></tr>
<tr><td style=""color:#6b7280;"">Total</td><td><strong>{{Total}}</strong></td></tr>
<tr><td style=""color:#6b7280;"">Paid</td><td>{{Paid}}</td></tr>
<tr><td style=""color:#6b7280;"">Balance</td><td>{{Balance}}</td></tr>
</table>
<p>Your itemised receipt is attached. We look forward to welcoming you.</p>"),
                BodyText = "Dear {{GuestName}}, your reservation {{ConfirmationNumber}} for {{RoomType}} from {{CheckIn}} to {{CheckOut}} is confirmed. Total {{Total}}, paid {{Paid}}, balance {{Balance}}."
            },
            new()
            {
                Event = NotificationEvent.BookingConfirmation, Channel = NotificationChannel.Sms,
                Name = "Booking confirmation (SMS)",
                Subject = "Booking confirmed",
                BodyHtml = "",
                BodyText = "The Meridian: booking {{ConfirmationNumber}} confirmed for {{CheckIn}} to {{CheckOut}}. Total {{Total}}. See you soon!"
            },
            new()
            {
                Event = NotificationEvent.BookingCancellation, Channel = NotificationChannel.Email,
                Name = "Cancellation (email)",
                Subject = "Reservation {{ConfirmationNumber}} has been cancelled",
                BodyHtml = Wrap("Reservation cancelled",
                    @"<p>Dear {{GuestName}},</p>
<p>Your reservation <strong>{{ConfirmationNumber}}</strong> for {{RoomType}} ({{CheckIn}} to {{CheckOut}}) has been cancelled.</p>
<p>{{Note}}</p>
<p>Any refund due will be processed to your original payment method.</p>"),
                BodyText = "Dear {{GuestName}}, reservation {{ConfirmationNumber}} has been cancelled. {{Note}}"
            },
            new()
            {
                Event = NotificationEvent.BookingCancellation, Channel = NotificationChannel.Sms,
                Name = "Cancellation (SMS)", Subject = "Booking cancelled", BodyHtml = "",
                BodyText = "The Meridian: reservation {{ConfirmationNumber}} has been cancelled. {{Note}}"
            },
            new()
            {
                Event = NotificationEvent.DateModification, Channel = NotificationChannel.Email,
                Name = "Date change (email)",
                Subject = "Your reservation {{ConfirmationNumber}} has been updated",
                BodyHtml = Wrap("Your dates have changed",
                    @"<p>Dear {{GuestName}},</p>
<p>Your reservation <strong>{{ConfirmationNumber}}</strong> has been updated.</p>
<p>New stay: <strong>{{CheckIn}}</strong> to <strong>{{CheckOut}}</strong> ({{Nights}} night(s)).</p>
<p>Updated total: <strong>{{Total}}</strong>. Balance due: {{Balance}}.</p>"),
                BodyText = "Dear {{GuestName}}, reservation {{ConfirmationNumber}} is now {{CheckIn}} to {{CheckOut}}. New total {{Total}}."
            },
            new()
            {
                Event = NotificationEvent.DateModification, Channel = NotificationChannel.Sms,
                Name = "Date change (SMS)", Subject = "Booking updated", BodyHtml = "",
                BodyText = "The Meridian: {{ConfirmationNumber}} updated to {{CheckIn}} - {{CheckOut}}. Total {{Total}}."
            },
            new()
            {
                Event = NotificationEvent.PaymentFailure, Channel = NotificationChannel.Email,
                Name = "Payment failure (email)",
                Subject = "We could not process your payment for {{ConfirmationNumber}}",
                BodyHtml = Wrap("Payment unsuccessful",
                    @"<p>Dear {{GuestName}},</p>
<p>We were unable to process your payment for reservation <strong>{{ConfirmationNumber}}</strong>.</p>
<p>Reason: {{Note}}</p>
<p>Your reservation is still held. You can retry payment from your reservation page.</p>"),
                BodyText = "Dear {{GuestName}}, payment for {{ConfirmationNumber}} failed: {{Note}}. Please retry."
            },
            new()
            {
                Event = NotificationEvent.RefundStatusUpdate, Channel = NotificationChannel.Email,
                Name = "Refund update (email)",
                Subject = "Refund update for {{ConfirmationNumber}}",
                BodyHtml = Wrap("Refund update",
                    @"<p>Dear {{GuestName}},</p>
<p>{{Note}}</p>
<p>Reservation: <strong>{{ConfirmationNumber}}</strong></p>"),
                BodyText = "Dear {{GuestName}}, {{Note}} (reservation {{ConfirmationNumber}})."
            },
            new()
            {
                Event = NotificationEvent.CheckInReminder, Channel = NotificationChannel.Email,
                Name = "Check-in reminder (email)",
                Subject = "Your stay begins tomorrow — {{ConfirmationNumber}}",
                BodyHtml = Wrap("We look forward to welcoming you",
                    @"<p>Dear {{GuestName}},</p>
<p>Your stay at The Meridian begins on <strong>{{CheckIn}}</strong>. Check-in opens at 14:00.</p>
<p>Reservation: <strong>{{ConfirmationNumber}}</strong> · {{RoomType}}</p>
<p>Room: {{RoomNumber}}</p>
<p>Balance due on arrival: {{Balance}}</p>"),
                BodyText = "The Meridian: your stay begins {{CheckIn}}. Reservation {{ConfirmationNumber}}. Balance {{Balance}}."
            },
            new()
            {
                Event = NotificationEvent.CheckInReminder, Channel = NotificationChannel.Sms,
                Name = "Check-in reminder (SMS)", Subject = "Arrival reminder", BodyHtml = "",
                BodyText = "The Meridian: see you tomorrow! Reservation {{ConfirmationNumber}}, check-in from 14:00."
            },
            new()
            {
                Event = NotificationEvent.PaymentReceipt, Channel = NotificationChannel.Email,
                Name = "Payment receipt (email)",
                Subject = "Receipt for {{ConfirmationNumber}}",
                BodyHtml = Wrap("Payment received",
                    @"<p>Dear {{GuestName}},</p>
<p>We have received your payment for reservation <strong>{{ConfirmationNumber}}</strong>.</p>
<p>Amount paid to date: <strong>{{Paid}}</strong>. Balance: {{Balance}}.</p>
<p>Your itemised receipt is attached as a PDF.</p>"),
                BodyText = "The Meridian: payment received for {{ConfirmationNumber}}. Paid {{Paid}}, balance {{Balance}}."
            }
        };

        db.NotificationTemplates.AddRange(templates);
        await db.SaveChangesAsync();
    }

    private static async Task SeedAmenitiesAsync(AppDbContext db)
    {
        if (await db.Amenities.AnyAsync()) return;

        var amenities = new (string Name, string Icon, string Category)[]
        {
            ("Free Wi-Fi", "bi-wifi", "Technology"),
            ("Smart TV", "bi-tv", "Technology"),
            ("USB charging", "bi-usb-plug", "Technology"),
            ("Air conditioning", "bi-snow", "Comfort"),
            ("Blackout curtains", "bi-moon-stars", "Comfort"),
            ("Coffee machine", "bi-cup-hot", "Comfort"),
            ("Minibar", "bi-cup-straw", "Comfort"),
            ("Safe", "bi-shield-lock", "Comfort"),
            ("Rain shower", "bi-droplet", "Bathroom"),
            ("Bathtub", "bi-water", "Bathroom"),
            ("Bathrobes & slippers", "bi-bag-heart", "Bathroom"),
            ("Hair dryer", "bi-wind", "Bathroom"),
            ("Work desk", "bi-laptop", "Work"),
            ("Iron & board", "bi-scissors", "Work"),
            ("Balcony", "bi-door-open", "View"),
            ("Harbour view", "bi-water", "View"),
            ("City view", "bi-buildings", "View"),
            ("Lounge access", "bi-stars", "Extras"),
            ("Complimentary breakfast", "bi-egg-fried", "Extras"),
            ("Airport transfer", "bi-airplane", "Extras")
        };

        foreach (var (name, icon, category) in amenities)
            db.Amenities.Add(new Amenity { Name = name, Icon = icon, Category = category });

        await db.SaveChangesAsync();
    }

    private static async Task SeedRoomTypesAsync(AppDbContext db, bool seedDemoData)
    {
        if (await db.RoomTypes.AnyAsync()) return;

        var amenityMap = await db.Amenities.ToDictionaryAsync(a => a.Name, a => a.Id);

        var defs = new (string Name, string Slug, string Short, string Desc, int Adults, int Children,
            string Beds, decimal Rate, int Size, int Sort, string[] Amenities, string[] Photos)[]
        {
            ("Deluxe King", "deluxe-king",
                "A calm harbour-facing room with a king bed and rain shower.",
                "Our signature room. Floor-to-ceiling windows frame the harbour, a king bed dressed in Egyptian cotton anchors the space, and the marble bathroom has a walk-in rain shower. Ideal for couples or the single traveller who likes room to breathe.",
                2, 1, "1 king bed", 220m, 32, 1,
                new[] { "Free Wi-Fi", "Smart TV", "Air conditioning", "Coffee machine", "Rain shower", "Safe", "Harbour view", "Work desk" },
                new[] { "https://images.unsplash.com/photo-1611892440504-42a792e24d32?w=1200&q=80",
                        "https://images.unsplash.com/photo-1590490360182-c33d57733427?w=1200&q=80",
                        "https://images.unsplash.com/photo-1584132967334-10e028bd69f7?w=1200&q=80" }),

            ("Premier Twin", "premier-twin",
                "Two queen beds, city outlook, generous workspace.",
                "Designed for friends travelling together or a family with one child. Two queen beds, a generous desk, and a bathroom with both a rain shower and a deep tub. The city-facing windows catch the evening light beautifully.",
                2, 2, "2 queen beds", 245m, 36, 2,
                new[] { "Free Wi-Fi", "Smart TV", "Air conditioning", "Bathtub", "Rain shower", "Minibar", "City view", "Iron & board" },
                new[] { "https://images.unsplash.com/photo-1566665797739-1674de7a421a?w=1200&q=80",
                        "https://images.unsplash.com/photo-1595576508898-0ad5c879a061?w=1200&q=80",
                        "https://images.unsplash.com/photo-1505693416388-ac5ce068fe85?w=1200&q=80" }),

            ("Family Suite", "family-suite",
                "Two connected rooms, lounge area, sleeps four.",
                "A proper suite: a king bedroom connected to a twin room, a separate lounge with sofa bed, and a dining nook. Sleeps four adults comfortably, or two adults and three children. Complimentary breakfast for all occupants.",
                4, 3, "1 king + 2 twin beds", 420m, 62, 3,
                new[] { "Free Wi-Fi", "Smart TV", "Air conditioning", "Complimentary breakfast", "Bathtub", "Coffee machine", "Balcony", "Safe", "Lounge access" },
                new[] { "https://images.unsplash.com/photo-1582719478250-c89cae4dc85b?w=1200&q=80",
                        "https://images.unsplash.com/photo-1631049307264-da0ec9d70304?w=1200&q=80",
                        "https://images.unsplash.com/photo-1618773928121-c32242e63f39?w=1200&q=80" }),

            ("Harbour Penthouse", "harbour-penthouse",
                "Top-floor terrace, panoramic views, butler service.",
                "The top floor, entirely yours. A wraparound terrace with outdoor seating, a king bed under a skylight, a freestanding tub positioned for the view, and a butler on call. The most requested room in the building.",
                2, 1, "1 super-king bed", 780m, 95, 4,
                new[] { "Free Wi-Fi", "Smart TV", "Air conditioning", "Balcony", "Harbour view", "Bathtub", "Coffee machine", "Lounge access", "Airport transfer", "Bathrobes & slippers" },
                new[] { "https://images.unsplash.com/photo-1591088398332-8a7791972843?w=1200&q=80",
                        "https://images.unsplash.com/photo-1560448204-e02f11c3d0e2?w=1200&q=80",
                        "https://images.unsplash.com/photo-1615874959474-d609969a20ed?w=1200&q=80" }),

            ("Compact Double", "compact-double",
                "Smart, efficient room for short city stays.",
                "Everything you need and nothing you don't. A double bed, a compact desk, a powerful shower and excellent blackout curtains. Popular with business travellers on a two-night stay.",
                2, 0, "1 double bed", 165m, 24, 5,
                new[] { "Free Wi-Fi", "Smart TV", "Air conditioning", "Rain shower", "Blackout curtains", "USB charging" },
                new[] { "https://images.unsplash.com/photo-1522771739844-6a9f6d5f14af?w=1200&q=80",
                        "https://images.unsplash.com/photo-1560185007-cde436f6a4d0?w=1200&q=80" })
        };

        var roomCounters = new Dictionary<string, int>();

        foreach (var d in defs)
        {
            var rt = new RoomType
            {
                Name = d.Name, Slug = d.Slug, ShortDescription = d.Short, Description = d.Desc,
                MaxAdults = d.Adults, MaxChildren = d.Children, BedConfiguration = d.Beds,
                BaseRate = d.Rate, SizeSqm = d.Size, SortOrder = d.Sort, IsActive = true
            };

            for (var i = 0; i < d.Photos.Length; i++)
                rt.Photos.Add(new RoomPhoto { Url = d.Photos[i], IsPrimary = i == 0, SortOrder = i, Caption = d.Name });

            foreach (var a in d.Amenities)
                if (amenityMap.TryGetValue(a, out var aid))
                    rt.RoomTypeAmenities.Add(new RoomTypeAmenity { AmenityId = aid });

            db.RoomTypes.Add(rt);
            await db.SaveChangesAsync();

            // Physical rooms: 6 per type on floors 2-4.
            var perType = 6;
            for (var i = 0; i < perType; i++)
            {
                var floor = 2 + (i / 3);
                var number = $"{floor}{rt.Id:00}{i % 3 + 1}";
                db.Rooms.Add(new Room
                {
                    RoomNumber = number,
                    RoomTypeId = rt.Id,
                    Floor = floor,
                    Status = RoomStatus.Clean,
                    IsActive = true
                });
            }

            // A seasonal high-season rate so the override path is exercised with real data.
            var year = DateTime.UtcNow.Year;
            db.SeasonalRates.Add(new SeasonalRate
            {
                RoomTypeId = rt.Id,
                Name = "Peak season",
                StartDate = new DateOnly(year, 12, 20),
                EndDate = new DateOnly(year + 1, 1, 5),
                NightlyRate = Math.Round(d.Rate * 1.35m, 2),
                IsActive = true
            });
        }

        await db.SaveChangesAsync();
    }

    private static async Task SeedUsersAsync(UserManager<AppUser> users, ILogger log)
    {
        var accounts = new (string UserName, string Email, string Password, string FullName, string Role, string Phone)[]
        {
            ("admin", "admin@rrs.local", "Admin@12345", "System Administrator", Roles.Administrator, "+65 6000 1201"),
            ("manager", "manager@rrs.local", "Manager@12345", "Priya Raman", Roles.Manager, "+65 6000 1202"),
            ("frontdesk", "frontdesk@rrs.local", "FrontDesk@12345", "Daniel Okafor", Roles.FrontDesk, "+65 6000 1203"),
            ("agent", "agent@rrs.local", "Agent@12345", "Mei Lin Tan", Roles.ReservationAgent, "+65 6000 1204"),
            ("guest", "guest@rrs.local", "Guest@12345", "Alex Morgan", Roles.Guest, "+65 8123 4567")
        };

        foreach (var a in accounts)
        {
            var existing = await users.FindByNameAsync(a.UserName);
            if (existing is not null) continue;

            var user = new AppUser
            {
                UserName = a.UserName,
                Email = a.Email,
                EmailConfirmed = true,
                PhoneNumber = a.Phone,
                PhoneNumberConfirmed = true,
                FullName = a.FullName,
                IsActive = true,
                IsStaff = a.Role != Roles.Guest,
                CreatedUtc = DateTime.UtcNow
            };

            var result = await users.CreateAsync(user, a.Password);
            if (!result.Succeeded)
            {
                log.LogWarning("Could not create user {User}: {Errors}", a.UserName,
                    string.Join("; ", result.Errors.Select(e => e.Description)));
                continue;
            }

            await users.AddToRoleAsync(user, a.Role);
        }
    }

    private static async Task SeedDemoReservationsAsync(AppDbContext db, bool seedDemoData, ILogger log)
    {
        if (!seedDemoData) return;
        if (await db.Reservations.AnyAsync()) return;

        var guestUser = await db.Users.FirstOrDefaultAsync(u => u.UserName == "guest");
        Guest? guest = null;
        if (guestUser is not null)
        {
            guest = await db.Guests.FirstOrDefaultAsync(g => g.UserId == guestUser.Id);
            if (guest is null)
            {
                guest = new Guest
                {
                    UserId = guestUser.Id,
                    FirstName = "Alex",
                    LastName = "Morgan",
                    Email = guestUser.Email!,
                    Phone = guestUser.PhoneNumber ?? "+65 8123 4567",
                    Country = "Singapore",
                    CreatedUtc = DateTime.UtcNow
                };
                db.Guests.Add(guest);
                await db.SaveChangesAsync();
            }
        }

        var roomTypes = await db.RoomTypes.OrderBy(r => r.SortOrder).ToListAsync();
        if (roomTypes.Count == 0) return;

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var settings = await db.Settings.ToDictionaryAsync(s => s.Key, s => s.Value);
        decimal Rate(string k, decimal d) => settings.TryGetValue(k, out var v) && decimal.TryParse(v, out var n) ? n : d;

        var taxRate = Rate(Services.SettingKeys.TaxRate, 10m);
        var svcRate = Rate(Services.SettingKeys.ServiceChargeRate, 5m);
        var depositRate = Rate(Services.SettingKeys.DepositRate, 30m);

        var plans = new (int TypeIdx, int InOffset, int Nights, ReservationStatus Status, PaymentStatus Pay,
            BookingSource Source, string First, string Last, string Email, string Phone)[]
        {
            (0, 0, 2, ReservationStatus.Confirmed, PaymentStatus.Paid, BookingSource.Web, "Alex", "Morgan", "guest@rrs.local", "+65 8123 4567"),
            (1, 1, 3, ReservationStatus.Confirmed, PaymentStatus.DepositPaid, BookingSource.Web, "Hannah", "Weber", "hannah.weber@example.com", "+49 170 555 0101"),
            (2, 2, 4, ReservationStatus.Confirmed, PaymentStatus.Paid, BookingSource.Agent, "Ravi", "Menon", "ravi.menon@example.com", "+91 98200 55512"),
            (0, -1, 2, ReservationStatus.CheckedIn, PaymentStatus.Paid, BookingSource.WalkIn, "Sofia", "Almeida", "sofia.almeida@example.com", "+351 912 555 404"),
            (4, -3, 2, ReservationStatus.CheckedOut, PaymentStatus.Paid, BookingSource.Web, "Kenji", "Sato", "kenji.sato@example.com", "+81 90 5555 2020"),
            (3, 5, 2, ReservationStatus.Confirmed, PaymentStatus.Unpaid, BookingSource.Web, "Claire", "Dubois", "claire.dubois@example.com", "+33 6 55 55 01 02"),
            (1, 8, 2, ReservationStatus.Cancelled, PaymentStatus.Refunded, BookingSource.Web, "Tom", "Bennett", "tom.bennett@example.com", "+44 7700 900123"),
            (0, 12, 3, ReservationStatus.Confirmed, PaymentStatus.Paid, BookingSource.Mobile, "Aisha", "Rahman", "aisha.rahman@example.com", "+60 12 555 7788")
        };

        var seq = 0;
        foreach (var p in plans)
        {
            var rt = roomTypes[Math.Min(p.TypeIdx, roomTypes.Count - 1)];
            var checkIn = today.AddDays(p.InOffset);
            var checkOut = checkIn.AddDays(p.Nights);
            var subtotal = Math.Round(rt.BaseRate * p.Nights, 2);
            var tax = Math.Round(subtotal * taxRate / 100m, 2);
            var svc = Math.Round(subtotal * svcRate / 100m, 2);
            var total = Math.Round(subtotal + tax + svc, 2);

            var r = new Reservation
            {
                ConfirmationNumber = $"RRS-{checkIn:yyMMdd}-{100000 + seq++:D6}",
                GuestId = p.Email == "guest@rrs.local" ? guest?.Id : null,
                GuestFirstName = p.First,
                GuestLastName = p.Last,
                GuestEmail = p.Email,
                GuestPhone = p.Phone,
                RoomTypeId = rt.Id,
                CheckInDate = checkIn,
                CheckOutDate = checkOut,
                Adults = Math.Min(2, rt.MaxAdults),
                Children = 0,
                BookingSource = p.Source,
                Status = p.Status,
                PaymentStatus = p.Pay,
                NightlyRateSnapshot = rt.BaseRate,
                TaxRateSnapshot = taxRate,
                ServiceChargeRateSnapshot = svcRate,
                DepositRateSnapshot = depositRate,
                CancellationPolicySnapshot = settings.TryGetValue(Services.SettingKeys.CancellationPolicyText, out var pol) ? pol : "",
                CancellationCutoffHoursSnapshot = 48,
                RoomSubtotal = subtotal,
                TaxAmount = tax,
                ServiceChargeAmount = svc,
                TotalAmount = total,
                AmountPaid = p.Pay switch
                {
                    PaymentStatus.Paid => total,
                    PaymentStatus.DepositPaid => Math.Round(total * depositRate / 100m, 2),
                    PaymentStatus.Refunded => total,
                    _ => 0m
                },
                Currency = "USD",
                Nights = p.Nights,
                CreatedUtc = DateTime.UtcNow.AddDays(-Math.Abs(p.InOffset) - 3),
                ConfirmedUtc = p.Status != ReservationStatus.Held ? DateTime.UtcNow.AddDays(-Math.Abs(p.InOffset) - 2) : null
            };

            for (var n = checkIn; n < checkOut; n = n.AddDays(1))
                r.RateSnapshots.Add(new ReservationRateSnapshot { Night = n, NightlyRate = rt.BaseRate, RateSource = "Base rate" });

            if (p.Status == ReservationStatus.Cancelled)
            {
                r.CancelledUtc = DateTime.UtcNow.AddDays(-1);
                r.CancellationReason = "Change of travel plans.";
                r.CancellationFee = 0;
                r.RefundedAmount = total;
            }

            db.Reservations.Add(r);
            await db.SaveChangesAsync();

            // Allocate inventory for every active reservation so availability is truthful.
            if (r.Status is ReservationStatus.Confirmed or ReservationStatus.CheckedIn or ReservationStatus.CheckedOut)
            {
                for (var n = checkIn; n < checkOut; n = n.AddDays(1))
                {
                    var inv = await db.RoomNightInventories.FirstOrDefaultAsync(i => i.RoomTypeId == rt.Id && i.Night == n);
                    if (inv is null)
                    {
                        var cap = await db.Rooms.CountAsync(x => x.RoomTypeId == rt.Id && x.IsActive);
                        inv = new RoomNightInventory { RoomTypeId = rt.Id, Night = n, Capacity = cap, Allocated = 0 };
                        db.RoomNightInventories.Add(inv);
                    }
                    if (inv.Allocated < inv.Capacity) inv.Allocated++;
                }
            }

            if (r.AmountPaid > 0)
            {
                db.Payments.Add(new Payment
                {
                    ReservationId = r.Id,
                    PaymentReference = $"PAY-{r.CreatedUtc:yyMMddHHmmss}-{1000 + seq:0000}",
                    Kind = p.Pay == PaymentStatus.DepositPaid ? PaymentKind.Deposit : PaymentKind.Full,
                    Method = p.Source == BookingSource.WalkIn ? PaymentMethod.CashAtProperty : PaymentMethod.CreditCard,
                    Status = PaymentStatus.Paid,
                    Amount = r.AmountPaid,
                    Currency = "USD",
                    GatewayName = p.Source == BookingSource.WalkIn ? null : "Sandbox",
                    GatewayReference = p.Source == BookingSource.WalkIn ? null : $"SBX-{r.CreatedUtc:yyyyMMddHHmmss}-{1000 + seq}",
                    CardBrand = p.Source == BookingSource.WalkIn ? null : "Visa",
                    CardLast4 = p.Source == BookingSource.WalkIn ? null : "4242",
                    CreatedUtc = r.CreatedUtc.AddMinutes(4),
                    CompletedUtc = r.CreatedUtc.AddMinutes(4),
                    IsSandbox = p.Source != BookingSource.WalkIn
                });
            }

            if (p.Status == ReservationStatus.Cancelled)
            {
                db.Refunds.Add(new Refund
                {
                    ReservationId = r.Id,
                    RefundReference = $"RF-{DateTime.UtcNow:yyMMdd}-{200000 + seq:000000}",
                    Amount = total,
                    FeeWithheld = 0,
                    Status = RefundStatus.Processed,
                    Reason = "Change of travel plans.",
                    CreatedUtc = DateTime.UtcNow.AddDays(-1),
                    ProcessedUtc = DateTime.UtcNow.AddHours(-20)
                });
            }

            // Assign a physical room for stays that are in-house or arriving.
            if (p.Status is ReservationStatus.CheckedIn or ReservationStatus.CheckedOut or ReservationStatus.Confirmed)
            {
                var room = await db.Rooms.Where(x => x.RoomTypeId == rt.Id && x.IsActive)
                    .OrderBy(x => x.RoomNumber).FirstOrDefaultAsync();
                if (room is not null)
                {
                    r.AssignedRoomId = room.Id;
                    if (p.Status == ReservationStatus.CheckedIn) room.Status = RoomStatus.Occupied;
                    if (p.Status == ReservationStatus.CheckedOut) room.Status = RoomStatus.Dirty;
                }
            }

            await db.SaveChangesAsync();
        }

        log.LogInformation("Seeded {Count} demo reservations", plans.Length);
    }
}
