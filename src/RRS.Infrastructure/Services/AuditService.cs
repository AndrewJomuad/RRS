using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;

namespace RRS.Infrastructure.Services;

public interface IAuditService
{
    Task LogAsync(AuditAction action, string entity, string? entityId,
        object? oldValues = null, object? newValues = null,
        string? reason = null, string? userId = null, string? userName = null,
        string? userRole = null, CancellationToken ct = default);
}

public class AuditService : IAuditService
{
    private readonly AppDbContext _db;
    private readonly IHttpContextAccessor _http;

    public AuditService(AppDbContext db, IHttpContextAccessor http)
    {
        _db = db;
        _http = http;
    }

    public async Task LogAsync(AuditAction action, string entity, string? entityId,
        object? oldValues = null, object? newValues = null,
        string? reason = null, string? userId = null, string? userName = null,
        string? userRole = null, CancellationToken ct = default)
    {
        var ctx = _http.HttpContext;
        var user = ctx?.User;

        var log = new AuditLog
        {
            UserId = userId ?? user?.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,
            UserName = userName ?? user?.Identity?.Name ?? "system",
            UserRole = userRole ?? (user?.IsInRole(Roles.Administrator) == true ? Roles.Administrator
                : user?.IsInRole(Roles.Manager) == true ? Roles.Manager
                : user?.IsInRole(Roles.FrontDesk) == true ? Roles.FrontDesk
                : user?.IsInRole(Roles.ReservationAgent) == true ? Roles.ReservationAgent
                : user?.Identity?.IsAuthenticated == true ? Roles.Guest : "anonymous"),
            Action = action,
            Entity = entity,
            EntityId = entityId,
            TimestampUtc = DateTime.UtcNow,
            SourceIp = ctx?.Connection.RemoteIpAddress?.ToString(),
            OldValues = oldValues is null ? null : JsonSerializer.Serialize(oldValues),
            NewValues = newValues is null ? null : JsonSerializer.Serialize(newValues),
            Reason = reason,
            CorrelationId = ctx?.TraceIdentifier
        };

        _db.AuditLogs.Add(log);
        await _db.SaveChangesAsync(ct);
    }
}
