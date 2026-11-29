using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;

namespace RRS.Infrastructure.Services;

public interface IPaymentService
{
    Task<ServiceResult<Payment>> StartOnlinePaymentAsync(int reservationId, PaymentKind kind, PaymentMethod method,
        string returnUrl, CancellationToken ct = default);
    Task<ServiceResult<Payment>> RecordAtPropertyPaymentAsync(int reservationId, PaymentMethod method, decimal amount,
        string? userId, string? notes, CancellationToken ct = default);
    Task<ServiceResult<Payment>> HandleCallbackAsync(string payload, string? signature, CancellationToken ct = default);
    Task<ServiceResult<Refund>> ProcessRefundAsync(int refundId, string? userId, CancellationToken ct = default);
    Task RecalculateReservationPaymentAsync(int reservationId, CancellationToken ct = default);
}

public class PaymentService : IPaymentService
{
    private readonly AppDbContext _db;
    private readonly IPaymentGateway _gateway;
    private readonly IAuditService _audit;
    private readonly INotificationService _notifications;
    private readonly ILogger<PaymentService> _log;

    public PaymentService(AppDbContext db, IPaymentGateway gateway, IAuditService audit,
        INotificationService notifications, ILogger<PaymentService> log)
    {
        _db = db;
        _gateway = gateway;
        _audit = audit;
        _notifications = notifications;
        _log = log;
    }

    public async Task<ServiceResult<Payment>> StartOnlinePaymentAsync(int reservationId, PaymentKind kind, PaymentMethod method,
        string returnUrl, CancellationToken ct = default)
    {
        var r = await _db.Reservations.Include(x => x.RoomType).FirstOrDefaultAsync(x => x.Id == reservationId, ct);
        if (r is null) return ServiceResult<Payment>.Fail("Reservation not found.", "NOT_FOUND");

        if (r.Status is ReservationStatus.Cancelled or ReservationStatus.CheckedOut)
            return ServiceResult<Payment>.Fail("This reservation can no longer be paid.", "INVALID_STATE");

        var amount = kind switch
        {
            PaymentKind.Deposit => Math.Round(r.TotalAmount * r.DepositRateSnapshot / 100m, 2),
            PaymentKind.Balance => r.OutstandingBalance,
            _ => r.OutstandingBalance
        };

        if (amount <= 0)
            return ServiceResult<Payment>.Fail("There is no outstanding balance to pay.", "NOTHING_DUE");

        // Prevent duplicate live payment attempts for the same reservation.
        var live = await _db.Payments.FirstOrDefaultAsync(p => p.ReservationId == r.Id
            && p.Status == PaymentStatus.Pending && p.Kind == kind, ct);
        if (live is not null)
            return ServiceResult<Payment>.Ok(live);

        var payment = new Payment
        {
            ReservationId = r.Id,
            PaymentReference = $"PAY-{DateTime.UtcNow:yyMMddHHmmss}-{Random.Shared.Next(1000, 9999)}",
            Kind = kind,
            Method = method,
            Status = PaymentStatus.Pending,
            Amount = amount,
            Currency = r.Currency,
            GatewayName = _gateway.Name,
            IsSandbox = _gateway.IsSandbox,
            CreatedUtc = DateTime.UtcNow
        };

        _db.Payments.Add(payment);
        await _db.SaveChangesAsync(ct);

        var session = await _gateway.CreateSessionAsync(payment, r, returnUrl, ct);
        payment.GatewayReference = session.GatewayReference;
        await _db.SaveChangesAsync(ct);

        return ServiceResult<Payment>.Ok(payment);
    }

    public async Task<ServiceResult<Payment>> RecordAtPropertyPaymentAsync(int reservationId, PaymentMethod method, decimal amount,
        string? userId, string? notes, CancellationToken ct = default)
    {
        var r = await _db.Reservations.FirstOrDefaultAsync(x => x.Id == reservationId, ct);
        if (r is null) return ServiceResult<Payment>.Fail("Reservation not found.", "NOT_FOUND");
        if (amount <= 0) return ServiceResult<Payment>.Fail("Amount must be greater than zero.", "INVALID_AMOUNT");
        if (amount > r.OutstandingBalance + 0.01m)
            return ServiceResult<Payment>.Fail($"Amount exceeds the outstanding balance of {r.OutstandingBalance:N2}.", "OVERPAYMENT");

        var payment = new Payment
        {
            ReservationId = r.Id,
            PaymentReference = $"PAY-{DateTime.UtcNow:yyMMddHHmmss}-{Random.Shared.Next(1000, 9999)}",
            Kind = PaymentKind.AtProperty,
            Method = method,
            Status = PaymentStatus.Paid,
            Amount = amount,
            Currency = r.Currency,
            CompletedUtc = DateTime.UtcNow,
            RecordedByUserId = userId,
            Notes = notes,
            IsSandbox = false
        };

        _db.Payments.Add(payment);
        await _db.SaveChangesAsync(ct);

        await RecalculateReservationPaymentAsync(r.Id, ct);

        await _audit.LogAsync(AuditAction.Create, "Payment", payment.Id.ToString(), null,
            new { payment.PaymentReference, payment.Amount, Method = method.ToString() }, ct: ct);

        return ServiceResult<Payment>.Ok(payment);
    }

    public async Task<ServiceResult<Payment>> HandleCallbackAsync(string payload, string? signature, CancellationToken ct = default)
    {
        var parsed = _gateway.ParseCallback(payload, signature);

        // Idempotency: a replayed callback must never double-apply.
        var already = await _db.PaymentCallbacks.FirstOrDefaultAsync(c => c.EventId == parsed.EventId, ct);
        if (already is not null)
        {
            _log.LogInformation("Duplicate callback {EventId} ignored", parsed.EventId);
            var priorPayment = await _db.Payments.FirstOrDefaultAsync(p => p.GatewayReference == parsed.GatewayReference, ct);
            return priorPayment is not null
                ? ServiceResult<Payment>.Ok(priorPayment)
                : ServiceResult<Payment>.Fail("Duplicate callback for unknown payment.", "DUPLICATE");
        }

        var callback = new PaymentCallback
        {
            EventId = string.IsNullOrEmpty(parsed.EventId) ? Guid.NewGuid().ToString("N") : parsed.EventId,
            GatewayReference = parsed.GatewayReference,
            Payload = payload,
            Signature = signature,
            SignatureValid = parsed.SignatureValid,
            ReceivedUtc = DateTime.UtcNow
        };
        _db.PaymentCallbacks.Add(callback);

        if (!parsed.SignatureValid)
        {
            callback.Processed = true;
            callback.ProcessedUtc = DateTime.UtcNow;
            callback.Result = "Rejected: invalid signature";
            await _db.SaveChangesAsync(ct);
            _log.LogWarning("Rejected payment callback with invalid signature for {Ref}", parsed.GatewayReference);
            return ServiceResult<Payment>.Fail("Invalid signature.", "INVALID_SIGNATURE");
        }

        var payment = await _db.Payments
            .Include(p => p.Reservation)
            .FirstOrDefaultAsync(p => p.GatewayReference == parsed.GatewayReference, ct);

        if (payment is null)
        {
            callback.Processed = true;
            callback.ProcessedUtc = DateTime.UtcNow;
            callback.Result = "Unknown payment reference";
            await _db.SaveChangesAsync(ct);
            return ServiceResult<Payment>.Fail("Unknown payment reference.", "NOT_FOUND");
        }

        if (payment.Status == PaymentStatus.Paid)
        {
            callback.Processed = true;
            callback.ProcessedUtc = DateTime.UtcNow;
            callback.Result = "Already paid (idempotent)";
            await _db.SaveChangesAsync(ct);
            return ServiceResult<Payment>.Ok(payment);
        }

        var succeeded = string.Equals(parsed.Outcome, "succeeded", StringComparison.OrdinalIgnoreCase);

        payment.CardBrand = parsed.CardBrand;
        payment.CardLast4 = parsed.CardLast4;
        payment.CompletedUtc = DateTime.UtcNow;

        _db.PaymentTransactions.Add(new PaymentTransaction
        {
            PaymentId = payment.Id,
            GatewayReference = parsed.GatewayReference,
            Status = succeeded ? PaymentTransactionStatus.Succeeded : PaymentTransactionStatus.Failed,
            Amount = parsed.Amount,
            RawStatus = parsed.Outcome,
            Message = parsed.Message,
            CreatedUtc = DateTime.UtcNow
        });

        if (succeeded)
        {
            payment.Status = PaymentStatus.Paid;
            payment.Amount = parsed.Amount > 0 ? parsed.Amount : payment.Amount;
        }
        else
        {
            payment.Status = PaymentStatus.Failed;
            payment.FailureReason = parsed.Message ?? "Payment declined by gateway.";
        }

        callback.Processed = true;
        callback.ProcessedUtc = DateTime.UtcNow;
        callback.Result = succeeded ? "Applied" : "Payment failed";

        await _db.SaveChangesAsync(ct);
        await RecalculateReservationPaymentAsync(payment.ReservationId, ct);

        if (succeeded)
        {
            await _audit.LogAsync(AuditAction.Update, "Payment", payment.Id.ToString(), null,
                new { Status = "Paid", payment.Amount }, ct: ct);
            await _notifications.QueueAsync(NotificationEvent.PaymentReceipt, payment.Reservation, ct: ct);
        }
        else
        {
            await _notifications.QueueAsync(NotificationEvent.PaymentFailure, payment.Reservation,
                payment.FailureReason, ct);
        }

        return ServiceResult<Payment>.Ok(payment);
    }

    public async Task RecalculateReservationPaymentAsync(int reservationId, CancellationToken ct = default)
    {
        var r = await _db.Reservations.FirstOrDefaultAsync(x => x.Id == reservationId, ct);
        if (r is null) return;

        var paid = await _db.Payments
            .Where(p => p.ReservationId == reservationId && p.Status == PaymentStatus.Paid)
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

        var refunded = await _db.Refunds
            .Where(x => x.ReservationId == reservationId && x.Status == RefundStatus.Processed)
            .SumAsync(x => (decimal?)x.Amount, ct) ?? 0m;

        r.AmountPaid = Math.Round(paid, 2);
        r.RefundedAmount = Math.Round(refunded, 2);

        var net = r.AmountPaid - r.RefundedAmount;

        if (r.Status == ReservationStatus.Cancelled)
        {
            r.PaymentStatus = refunded > 0
                ? (refunded >= r.AmountPaid ? PaymentStatus.Refunded : PaymentStatus.PartiallyRefunded)
                : r.AmountPaid > 0 ? PaymentStatus.RefundPending : PaymentStatus.Unpaid;
        }
        else if (net >= r.TotalAmount - 0.01m)
        {
            r.PaymentStatus = PaymentStatus.Paid;
            if (r.Status == ReservationStatus.Held || r.Status == ReservationStatus.PendingPayment)
            {
                r.Status = ReservationStatus.Confirmed;
                r.ConfirmedUtc ??= DateTime.UtcNow;
            }
        }
        else if (net > 0)
        {
            r.PaymentStatus = PaymentStatus.DepositPaid;
            if (r.Status == ReservationStatus.Held || r.Status == ReservationStatus.PendingPayment)
            {
                r.Status = ReservationStatus.Confirmed;
                r.ConfirmedUtc ??= DateTime.UtcNow;
            }
        }
        else
        {
            r.PaymentStatus = PaymentStatus.Unpaid;
        }

        await _db.SaveChangesAsync(ct);
    }

    public async Task<ServiceResult<Refund>> ProcessRefundAsync(int refundId, string? userId, CancellationToken ct = default)
    {
        var refund = await _db.Refunds.Include(x => x.Reservation).FirstOrDefaultAsync(x => x.Id == refundId, ct);
        if (refund is null) return ServiceResult<Refund>.Fail("Refund not found.", "NOT_FOUND");
        if (refund.Status == RefundStatus.Processed)
            return ServiceResult<Refund>.Fail("This refund has already been processed.", "ALREADY_PROCESSED");

        refund.Status = RefundStatus.Processed;
        refund.ProcessedUtc = DateTime.UtcNow;
        refund.ProcessedByUserId = userId;
        refund.GatewayReference = $"RFND-{DateTime.UtcNow:yyyyMMddHHmmss}";

        await _db.SaveChangesAsync(ct);
        await RecalculateReservationPaymentAsync(refund.ReservationId, ct);

        await _audit.LogAsync(AuditAction.Refund, "Refund", refund.Id.ToString(), null,
            new { refund.Amount, Status = "Processed" }, refund.Reason, ct: ct);

        await _notifications.QueueAsync(NotificationEvent.RefundStatusUpdate, refund.Reservation,
            $"A refund of {refund.Amount:N2} has been processed.", ct);

        return ServiceResult<Refund>.Ok(refund);
    }
}
