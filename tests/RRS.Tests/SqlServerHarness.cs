using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;
using RRS.Infrastructure.Services;

namespace RRS.Tests;

/// <summary>
/// Integration-test harness that runs against a REAL Microsoft SQL Server instance.
///
/// RRS supports SQL Server only, so the integration tests do not substitute another engine.
/// Point them at a server with the RRS_TEST_SQLSERVER environment variable, for example:
///
///   set RRS_TEST_SQLSERVER=Server=(localdb)\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true
///
/// When no server is reachable the tests are reported as skipped rather than failed, so the
/// unit-test suite still runs on a machine without SQL Server.
/// </summary>
public sealed class SqlServerHarness : IAsyncDisposable
{
    private readonly IMemoryCache _cache = new MemoryCache(new MemoryCacheOptions());
    private readonly string _databaseName;

    public AppDbContext Db { get; }
    public ISettingsService Settings { get; }
    public IAvailabilityService Availability { get; }
    public IPricingService Pricing { get; }
    public IReservationService Reservations { get; }
    public IHoldService Holds { get; }
    public IFrontDeskService FrontDesk { get; }
    public int RoomTypeId { get; private set; }
    public int RoomCount { get; }
    public string ConnectionString { get; }

    public SqlServerHarness(int roomCount = 1, decimal baseRate = 200m)
    {
        RoomCount = roomCount;
        _databaseName = "RrsTest_" + Guid.NewGuid().ToString("N")[..12];
        ConnectionString = SqlServerTestConfig.BuildConnectionString(_databaseName);

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(ConnectionString)
            .Options;

        Db = new AppDbContext(options);

        // Apply the real EF Core migration, so the test also proves the migration is valid
        // for SQL Server (constraints, indexes, decimal precision and all).
        Db.Database.Migrate();

        Settings = new SettingsService(Db, _cache);
        Pricing = new PricingService();
        Availability = new AvailabilityService(Db, Settings, Pricing);
        var audit = new AuditService(Db, new FakeHttpContextAccessor());
        var notifications = new NotificationService(Db, Settings, new NullEmailSender(), new NullSmsSender(),
            NullLogger<NotificationService>.Instance);
        Reservations = new ReservationService(Db, Availability, Pricing, Settings, audit, notifications,
            NullLogger<ReservationService>.Instance);
        Holds = new HoldService(Db, Availability, Settings, NullLogger<HoldService>.Instance);
        FrontDesk = new FrontDeskService(Db, audit, Availability, NullLogger<FrontDeskService>.Instance);

        Seed(baseRate);
    }

    private void Seed(decimal baseRate)
    {
        var rt = new RoomType
        {
            Name = "Test Room",
            Slug = "test-room-" + Guid.NewGuid().ToString("N")[..6],
            ShortDescription = "Test",
            Description = "Test room type",
            MaxAdults = 2,
            MaxChildren = 1,
            BedConfiguration = "1 king",
            BaseRate = baseRate,
            IsActive = true,
            SortOrder = 1
        };
        Db.RoomTypes.Add(rt);
        Db.SaveChanges();
        RoomTypeId = rt.Id;

        for (var i = 1; i <= RoomCount; i++)
        {
            Db.Rooms.Add(new Room
            {
                RoomNumber = $"T{i:00}-{Guid.NewGuid().ToString("N")[..4]}",
                Floor = 1,
                RoomTypeId = rt.Id,
                Status = RoomStatus.Clean,
                IsActive = true
            });
        }
        Db.SaveChanges();
    }

    public CreateReservationRequest Request(DateOnly checkIn, DateOnly checkOut, string? idem = null) => new()
    {
        RoomTypeId = RoomTypeId,
        CheckIn = checkIn,
        CheckOut = checkOut,
        Adults = 2,
        Children = 0,
        FirstName = "Ada",
        LastName = "Lovelace",
        Email = "ada@example.com",
        Phone = "+6512345678",
        Source = BookingSource.Web,
        IdempotencyKey = idem
    };

    /// <summary>A second, independent context over the same database — as a concurrent request would use.</summary>
    public AppDbContext NewContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(ConnectionString).Options);

    /// <summary>Builds a fully independent service stack over its own context, for concurrency tests.</summary>
    public (IReservationService Service, AppDbContext Db) NewServiceStack()
    {
        var db = NewContext();
        var cache = new MemoryCache(new MemoryCacheOptions());
        var settings = new SettingsService(db, cache);
        var pricing = new PricingService();
        var availability = new AvailabilityService(db, settings, pricing);
        var audit = new AuditService(db, new FakeHttpContextAccessor());
        var notifications = new NotificationService(db, settings, new NullEmailSender(), new NullSmsSender(),
            NullLogger<NotificationService>.Instance);
        var svc = new ReservationService(db, availability, pricing, settings, audit, notifications,
            NullLogger<ReservationService>.Instance);
        return (svc, db);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await Db.Database.EnsureDeletedAsync();
        }
        catch
        {
            // Best effort: a leftover test database is harmless.
        }
        await Db.DisposeAsync();
        _cache.Dispose();
    }
}

public static class SqlServerTestConfig
{
    public const string EnvVar = "RRS_TEST_SQLSERVER";

    public static string? ServerConnectionString =>
        Environment.GetEnvironmentVariable(EnvVar);

    public static string BuildConnectionString(string databaseName)
    {
        var baseCs = ServerConnectionString
            ?? "Server=(localdb)\\MSSQLLocalDB;Integrated Security=true;TrustServerCertificate=true";

        return baseCs.TrimEnd(';') + $";Database={databaseName};MultipleActiveResultSets=true";
    }

    /// <summary>True when a SQL Server instance answers a connection attempt.</summary>
    public static bool IsAvailable()
    {
        try
        {
            var cs = BuildConnectionString("master");
            using var conn = new Microsoft.Data.SqlClient.SqlConnection(cs);
            conn.Open();
            return true;
        }
        catch
        {
            return false;
        }
    }
}

/// <summary>
/// A [Fact] that is skipped (not failed) when no SQL Server instance is reachable.
/// </summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    public SqlServerFactAttribute()
    {
        if (!SqlServerTestConfig.IsAvailable())
        {
            Skip = $"No SQL Server reachable. Set {SqlServerTestConfig.EnvVar} to run the integration tests.";
        }
    }
}

internal sealed class FakeHttpContextAccessor : IHttpContextAccessor
{
    public HttpContext? HttpContext { get; set; }
}

internal sealed class NullEmailSender : IEmailSender
{
    public Task<bool> SendAsync(string to, string subject, string htmlBody, CancellationToken ct = default)
        => Task.FromResult(true);
}

internal sealed class NullSmsSender : ISmsSender
{
    public Task<bool> SendAsync(string to, string message, CancellationToken ct = default)
        => Task.FromResult(true);
}
