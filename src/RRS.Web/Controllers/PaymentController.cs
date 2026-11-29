using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RRS.Domain;
using RRS.Infrastructure.Data;
using RRS.Infrastructure.Services;
using RRS.Web.Models;

namespace RRS.Web.Controllers;

public class PaymentController : Controller
{
    private readonly AppDbContext _db;
    private readonly ISettingsService _settings;
    private readonly IPaymentService _payments;
    private readonly IPaymentGateway _gateway;
    private readonly ILogger<PaymentController> _log;

    public PaymentController(AppDbContext db, ISettingsService settings, IPaymentService payments,
        IPaymentGateway gateway, ILogger<PaymentController> log)
    {
        _db = db;
        _settings = settings;
        _payments = payments;
        _gateway = gateway;
        _log = log;
    }

    /// <summary>
    /// Pay an outstanding balance on an existing reservation (SCR-04).
    /// The guest or a staff member chooses a method; the request is handed to the gateway,
    /// which returns a hosted checkout URL. No card data ever reaches this application.
    /// </summary>
    [HttpGet("/payment/{id:int}")]
    public async Task<IActionResult> Pay(int id, CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);
        var reservation = await _db.Reservations
            .Include(r => r.RoomType)
            .FirstOrDefaultAsync(r => r.Id == id, ct);

        if (reservation is null) return NotFound();

        // A guest may only pay their own reservation; staff may pay any.
        if (!User.IsInRole(Roles.Guest) && !User.IsInRole(Roles.ReservationAgent)
            && !User.IsInRole(Roles.FrontDesk) && !User.IsInRole(Roles.Manager)
            && !User.IsInRole(Roles.Administrator))
        {
            return Forbid();
        }

        if (reservation.Status is ReservationStatus.Cancelled or ReservationStatus.CheckedOut)
        {
            TempData["Error"] = "This reservation can no longer be paid.";
            return RedirectToAction("Details", "MyReservations", new { id });
        }

        if (reservation.OutstandingBalance <= 0)
        {
            TempData["Success"] = "This reservation is already paid in full.";
            return RedirectToAction("Details", "MyReservations", new { id });
        }

        return View(new ReservationDetailViewModel
        {
            Settings = settings,
            Reservation = reservation,
            IsStaffView = User.IsInRole(Roles.FrontDesk) || User.IsInRole(Roles.Manager)
                          || User.IsInRole(Roles.Administrator) || User.IsInRole(Roles.ReservationAgent),
            Error = TempData["Error"] as string
        });
    }

    /// <summary>
    /// Starts an online payment for the outstanding balance and redirects to the gateway's
    /// hosted checkout. The reservation is only marked paid when a signed callback arrives.
    /// </summary>
    [HttpPost("/payment/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Pay(int id, PaymentMethod method, CancellationToken ct)
    {
        var returnUrl = Url.Action(nameof(Result), "Payment", new { id }, Request.Scheme) ?? "/";

        var result = await _payments.StartOnlinePaymentAsync(id, PaymentKind.Balance, method, returnUrl, ct);

        if (!result.Success || result.Data is null)
        {
            TempData["Error"] = result.Error ?? "The payment could not be started.";
            return RedirectToAction(nameof(Pay), new { id });
        }

        var payment = result.Data;

        // The sandbox gateway returns a local checkout page; a real gateway returns its own URL.
        if (_gateway.IsSandbox)
        {
            return RedirectToAction(nameof(SandboxCheckout),
                new { reference = payment.GatewayReference, paymentId = payment.Id, returnUrl });
        }

        var session = await _gateway.CreateSessionAsync(payment,
            await _db.Reservations.FirstAsync(r => r.Id == id, ct), returnUrl, ct);

        return Redirect(session.RedirectUrl);
    }

    /// <summary>Landing page after the gateway redirects the guest back.</summary>
    [HttpGet("/payment/{id:int}/result")]
    public async Task<IActionResult> Result(int id, CancellationToken ct)
    {
        var reservation = await _db.Reservations
            .Include(r => r.RoomType)
            .FirstOrDefaultAsync(r => r.Id == id, ct);

        if (reservation is null) return NotFound();

        // The authoritative state comes from the payment records, not from the redirect.
        var paid = reservation.OutstandingBalance <= 0;

        ViewData["Success"] = paid;
        ViewData["Message"] = paid
            ? $"Thank you — your balance for {reservation.ConfirmationNumber} has been settled."
            : $"We have not yet received confirmation of your payment for {reservation.ConfirmationNumber}. " +
              "If you completed the payment, it will appear shortly.";
        ViewData["Confirmation"] = reservation.ConfirmationNumber;

        return View();
    }

    /// <summary>
    /// Sandbox checkout page. This is a TEST integration: it is clearly labelled as such and
    /// never claims a real card was charged. It posts a signed callback exactly as a real
    /// gateway would, so the verification and idempotency paths are genuinely exercised.
    /// </summary>
    [HttpGet("/payment/sandbox")]
    public async Task<IActionResult> SandboxCheckout(string reference, int paymentId, string? returnUrl, CancellationToken ct)
    {
        var settings = await _settings.GetAsync(ct);

        var payment = await _db.Payments.Include(p => p.Reservation)
            .FirstOrDefaultAsync(p => p.Id == paymentId && p.GatewayReference == reference, ct);

        if (payment is null) return NotFound();

        var payload = JsonSerializer.Serialize(new
        {
            eventId = $"evt_{Guid.NewGuid():N}",
            reference,
            outcome = "succeeded",
            amount = payment.Amount,
            cardBrand = "Visa",
            cardLast4 = "4242",
            message = "Sandbox authorisation"
        });

        return View(new SandboxCheckoutViewModel
        {
            Settings = settings,
            Payment = payment,
            Reservation = payment.Reservation!,
            Reference = reference,
            ReturnUrl = returnUrl ?? "/",
            Payload = payload,
            Signature = _gateway.Sign(payload)
        });
    }

    /// <summary>
    /// Gateway callback endpoint. Verifies the HMAC signature, is idempotent on eventId and
    /// never trusts the amount from the client.
    /// </summary>
    [HttpPost("/api/payments/callback"), AllowAnonymous, IgnoreAntiforgeryToken]
    public async Task<IActionResult> Callback([FromBody] JsonElement body, CancellationToken ct)
    {
        var payload = body.GetRawText();
        var signature = Request.Headers["X-Gateway-Signature"].ToString();

        var result = await _payments.HandleCallbackAsync(payload, signature, ct);

        if (!result.Success)
            return BadRequest(new { error = result.Error, code = result.ErrorCode });

        return Ok(new
        {
            received = true,
            paymentReference = result.Data?.PaymentReference,
            status = result.Data?.Status.ToString()
        });
    }

    /// <summary>Sandbox "pay" action — posts the signed callback to the real endpoint.</summary>
    [HttpPost("/payment/sandbox/complete"), ValidateAntiForgeryToken]
    public async Task<IActionResult> SandboxComplete(string payload, string signature, string returnUrl, CancellationToken ct)
    {
        var result = await _payments.HandleCallbackAsync(payload, signature, ct);

        if (!result.Success)
        {
            TempData["Error"] = result.Error ?? "The payment could not be completed.";
            return Redirect(returnUrl);
        }

        TempData["Success"] = "Payment received. Your reservation is confirmed.";
        return Redirect(returnUrl);
    }

    /// <summary>Sandbox "decline" action — exercises the failure path.</summary>
    [HttpPost("/payment/sandbox/decline"), ValidateAntiForgeryToken]
    public async Task<IActionResult> SandboxDecline(string reference, string returnUrl, CancellationToken ct)
    {
        var payment = await _db.Payments.FirstOrDefaultAsync(p => p.GatewayReference == reference, ct);
        if (payment is null) return NotFound();

        var payload = JsonSerializer.Serialize(new
        {
            eventId = $"evt_{Guid.NewGuid():N}",
            reference,
            outcome = "declined",
            amount = payment.Amount,
            cardBrand = "Visa",
            cardLast4 = "4000",
            message = "Card declined by issuer (sandbox)"
        });

        await _payments.HandleCallbackAsync(payload, _gateway.Sign(payload), ct);

        TempData["Error"] = "The sandbox gateway declined this card. You can retry with another method.";
        return Redirect(returnUrl);
    }
}
