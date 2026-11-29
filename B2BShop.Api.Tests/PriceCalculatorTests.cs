using B2BShop.Api.Models;

namespace B2BShop.Api.Tests;

public class PriceCalculatorTests
{
    [Theory]
    [InlineData(950, new int[0], 950)]
    [InlineData(950, new[] { 300, 150 }, 1400)]
    [InlineData(950, new[] { 0, 0 }, 950)]
    [InlineData(950, new[] { -100, 150 }, 1000)]
    [InlineData(950, new[] { -950 }, 0)]
    [InlineData(950, new[] { -2000 }, 0)]
    [InlineData(0, new[] { -50 }, 0)]
    public void UnitPrice_AddsDeltasAndNeverGoesBelowZero(int basePrice, int[] deltas, long expected)
    {
        Assert.Equal(expected, PriceCalculator.UnitPrice(basePrice, deltas));
    }

    [Fact]
    public void UnitPrice_DoesNotOverflowWithLargeValues()
    {
        Assert.Equal((long)int.MaxValue * 2, PriceCalculator.UnitPrice(int.MaxValue, [int.MaxValue]));
    }

    [Fact]
    public void LineTotal_UsesLongArithmetic()
    {
        var unitPrice = PriceCalculator.UnitPrice(int.MaxValue, []);

        Assert.Equal(99L * int.MaxValue, PriceCalculator.LineTotal(unitPrice, 99));
    }

    [Fact]
    public void Totals_AddDeliveryFeeToNonEmptyCart()
    {
        var totals = PriceCalculator.Totals([1900, 250], minimumOrderInCents: 1500, deliveryFeeInCents: 250);

        Assert.Equal(2150, totals.SubtotalInCents);
        Assert.Equal(250, totals.DeliveryFeeInCents);
        Assert.Equal(2400, totals.TotalInCents);
    }

    [Fact]
    public void Totals_EmptyCartHasNoDeliveryFee()
    {
        var totals = PriceCalculator.Totals([], minimumOrderInCents: 1500, deliveryFeeInCents: 250);

        Assert.Equal(0, totals.SubtotalInCents);
        Assert.Equal(0, totals.DeliveryFeeInCents);
        Assert.Equal(0, totals.TotalInCents);
        Assert.Equal(1500, totals.AmountToMinimumInCents);
        Assert.False(totals.MeetsMinimumOrder);
    }

    [Theory]
    [InlineData(1499, 1, false)]
    [InlineData(1500, 0, true)]
    [InlineData(1501, 0, true)]
    public void Totals_MinimumOrderAppliesToSubtotalWithoutFee(long subtotal, long amountToMinimum, bool meets)
    {
        var totals = PriceCalculator.Totals([subtotal], minimumOrderInCents: 1500, deliveryFeeInCents: 500);

        Assert.Equal(amountToMinimum, totals.AmountToMinimumInCents);
        Assert.Equal(meets, totals.MeetsMinimumOrder);
    }

    [Fact]
    public void Totals_WithoutMinimumOrderAlwaysMeetIt()
    {
        Assert.True(PriceCalculator.Totals([], 0, 0).MeetsMinimumOrder);
    }

    [Fact]
    public void RejectsNegativeInput()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PriceCalculator.LineTotal(-1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => PriceCalculator.LineTotal(1, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => PriceCalculator.Totals([], -1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => PriceCalculator.Totals([], 0, -1));
    }
}
