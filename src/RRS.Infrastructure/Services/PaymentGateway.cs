using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;

namespace RRS.Infrastructure.Services;

public sealed record GatewaySession(string GatewayReference, string RedirectUrl, bool IsSandbox);

public sealed record GatewayCallbackResult(bool SignatureValid, string EventId, string GatewayReference,
    string Outcome, decimal Amount, string? CardBrand, string? CardLast4, string? Message);

public interface IPaymentGateway
{
    string Name { get; }
    bool IsSandbox { get; }
    Task<GatewaySession> CreateSessionAsync(Payment payment, Reservation reservation, string returnUrl, CancellationToken ct = default);
    GatewayCallbackResult ParseCallback(string payload, string? signature);
    string Sign(string payload);
}

/// <summary>
/// Sandbox gateway. It is explicitly labelled as a test integration everywhere it appears:
/// it never contacts a real acquirer and never claims a real card was charged.
/// The signature scheme mirrors a real provider (HMAC-SHA256 over the raw payload) so the
/// callback verification and idempotency paths are exercised for real.
/// </summary>
public class SandboxPaymentGateway : IPaymentGateway
{
    private readonly string _secret;
    private readonly ILogger<SandboxPaymentGateway> _log;

    public SandboxPaymentGateway(string secret, ILogger<SandboxPaymentGateway> log)
    {
        _secret = secret;
        _log = log;
    }

    public string Name => "Sandbox";
    public bool IsSandbox => true;

    public Task<GatewaySession> CreateSessionAsync(Payment payment, Reservation reservation, string returnUrl, CancellationToken ct = default)
    {
        var reference = $"SBX-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(1000, 9999)}";
        var url = $"/Payment/SandboxCheckout?reference={Uri.EscapeDataString(reference)}&paymentId={payment.Id}&returnUrl={Uri.EscapeDataString(returnUrl)}";
        _log.LogInformation("Sandbox payment session {Reference} created for payment {PaymentId}", reference, payment.Id);
        return Task.FromResult(new GatewaySession(reference, url, true));
    }

    public string Sign(string payload)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(_secret));
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
    }

    public GatewayCallbackResult ParseCallback(string payload, string? signature)
    {
        var expected = Sign(payload);
        var valid = !string.IsNullOrEmpty(signature)
                    && CryptographicOperations.FixedTimeEquals(
                        Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(signature.ToLowerInvariant()));

        try
        {
            using var doc = JsonDocument.Parse(payload);
            var root = doc.RootElement;
            string Get(string n) => root.TryGetProperty(n, out var v) ? v.GetString() ?? "" : "";
            decimal GetDec(string n) => root.TryGetProperty(n, out var v) && v.TryGetDecimal(out var d) ? d : 0m;

            return new GatewayCallbackResult(
                valid,
                Get("eventId"),
                Get("reference"),
                Get("outcome"),
                GetDec("amount"),
                Get("cardBrand"),
                Get("cardLast4"),
                Get("message"));
        }
        catch (JsonException)
        {
            return new GatewayCallbackResult(false, "", "", "invalid", 0, null, null, "Malformed payload");
        }
    }
}
