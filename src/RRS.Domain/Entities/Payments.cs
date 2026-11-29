namespace RRS.Domain.Entities;

public class Payment
{
    public int Id { get; set; }
    public int ReservationId { get; set; }
    public Reservation Reservation { get; set; } = null!;

    public string PaymentReference { get; set; } = string.Empty;
    public PaymentKind Kind { get; set; }
    public PaymentMethod Method { get; set; }
    public PaymentStatus Status { get; set; } = PaymentStatus.Pending;

    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";

    // Gateway metadata only — card numbers and CVV are never persisted.
    public string? GatewayName { get; set; }
    public string? GatewayReference { get; set; }
    public string? GatewayToken { get; set; }
    public string? CardBrand { get; set; }
    public string? CardLast4 { get; set; }

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedUtc { get; set; }
    public string? FailureReason { get; set; }
    public string? RecordedByUserId { get; set; }
    public bool IsSandbox { get; set; }
    public string? Notes { get; set; }

    public ICollection<PaymentTransaction> Transactions { get; set; } = new List<PaymentTransaction>();
    public ICollection<Refund> Refunds { get; set; } = new List<Refund>();
}

public class PaymentTransaction
{
    public long Id { get; set; }
    public int PaymentId { get; set; }
    public Payment Payment { get; set; } = null!;
    public string GatewayReference { get; set; } = string.Empty;
    public PaymentTransactionStatus Status { get; set; }
    public decimal Amount { get; set; }
    public string? RawStatus { get; set; }
    public string? Message { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

public class PaymentCallback
{
    public long Id { get; set; }
    public string EventId { get; set; } = string.Empty;
    public string GatewayReference { get; set; } = string.Empty;
    public string Payload { get; set; } = string.Empty;
    public string? Signature { get; set; }
    public bool SignatureValid { get; set; }
    public bool Processed { get; set; }
    public DateTime ReceivedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ProcessedUtc { get; set; }
    public string? Result { get; set; }
}

public class IdempotencyKey
{
    public long Id { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Scope { get; set; } = string.Empty;
    public string? ResponseJson { get; set; }
    public int? StatusCode { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresUtc { get; set; }
}

public class Refund
{
    public int Id { get; set; }
    public int ReservationId { get; set; }
    public Reservation Reservation { get; set; } = null!;
    public int? PaymentId { get; set; }
    public Payment? Payment { get; set; }

    public string RefundReference { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public decimal FeeWithheld { get; set; }
    public RefundStatus Status { get; set; } = RefundStatus.Pending;
    public string Reason { get; set; } = string.Empty;
    public string? GatewayReference { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ProcessedUtc { get; set; }
    public string? ProcessedByUserId { get; set; }
    public string? Notes { get; set; }
}

public class NotificationTemplate
{
    public int Id { get; set; }
    public NotificationEvent Event { get; set; }
    public NotificationChannel Channel { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string BodyHtml { get; set; } = string.Empty;
    public string BodyText { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
}

public class NotificationLog
{
    public long Id { get; set; }
    public NotificationEvent Event { get; set; }
    public NotificationChannel Channel { get; set; }
    public string Recipient { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public NotificationStatus Status { get; set; } = NotificationStatus.Queued;
    public int Attempts { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? NextAttemptUtc { get; set; }
    public DateTime? SentUtc { get; set; }
    public string? LastError { get; set; }
    public int? ReservationId { get; set; }
    public string? AttachmentPath { get; set; }
    public bool IsException => Status == NotificationStatus.Abandoned;
}

public class AuditLog
{
    public long Id { get; set; }
    public string? UserId { get; set; }
    public string UserName { get; set; } = string.Empty;
    public string UserRole { get; set; } = string.Empty;
    public AuditAction Action { get; set; }
    public string Entity { get; set; } = string.Empty;
    public string? EntityId { get; set; }
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
    public string? SourceIp { get; set; }
    public string? OldValues { get; set; }
    public string? NewValues { get; set; }
    public string? Reason { get; set; }
    public string? CorrelationId { get; set; }
}

public class Setting
{
    public int Id { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Group { get; set; } = "General";
    public string DataType { get; set; } = "string";
    public bool IsEditable { get; set; } = true;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public string? UpdatedByUserId { get; set; }

    /// <summary>Human-readable label derived from the key (e.g. "HoldMinutes" -> "Hold minutes").</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public string Label
    {
        get
        {
            if (string.IsNullOrEmpty(Key)) return string.Empty;
            var sb = new System.Text.StringBuilder();
            for (var i = 0; i < Key.Length; i++)
            {
                var c = Key[i];
                if (i > 0 && char.IsUpper(c) && !char.IsUpper(Key[i - 1])) sb.Append(' ');
                sb.Append(i == 0 ? char.ToUpperInvariant(c) : c);
            }
            return sb.ToString();
        }
    }
}

public class BackgroundJobRun
{
    public long Id { get; set; }
    public string JobName { get; set; } = string.Empty;
    public DateTime StartedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedUtc { get; set; }
    public bool Success { get; set; }
    public string? Message { get; set; }
    public int ItemsProcessed { get; set; }
}

public class ReconciliationRun
{
    public long Id { get; set; }
    public DateOnly BusinessDate { get; set; }
    public DateTime RunUtc { get; set; } = DateTime.UtcNow;
    public decimal GatewayTotal { get; set; }
    public decimal SystemTotal { get; set; }
    public decimal Variance { get; set; }
    public int TransactionCount { get; set; }
    public int MismatchCount { get; set; }
    public string? Notes { get; set; }
    public string? RunByUserId { get; set; }
}
