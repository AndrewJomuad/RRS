
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;
using RRS.Infrastructure.Services;
using RRS.Web.Models;
using RRS.Web.Services;

namespace RRS.Web.Controllers;

public class BookingController : Controller
{
    private readonly AppDbContext _db;
    private readonly ISettingsService _settings;
    private readonly IAvailabilityService _availability;
    private readonly IPricingService _pricing;
    private readonly IHoldService _holds;
    private readonly IReservationService _reservations;
    private readonly IPaymentService _payments;
    private readonly INotificationService _notifications;
    private readonly IExportService _export;
    private readonly CurrentUserService _current;
    private readonly UserManager<AppUser> _users;
    private readonly ILogger<BookingController> _log;

    public BookingController(
        AppDbContext db,
        ISettingsService settings,
        IAvailabilityService availability,
        IPricingService pricing,
        IHoldService holds,
        IReservationService reservations,
        IPaymentService payments,
        INotificationService notifications,
        IExportService export,
        CurrentUserService current,
        UserManager<AppUser> users,
        ILogger<BookingController> log)
    {
        _db = db;
        _settings = settings;
        _availability = availability;
        _pricing = pricing;
        _holds = holds;
        _reservations = reservations;
        _payments = payments;
        _notifications = notifications;
        _export = export;
        _current = current;
        _users = users;
        _log = log;
    }

    // Compatibility route for reservation links using roomTypeId.
    [HttpGet("/Booking/Start")]
    public async Task<IActionResult> StartById(
        int roomTypeId,
        DateOnly checkIn,
        DateOnly checkOut,
        int adults = 2,
        int children = 0,
        CancellationToken ct = default)
    {
        var roomType = await _db.RoomTypes
            .AsNoTracking()
            .FirstOrDefaultAsync(
                r => r.Id == roomTypeId && r.IsActive, ct);

        if (roomType is null)
            return NotFound("Room type not found or inactive.");

        var url =
            $"/book/{Uri.EscapeDataString(roomType.Slug)}" +
            $"?checkIn={checkIn:yyyy-MM-dd}" +
            $"&checkOut={checkOut:yyyy-MM-dd}" +
            $"&adults={adults}" +
            $"&children={children}";

        return Redirect(url);
    }

    /// <summary>
    /// Step 1: Create a 10-minute inventory hold.
    /// </summary>
    [HttpGet("/book/{slug}")]
    public async Task<IActionResult> Start(
        string slug,
        DateOnly checkIn,
        DateOnly checkOut,
        int adults = 2,
        int children = 0,
        CancellationToken ct = default)
    {
        var settings = await _settings.GetAsync(ct);

        var roomType = await _db.RoomTypes
            .AsNoTracking()
            .Include(r => r.Photos)
            .Include(r => r.SeasonalRates)
            .FirstOrDefaultAsync(r => r.Slug == slug && r.IsActive, ct);

        if (roomType is null)
            return NotFound();

        if (checkIn == default)
            checkIn = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1));

        if (checkOut == default)
            checkOut = checkIn.AddDays(2);

        if (checkOut <= checkIn)
        {
            TempData["Error"] = "Check-out must be after check-in.";
            return RedirectToAction("Details", "Rooms",
                new { slug, checkIn, checkOut, adults, children });
        }

        if (adults > roomType.MaxAdults || children > roomType.MaxChildren)
        {
            TempData["Error"] =
                $"{roomType.Name} accommodates up to {roomType.MaxAdults} adults and {roomType.MaxChildren} children.";

            return RedirectToAction("Details", "Rooms",
                new { slug, checkIn, checkOut, adults, children });
        }

        var hold = await _holds.CreateAsync(
            roomType.Id, checkIn, checkOut, HttpContext.Session.Id, ct);

        if (!hold.Success || hold.Data is null)
        {
            TempData["Error"] =
                hold.Error ?? "Those dates are no longer available.";

            return RedirectToAction("Search", "Rooms",
                new { checkIn, checkOut, adults, children });
        }

        var quote = _pricing.Quote(
            roomType,
            roomType.SeasonalRates,
            checkIn,
            checkOut,
            settings.TaxRate,
            settings.ServiceChargeRate,
            settings.DepositRate);

        var vm = new CheckoutViewModel
        {
            Settings = settings,
            RoomType = roomType,
            Form = new SearchFormModel
            {
                CheckIn = checkIn,
                CheckOut = checkOut,
                Adults = adults,
                Children = children
            },
            Quote = quote,
            HoldToken = hold.Data.HoldToken,
            HoldExpiresUtc = hold.Data.ExpiresUtc,
            IsSignedIn = _current.IsAuthenticated,
            Guest = new GuestDetailsInput()
        };

        if (_current.IsAuthenticated)
        {
            var user = await _current.GetUserAsync();

            var guest = user is null
                ? null
                : await _db.Guests.FirstOrDefaultAsync(
                    g => g.UserId == user.Id, ct);

            if (user is not null)
            {
                var parts = (user.FullName ?? "").Split(' ', 2);

                vm.Guest.FirstName =
                    guest?.FirstName ?? parts.ElementAtOrDefault(0) ?? "";

                vm.Guest.LastName =
                    guest?.LastName ?? parts.ElementAtOrDefault(1) ?? "";

                vm.Guest.Email = user.Email ?? "";
                vm.Guest.Phone = guest?.Phone ?? user.PhoneNumber ?? "";
                vm.Guest.Country = guest?.Country;
            }
        }

        return View("Checkout", vm);
    }

    /// <summary>
    /// Step 2: Validate guest details and create the reservation.
    /// </summary>
    [HttpPost("/book/{slug}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Start(
        string slug,
        CheckoutViewModel input,
        CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);

        var roomType = await _db.RoomTypes
            .AsNoTracking()
            .Include(r => r.Photos)
            .Include(r => r.SeasonalRates)
            .FirstOrDefaultAsync(r => r.Slug == slug && r.IsActive, ct);

        if (roomType is null)
            return NotFound();

        var hold = await _holds.GetLiveAsync(input.HoldToken, ct);

        if (hold is null)
        {
            TempData["Error"] =
                "Your 10-minute hold has expired. Please search again to see current availability.";

            return RedirectToAction("Search", "Rooms", new
            {
                checkIn = input.Form.CheckIn,
                checkOut = input.Form.CheckOut,
                adults = input.Form.Adults,
                children = input.Form.Children
            });
        }

        var quote = _pricing.Quote(
            roomType,
            roomType.SeasonalRates,
            hold.CheckInDate,
            hold.CheckOutDate,
            settings.TaxRate,
            settings.ServiceChargeRate,
            settings.DepositRate);

        if (!ModelState.IsValid)
        {
            foreach (var kv in ModelState.Where(k => k.Value!.Errors.Count > 0))
            {
                _log.LogWarning(
                    "Checkout validation: {Key} -> {Errors}",
                    kv.Key,
                    string.Join("; ", kv.Value!.Errors.Select(e => e.ErrorMessage)));
            }

            input.Settings = settings;
            input.RoomType = roomType;
            input.Quote = quote;
            input.HoldExpiresUtc = hold.ExpiresUtc;
            input.IsSignedIn = _current.IsAuthenticated;
            input.Error = "Please correct the highlighted fields.";

            return View("Checkout", input);
        }

        // Optional account creation at checkout.
        string? guestUserId = _current.UserId;

        if (!_current.IsAuthenticated &&
            input.Guest.CreateAccount &&
            !string.IsNullOrWhiteSpace(input.Guest.Password))
        {
            var existing = await _users.FindByEmailAsync(input.Guest.Email);

            if (existing is null)
            {
                var user = new AppUser
                {
                    UserName = input.Guest.Email,
                    Email = input.Guest.Email,
                    EmailConfirmed = true,
                    PhoneNumber = input.Guest.Phone,
                    FullName = $"{input.Guest.FirstName} {input.Guest.LastName}".Trim(),
                    IsActive = true,
                    IsStaff = false,
                    CreatedUtc = DateTime.UtcNow
                };

                var created = await _users.CreateAsync(
                    user, input.Guest.Password);

                if (created.Succeeded)
                {
                    await _users.AddToRoleAsync(user, Roles.Guest);

                    _db.Guests.Add(new Guest
                    {
                        UserId = user.Id,
                        FirstName = input.Guest.FirstName,
                        LastName = input.Guest.LastName,
                        Email = input.Guest.Email,
                        Phone = input.Guest.Phone,
                        Country = input.Guest.Country,
                        CreatedUtc = DateTime.UtcNow
                    });

                    await _db.SaveChangesAsync(ct);
                    guestUserId = user.Id;
                }
            }
        }

        var request = new CreateReservationRequest
        {
            RoomTypeId = roomType.Id,
            CheckIn = hold.CheckInDate,
            CheckOut = hold.CheckOutDate,
            Adults = input.Form.Adults,
            Children = input.Form.Children,
            FirstName = input.Guest.FirstName,
            LastName = input.Guest.LastName,
            Email = input.Guest.Email,
            Phone = input.Guest.Phone,
            Country = input.Guest.Country,
            SpecialRequests = input.Guest.SpecialRequests,
            Source = BookingSource.Web,
            GuestUserId = guestUserId,
            CreatedByUserId = _current.UserId,
            HoldToken = input.HoldToken,
            IdempotencyKey = $"web-{input.HoldToken}"
        };

        var result = await _reservations.CreateAsync(request, ct);

        if (!result.Success || result.Data is null)
        {
            input.Settings = settings;
            input.RoomType = roomType;
            input.Quote = quote;
            input.HoldExpiresUtc = hold.ExpiresUtc;
            input.IsSignedIn = _current.IsAuthenticated;
            input.Error = result.Error;

            return View("Checkout", input);
        }

        var reservation = result.Data;

        // Pay at property.
        if (input.PaymentKind == PaymentKind.AtProperty)
        {
            var confirmed = await _reservations.ConfirmAsync(
                reservation.Id, _current.UserId, ct);

            if (!confirmed.Success)
            {
                input.Error = confirmed.Error;
                return View("Checkout", input);
            }

            reservation = confirmed.Data!;
            reservation.PaymentStatus = PaymentStatus.Unpaid;

            await _db.SaveChangesAsync(ct);

            await _notifications.QueueAsync(
                NotificationEvent.BookingConfirmation,
                reservation,
                ct: ct);

            TempData["Success"] =
                "Your reservation is confirmed. You can pay on arrival.";

            return RedirectToAction(nameof(Confirmation),
                new { confirmation = reservation.ConfirmationNumber });
        }

        // Online payment.
        var kind = input.PaymentKind == PaymentKind.Deposit
            ? PaymentKind.Deposit
            : PaymentKind.Full;

        var payment = await _payments.StartOnlinePaymentAsync(
            reservation.Id,
            kind,
            input.PaymentMethod,
            Url.Action(nameof(Confirmation), "Booking",
                new { confirmation = reservation.ConfirmationNumber })!,
            ct);

        if (!payment.Success || payment.Data is null)
        {
            TempData["Error"] =
                payment.Error ?? "We could not start the payment.";

            return RedirectToAction(nameof(Confirmation),
                new { confirmation = reservation.ConfirmationNumber });
        }

        return RedirectToAction("SandboxCheckout", "Payment", new
        {
            reference = payment.Data.GatewayReference,
            paymentId = payment.Data.Id,
            returnUrl = Url.Action(nameof(Confirmation), "Booking",
                new { confirmation = reservation.ConfirmationNumber })
        });
    }

    /// <summary>Booking confirmation.</summary>
    [HttpGet("/booking/{confirmation}")]
    public async Task<IActionResult> Confirmation(
        string confirmation,
        CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);

        var reservation = await _reservations.GetByConfirmationAsync(
            confirmation, ct);

        if (reservation is null)
            return NotFound();

        if (!_current.IsStaff && reservation.GuestId.HasValue)
        {
            var guest = await _db.Guests
                .AsNoTracking()
                .FirstOrDefaultAsync(g => g.Id == reservation.GuestId, ct);

            if (guest is not null &&
                guest.UserId != _current.UserId &&
                !_current.IsAuthenticated)
            {
                // Anonymous access is allowed with the confirmation number.
            }
        }

        return View(new ConfirmationViewModel
        {
            Settings = settings,
            Reservation = reservation,
            JustCreated = TempData["Success"] is not null,
            IsSandboxPayment = reservation.Payments.Any(p => p.IsSandbox)
        });
    }

    /// <summary>PDF receipt download.</summary>
    [HttpGet("/booking/{confirmation}/receipt")]
    public async Task<IActionResult> Receipt(
        string confirmation,
        CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);

        var reservation = await _reservations.GetByConfirmationAsync(
            confirmation, ct);

        if (reservation is null)
            return NotFound();

        var pdf = _export.ReceiptPdf(reservation, settings);

        return File(
            pdf,
            "application/pdf",
            $"receipt-{reservation.ConfirmationNumber}.pdf");
    }

    /// <summary>Printable confirmation.</summary>
    [HttpGet("/booking/{confirmation}/print")]
    public async Task<IActionResult> Print(
        string confirmation,
        CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);

        var reservation = await _reservations.GetByConfirmationAsync(
            confirmation, ct);

        if (reservation is null)
            return NotFound();

        return View(new ConfirmationViewModel
        {
            Settings = settings,
            Reservation = reservation,
            JustCreated = false,
            IsSandboxPayment = reservation.Payments.Any(p => p.IsSandbox)
        });
    }

    /// <summary>Release a hold the guest abandoned.</summary>
    [HttpPost("/book/release")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Release(
        string token,
        CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(token))
            await _holds.ReleaseAsync(token, ct);

        return Json(new { released = true });
    }
}
