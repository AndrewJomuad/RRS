using RRS.Domain.Entities;

namespace RRS.Infrastructure.Services;

public sealed record NightlyPrice(DateOnly Night, decimal Rate, string Source, int? SeasonalRateId);

public sealed record PriceQuote(
    IReadOnlyList<NightlyPrice> Nights,
    int NightCount,
    decimal RoomSubtotal,
    decimal TaxRate,
    decimal TaxAmount,
    decimal ServiceChargeRate,
    decimal ServiceChargeAmount,
    decimal Total,
    decimal DepositRate,
    decimal DepositAmount)
{
    public decimal AverageNightlyRate => NightCount == 0 ? 0m : Math.Round(RoomSubtotal / NightCount, 2);
}

public interface IPricingService
{
    PriceQuote Quote(
        RoomType roomType,
        IEnumerable<SeasonalRate> seasonalRates,
        DateOnly checkIn,
        DateOnly checkOut,
        decimal taxRate,
        decimal serviceChargeRate,
        decimal depositRate);
}

public class PricingService : IPricingService
{
    public PriceQuote Quote(
        RoomType roomType,
        IEnumerable<SeasonalRate> seasonalRates,
        DateOnly checkIn,
        DateOnly checkOut,
        decimal taxRate,
        decimal serviceChargeRate,
        decimal depositRate)
    {
        if (checkOut <= checkIn)
            throw new ArgumentException("Check-out must be after check-in.", nameof(checkOut));

        var rates = seasonalRates
            .Where(r => r.IsActive)
            .OrderBy(r => r.StartDate)
            .ToList();

        var nights = new List<NightlyPrice>();
        for (var night = checkIn; night < checkOut; night = night.AddDays(1))
        {
            // Seasonal rate overrides the base rate for the nights it covers (BR: seasonal overrides base).
            var seasonal = rates.FirstOrDefault(r => night >= r.StartDate && night <= r.EndDate);
            if (seasonal is not null)
                nights.Add(new NightlyPrice(night, seasonal.NightlyRate, seasonal.Name, seasonal.Id));
            else
                nights.Add(new NightlyPrice(night, roomType.BaseRate, "Base rate", null));
        }

        var subtotal = Math.Round(nights.Sum(n => n.Rate), 2, MidpointRounding.AwayFromZero);
        var tax = Math.Round(subtotal * taxRate / 100m, 2, MidpointRounding.AwayFromZero);
        var service = Math.Round(subtotal * serviceChargeRate / 100m, 2, MidpointRounding.AwayFromZero);
        var total = Math.Round(subtotal + tax + service, 2, MidpointRounding.AwayFromZero);
        var deposit = Math.Round(total * depositRate / 100m, 2, MidpointRounding.AwayFromZero);

        return new PriceQuote(nights, nights.Count, subtotal, taxRate, tax,
            serviceChargeRate, service, total, depositRate, deposit);
    }
}
