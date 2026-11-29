using B2BShop.Api.Models;

namespace B2BShop.Api.Tests;

public class CartLineTests
{
    [Fact]
    public void ConfigurationKey_IsSortedAndIndependentOfInputOrder()
    {
        Assert.Equal("2,11,13", CartLine.ConfigurationKeyFor([13, 2, 11]));
        Assert.Equal(CartLine.ConfigurationKeyFor([11, 2]), CartLine.ConfigurationKeyFor([2, 11]));
        Assert.Equal("", CartLine.ConfigurationKeyFor([]));
    }

    [Fact]
    public void Configure_ReplacesChoicesAndKey()
    {
        var line = new CartLine(Guid.NewGuid(), 1, 2, [2, 11], DateTimeOffset.UnixEpoch);

        line.Configure([3, 11, 12]);

        Assert.Equal("3,11,12", line.ConfigurationKey);
        Assert.Equal([3, 11, 12], line.Choices.Select(c => c.OptionChoiceId).Order());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void Quantity_MustBeBetweenOneAndNinetyNine(int quantity)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new CartLine(Guid.NewGuid(), 1, quantity, [], DateTimeOffset.UnixEpoch));
    }
}
