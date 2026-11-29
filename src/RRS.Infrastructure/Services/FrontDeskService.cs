using Microsoft.EntityFrameworkCore;
using RRS.Domain;
using RRS.Domain.Entities;
using RRS.Infrastructure.Data;

namespace RRS.Infrastructure.Services;

public interface IFrontDeskService
{
    Task<ServiceResult<Reservation>> AssignRoomAsync(int reservationId, int roomId, string? userId, string? reason, CancellationToken ct = default);
    Task<ServiceResult<Reservation>> CheckInAsync(int reservationId, int roomId, string idType, string idNumber,
        bool idVerified, string? userId, string? notes, CancellationToken ct = default);
    Task<ServiceResult<Reservation>> CheckOutAsync(int reservationId, bool overrideBalance, string? overrideReason,
        string? userId, CancellationToken ct = default);
    Task<ServiceResult<Room>> SetRoomStatusAsync(int roomId, RoomStatus status, string? userId, string? reason, CancellationToken ct = default);
    Task<IReadOnlyList<Room>> AvailableRoomsForAsync(int roomTypeId, DateOnly checkIn, DateOnly checkOut, CancellationToken ct = default);
}

public class FrontDeskService : IFrontDeskService
{
    private readonly AppDbContext _db;
    private readonly IAuditService _audit;
    private readonly IAvailabilityService _availability;
    private readonly ILogger<FrontDeskService> _log;

    public FrontDeskService(AppDbContext db, IAuditService audit, IAvailabilityService availability, ILogger<FrontDeskService> log)
    {
        _db = db;
        _audit = audit;
        _availability = availability;
        _log = log;
    }

    public async Task<IReadOnlyList<Room>> AvailableRoomsForAsync(int roomTypeId, DateOnly checkIn, DateOnly checkOut, CancellationToken ct = default)
    {
        var busyRoomIds = await _db.Reservations.AsNoTracking()
            .Where(r => r.AssignedRoomId != null
                        && (r.Status == ReservationStatus.Confirmed || r.Status == ReservationStatus.CheckedIn)
                        && r.CheckInDate < checkOut && r.CheckOutDate > checkIn)
            .Select(r => r.AssignedRoomId!.Value)
            .Distinct()
            .ToListAsync(ct);

        return await _db.Rooms.AsNoTracking()
            .Where(r => r.RoomTypeId == roomTypeId && r.IsActive
                        && r.Status != RoomStatus.OutOfService
                        && !busyRoomIds.Contains(r.Id))
            .OrderBy(r => r.RoomNumber)
            .ToListAsync(ct);
    }

    public async Task<ServiceResult<Reservation>> AssignRoomAsync(int reservationId, int roomId, string? userId, string? reason, CancellationToken ct = default)
    {
        var r = await _db.Reservations.FirstOrDefaultAsync(x => x.Id == reservationId, ct);
        if (r is null) return ServiceResult<Reservation>.Fail("Reservation not found.", "NOT_FOUND");

        var room = await _db.Rooms.FirstOrDefaultAsync(x => x.Id == roomId, ct);
        if (room is null) return ServiceResult<Reservation>.Fail("Room not found.", "NOT_FOUND");
        if (room.RoomTypeId != r.RoomTypeId)
            return ServiceResult<Reservation>.Fail($"Room {room.RoomNumber} is not a {r.RoomType?.Name ?? "matching"} room.", "TYPE_MISMATCH");
        if (room.Status == RoomStatus.OutOfService)
            return ServiceResult<Reservation>.Fail($"Room {room.RoomNumber} is out of service.", "OUT_OF_SERVICE");

        // A room cannot carry two overlapping active reservations.
        var clash = await _db.Reservations.AnyAsync(x => x.Id != r.Id
            && x.AssignedRoomId == roomId
            && (x.Status == ReservationStatus.Confirmed || x.Status == ReservationStatus.CheckedIn)
            && x.CheckInDate < r.CheckOutDate && x.CheckOutDate > r.CheckInDate, ct);
        if (clash)
            return ServiceResult<Reservation>.Fail($"Room {room.RoomNumber} is already allocated for those nights.", "ROOM_BUSY");

        var previous = r.AssignedRoomId;
        r.AssignedRoomId = roomId;

        await _db.RoomAssignments
            .Where(a => a.ReservationId == r.Id && a.ReleasedUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.ReleasedUtc, DateTime.UtcNow), ct);

        _db.RoomAssignments.Add(new RoomAssignment
        {
            ReservationId = r.Id,
            RoomId = roomId,
            AssignedUtc = DateTime.UtcNow,
            AssignedByUserId = userId,
            Reason = reason
        });

        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(AuditAction.Update, "Reservation", r.Id.ToString(),
            new { AssignedRoomId = previous }, new { AssignedRoomId = roomId, Room = room.RoomNumber }, reason, ct: ct);

        return ServiceResult<Reservation>.Ok(r);
    }

    public async Task<ServiceResult<Reservation>> CheckInAsync(int reservationId, int roomId, string idType, string idNumber,
        bool idVerified, string? userId, string? notes, CancellationToken ct = default)
    {
        var r = await _db.Reservations.Include(x => x.RoomType).FirstOrDefaultAsync(x => x.Id == reservationId, ct);
        if (r is null) return ServiceResult<Reservation>.Fail("Reservation not found.", "NOT_FOUND");

        if (r.Status == ReservationStatus.CheckedIn)
            return ServiceResult<Reservation>.Fail("This guest is already checked in.", "ALREADY_CHECKED_IN");
        if (r.Status is ReservationStatus.Cancelled or ReservationStatus.NoShow or ReservationStatus.CheckedOut)
            return ServiceResult<Reservation>.Fail($"A {r.Status} reservation cannot be checked in.", "INVALID_STATE");
        if (!idVerified)
            return ServiceResult<Reservation>.Fail("Guest identification must be verified before check-in.", "ID_REQUIRED");
        if (string.IsNullOrWhiteSpace(idType) || string.IsNullOrWhiteSpace(idNumber))
            return ServiceResult<Reservation>.Fail("Identification type and number are required.", "ID_REQUIRED");

        var room = await _db.Rooms.FirstOrDefaultAsync(x => x.Id == roomId, ct);
        if (room is null) return ServiceResult<Reservation>.Fail("Room not found.", "NOT_FOUND");
        if (room.RoomTypeId != r.RoomTypeId)
            return ServiceResult<Reservation>.Fail("The selected room does not match the reserved room type.", "TYPE_MISMATCH");
        if (room.Status == RoomStatus.Occupied)
            return ServiceResult<Reservation>.Fail($"Room {room.RoomNumber} is currently occupied.", "ROOM_OCCUPIED");
        if (room.Status == RoomStatus.OutOfService)
            return ServiceResult<Reservation>.Fail($"Room {room.RoomNumber} is out of service.", "OUT_OF_SERVICE");
        if (room.Status == RoomStatus.Dirty)
            return ServiceResult<Reservation>.Fail($"Room {room.RoomNumber} is not clean yet. Mark it clean before check-in.", "ROOM_DIRTY");

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            var oldRoomStatus = room.Status;
            r.Status = ReservationStatus.CheckedIn;
            r.CheckedInUtc = DateTime.UtcNow;
            r.CheckedInByUserId = userId;
            r.AssignedRoomId = roomId;
            r.IdVerifiedByUserId = userId;
            r.IdDocumentType = idType;
            r.IdDocumentNumber = idNumber;

            room.Status = RoomStatus.Occupied;

            _db.RoomStatusHistories.Add(new RoomStatusHistory
            {
                RoomId = roomId,
                FromStatus = oldRoomStatus,
                ToStatus = RoomStatus.Occupied,
                ChangedByUserId = userId,
                Reason = $"Check-in {r.ConfirmationNumber}",
                ChangedUtc = DateTime.UtcNow
            });

            _db.CheckInRecords.Add(new CheckInRecord
            {
                ReservationId = r.Id,
                RoomId = roomId,
                IdDocumentType = idType,
                IdDocumentNumber = idNumber,
                IdVerified = true,
                VerifiedByUserId = userId,
                CheckedInUtc = DateTime.UtcNow,
                Notes = notes
            });

            _db.RoomAssignments.Add(new RoomAssignment
            {
                ReservationId = r.Id,
                RoomId = roomId,
                AssignedUtc = DateTime.UtcNow,
                AssignedByUserId = userId,
                Reason = "Check-in"
            });

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            await _audit.LogAsync(AuditAction.CheckIn, "Reservation", r.Id.ToString(),
                new { Status = "Confirmed" }, new { Status = "CheckedIn", Room = room.RoomNumber }, ct: ct);

            return ServiceResult<Reservation>.Ok(r);
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(ct);
            _log.LogError(ex, "Check-in failed for reservation {Id}", reservationId);
            return ServiceResult<Reservation>.Fail("Check-in could not be completed.", "SERVER_ERROR");
        }
    }

    public async Task<ServiceResult<Reservation>> CheckOutAsync(int reservationId, bool overrideBalance, string? overrideReason,
        string? userId, CancellationToken ct = default)
    {
        var r = await _db.Reservations.FirstOrDefaultAsync(x => x.Id == reservationId, ct);
        if (r is null) return ServiceResult<Reservation>.Fail("Reservation not found.", "NOT_FOUND");
        if (r.Status != ReservationStatus.CheckedIn)
            return ServiceResult<Reservation>.Fail("Only a checked-in guest can be checked out.", "INVALID_STATE");

        var balance = r.OutstandingBalance;
        if (balance > 0.01m && !overrideBalance)
            return ServiceResult<Reservation>.Fail(
                $"Outstanding balance of {balance:N2} must be settled, or a manager override recorded.", "BALANCE_DUE");
        if (balance > 0.01m && string.IsNullOrWhiteSpace(overrideReason))
            return ServiceResult<Reservation>.Fail("An override reason is required to check out with a balance.", "REASON_REQUIRED");

        var room = r.AssignedRoomId.HasValue
            ? await _db.Rooms.FirstOrDefaultAsync(x => x.Id == r.AssignedRoomId.Value, ct)
            : null;

        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            r.Status = ReservationStatus.CheckedOut;
            r.CheckedOutUtc = DateTime.UtcNow;
            r.CheckedOutByUserId = userId;
            if (balance > 0.01m) r.OverrideReason = overrideReason;

            if (room is not null)
            {
                var old = room.Status;
                room.Status = RoomStatus.Dirty;
                _db.RoomStatusHistories.Add(new RoomStatusHistory
                {
                    RoomId = room.Id,
                    FromStatus = old,
                    ToStatus = RoomStatus.Dirty,
                    ChangedByUserId = userId,
                    Reason = $"Check-out {r.ConfirmationNumber}",
                    ChangedUtc = DateTime.UtcNow
                });

                _db.CheckOutRecords.Add(new CheckOutRecord
                {
                    ReservationId = r.Id,
                    RoomId = room.Id,
                    OutstandingAtCheckout = balance,
                    OverrideApplied = balance > 0.01m,
                    OverrideReason = overrideReason,
                    ApprovedByUserId = userId,
                    CheckedOutUtc = DateTime.UtcNow,
                    ProcessedByUserId = userId
                });
            }

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            await _audit.LogAsync(AuditAction.CheckOut, "Reservation", r.Id.ToString(),
                new { Status = "CheckedIn" },
                new { Status = "CheckedOut", Balance = balance, Override = balance > 0.01m },
                overrideReason, ct: ct);

            return ServiceResult<Reservation>.Ok(r);
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync(ct);
            _log.LogError(ex, "Check-out failed for reservation {Id}", reservationId);
            return ServiceResult<Reservation>.Fail("Check-out could not be completed.", "SERVER_ERROR");
        }
    }

    public async Task<ServiceResult<Room>> SetRoomStatusAsync(int roomId, RoomStatus status, string? userId, string? reason, CancellationToken ct = default)
    {
        var room = await _db.Rooms.FirstOrDefaultAsync(x => x.Id == roomId, ct);
        if (room is null) return ServiceResult<Room>.Fail("Room not found.", "NOT_FOUND");

        if (room.Status == status) return ServiceResult<Room>.Ok(room);

        // Occupied rooms are driven by check-in/check-out, not by manual status edits.
        if (room.Status == RoomStatus.Occupied && status != RoomStatus.Occupied)
        {
            var hasGuest = await _db.Reservations.AnyAsync(r => r.AssignedRoomId == roomId
                && r.Status == ReservationStatus.CheckedIn, ct);
            if (hasGuest)
                return ServiceResult<Room>.Fail("This room has a checked-in guest. Check the guest out first.", "ROOM_OCCUPIED");
        }

        var old = room.Status;
        room.Status = status;

        _db.RoomStatusHistories.Add(new RoomStatusHistory
        {
            RoomId = roomId,
            FromStatus = old,
            ToStatus = status,
            ChangedByUserId = userId,
            Reason = reason,
            ChangedUtc = DateTime.UtcNow
        });

        await _db.SaveChangesAsync(ct);

        await _audit.LogAsync(AuditAction.Update, "Room", roomId.ToString(),
            new { Status = old.ToString() }, new { Status = status.ToString() }, reason, ct: ct);

        return ServiceResult<Room>.Ok(room);
    }
}
