namespace RRS.Domain.Entities;

/// <summary>
/// Atomic per-night inventory counter for a room type. This is the mechanism that
/// makes double-booking impossible: allocation is a single conditional UPDATE
/// (Allocated = Allocated + 1 WHERE Allocated &lt; Capacity) inside a transaction,
/// so two concurrent requests for the last room cannot both succeed.
/// </summary>
public class RoomNightInventory
{
    public long Id { get; set; }
    public int RoomTypeId { get; set; }
    public RoomType RoomType { get; set; } = null!;
    public DateOnly Night { get; set; }
    public int Capacity { get; set; }
    public int Allocated { get; set; }
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;

    public int Remaining => Capacity - Allocated;
}
