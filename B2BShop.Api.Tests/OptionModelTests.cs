using B2BShop.Api.Models;

namespace B2BShop.Api.Tests;

public class OptionModelTests
{
    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(0, 3)]
    [InlineData(2, 5)]
    public void Group_AcceptsValidLimits(int min, int max)
    {
        var group = TestData.Product().AddOptionGroup("Extras", min, max);

        Assert.Equal(min, group.MinSelections);
        Assert.Equal(max, group.MaxSelections);
    }

    [Theory]
    [InlineData(-1, 1)]
    [InlineData(0, 0)]
    [InlineData(2, 1)]
    public void Group_RejectsInvalidLimits(int min, int max)
    {
        var product = TestData.Product();

        Assert.ThrowsAny<ArgumentException>(() => product.AddOptionGroup("Extras", min, max));
        Assert.Empty(product.OptionGroups);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void Group_RejectsBlankName(string? name)
    {
        Assert.ThrowsAny<ArgumentException>(() => TestData.Product().AddOptionGroup(name!, 0, 1));
    }

    [Fact]
    public void Choice_AllowsZeroAndNegativeDeltas()
    {
        var group = TestData.Product().AddOptionGroup("Size", 1, 1);

        var small = group.AddChoice("Small", -150);
        var regular = group.AddChoice("Regular");
        var large = group.AddChoice(" Large ", 300);

        Assert.Equal(-150, small.PriceDeltaInCents);
        Assert.Equal(0, regular.PriceDeltaInCents);
        Assert.Equal("Large", large.Name);
        Assert.Equal(3, group.Choices.Count);
        Assert.All(group.Choices, choice => Assert.True(choice.IsAvailable));
    }
}
