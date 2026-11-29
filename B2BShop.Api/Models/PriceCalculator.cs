namespace B2BShop.Api.Models;

public record CartTotals(
    long SubtotalInCents,
    long DeliveryFeeInCents,
    long TotalInCents,
    long MinimumOrderInCents,
    long AmountToMinimumInCents)
{
    public bool MeetsMinimumOrder => AmountToMinimumInCents == 0;
}

/// <summary>
/// The only place where prices are calculated. Money is integer cents; sums are long.
/// </summary>
public static class PriceCalculator
{
    /// <summary>Base price plus all choice deltas. Never below 0, even with large negative deltas.</summary>
    public static long UnitPrice(int basePriceInCents, IEnumerable<int> choiceDeltasInCents)
    {
        ArgumentNullException.ThrowIfNull(choiceDeltasInCents);
        var unitPrice = basePriceInCents + choiceDeltasInCents.Sum(delta => (long)delta);
        return Math.Max(0, unitPrice);
    }

    public static long LineTotal(long unitPriceInCents, int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(unitPriceInCents);
        ArgumentOutOfRangeException.ThrowIfNegative(quantity);
        return checked(unitPriceInCents * quantity);
    }

    /// <summary>
    /// Subtotal of the line totals, plus the delivery fee for a non-empty cart.
    /// The minimum order applies to the subtotal (without the fee).
    /// </summary>
    public static CartTotals Totals(IEnumerable<long> lineTotalsInCents, int minimumOrderInCents, int deliveryFeeInCents)
    {
        ArgumentNullException.ThrowIfNull(lineTotalsInCents);
        ArgumentOutOfRangeException.ThrowIfNegative(minimumOrderInCents);
        ArgumentOutOfRangeException.ThrowIfNegative(deliveryFeeInCents);

        var lines = lineTotalsInCents.ToList();
        var subtotal = lines.Aggregate(0L, (sum, line) => checked(sum + line));
        long deliveryFee = lines.Count == 0 ? 0 : deliveryFeeInCents;
        var amountToMinimum = Math.Max(0, minimumOrderInCents - subtotal);

        return new CartTotals(subtotal, deliveryFee, subtotal + deliveryFee, minimumOrderInCents, amountToMinimum);
    }
}
