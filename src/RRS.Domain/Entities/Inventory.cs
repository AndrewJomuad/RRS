namespace RRS.Domain.Entities;

public class RoomType
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string ShortDescription { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int MaxAdults { get; set; }
    public int MaxChildren { get; set; }
    public string BedConfiguration { get; set; } = string.Empty;
    public decimal BaseRate { get; set; }
    public int SizeSqm { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    public ICollection<Room> Rooms { get; set; } = new List<Room>();
    public ICollection<RoomPhoto> Photos { get; set; } = new List<RoomPhoto>();
    public ICollection<RoomTypeAmenity> RoomTypeAmenities { get; set; } = new List<RoomTypeAmenity>();
    public ICollection<SeasonalRate> SeasonalRates { get; set; } = new List<SeasonalRate>();
    public ICollection<BlackoutDate> BlackoutDates { get; set; } = new List<BlackoutDate>();
    public ICollection<Reservation> Reservations { get; set; } = new List<Reservation>();

    public int TotalCapacity => MaxAdults + MaxChildren;
}

public class Room
{
    public int Id { get; set; }
    public string RoomNumber { get; set; } = string.Empty;
    public int RoomTypeId { get; set; }
    public RoomType RoomType { get; set; } = null!;
    public int Floor { get; set; }
    public RoomStatus Status { get; set; } = RoomStatus.Clean;
    public bool IsActive { get; set; } = true;
    public string? Notes { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    public ICollection<Reservation> Reservations { get; set; } = new List<Reservation>();
    public ICollection<RoomStatusHistory> StatusHistory { get; set; } = new List<RoomStatusHistory>();
}

public class Amenity
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Icon { get; set; } = "bi-check2";
    public string? Category { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<RoomTypeAmenity> RoomTypeAmenities { get; set; } = new List<RoomTypeAmenity>();
}

public class RoomTypeAmenity
{
    public int RoomTypeId { get; set; }
    public RoomType RoomType { get; set; } = null!;
    public int AmenityId { get; set; }
    public Amenity Amenity { get; set; } = null!;
}

public class RoomPhoto
{
    public int Id { get; set; }
    public int RoomTypeId { get; set; }
    public RoomType RoomType { get; set; } = null!;
    public string Url { get; set; } = string.Empty;
    public string? Caption { get; set; }
    public bool IsPrimary { get; set; }
    public int SortOrder { get; set; }
}

public class SeasonalRate
{
    public int Id { get; set; }
    public int RoomTypeId { get; set; }
    public RoomType RoomType { get; set; } = null!;
    public string Name { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public decimal NightlyRate { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
}

public class BlackoutDate
{
    public int Id { get; set; }
    public int? RoomTypeId { get; set; }
    public RoomType? RoomType { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public string Reason { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}

public class RoomStatusHistory
{
    public long Id { get; set; }
    public int RoomId { get; set; }
    public Room Room { get; set; } = null!;
    public RoomStatus FromStatus { get; set; }
    public RoomStatus ToStatus { get; set; }
    public string? ChangedByUserId { get; set; }
    public string? Reason { get; set; }
    public DateTime ChangedUtc { get; set; } = DateTime.UtcNow;
}
