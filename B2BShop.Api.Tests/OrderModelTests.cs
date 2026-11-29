using B2BShop.Api.Models;

namespace B2BShop.Api.Tests;

public class OrderModelTests
{
    private static OrderLine Line(int basePrice, int quantity, params (int Id, string Name, int Delta)[] choices)
    {
        var group = TestData.Product().AddOptionGroup("Options", 0, 10);
        var optionChoices = choices.Select(c =>
        {
            var choice = group.AddChoice(c.Name, c.Delta);
            choice.Id = c.Id;
            return choice;
        }).ToList();
        return new OrderLine(1, "Margherita", basePrice, quantity, optionChoices);
    }

    private static Order Order(IReadOnlyCollection<OrderLine> lines, int deliveryFee = 250) =>
        new("user-1", 1, "Bella Pizza", TestData.Address(), "  Ring twice  ", lines, deliveryFee,
            "key-1", "hash-1", DateTimeOffset.UnixEpoch);

    [Fact]
    public void Line_SnapshotsUnitPriceLineTotalAndChoices()
    {
        var line = Line(950, 2, (3, "Large", 300), (11, "Cheese", 150));

        Assert.Equal(1400, line.UnitPriceInCents);
        Assert.Equal(2800, line.LineTotalInCents);
        Assert.Equal(["Large", "Cheese"], line.Choices.Select(c => c.Name));
        Assert.Equal([300, 150], line.Choices.Select(c => c.PriceDeltaInCents));
    }

    [Fact]
    public void Order_TotalsAreConsistentWithLines()
    {
        var order = Order([Line(950, 2, (3, "Large", 300)), Line(250, 3)]);

        Assert.Equal(2500 + 750, order.SubtotalInCents);
        Assert.Equal(250, order.DeliveryFeeInCents);
        Assert.Equal(3250 + 250, order.TotalInCents);
        Assert.Equal(order.SubtotalInCents, order.Lines.Sum(line => line.LineTotalInCents));
        Assert.Equal([1, 2], order.Lines.Select(line => line.Position));
        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Equal("Ring twice", order.Note);
    }

    [Fact]
    public void Order_RequiresLinesAndValidKey()
    {
        Assert.Throws<ArgumentException>(() => Order([]));
        Assert.ThrowsAny<ArgumentException>(() =>
            new Order("user-1", 1, "Bella Pizza", TestData.Address(), null, [Line(100, 1)], 0,
                new string('k', 101), "hash", DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void Order_RejectsTooLongNote()
    {
        Assert.Throws<ArgumentException>(() =>
            new Order("user-1", 1, "Bella Pizza", TestData.Address(), new string('n', 501), [Line(100, 1)], 0,
                "key", "hash", DateTimeOffset.UnixEpoch));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("a", true)]
    [InlineData("0f8fad5b-d9cb-469f-a165-70867728950e", true)]
    public void IdempotencyKey_Validation(string? key, bool valid)
    {
        Assert.Equal(valid, B2BShop.Api.Models.Order.IsValidIdempotencyKey(key));
    }
}
