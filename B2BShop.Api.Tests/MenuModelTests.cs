using B2BShop.Api.Models;

namespace B2BShop.Api.Tests;

public class MenuModelTests
{
    [Fact]
    public void Category_TrimsAndNormalizesName()
    {
        var category = new MenuCategory(TestData.Place(), "  Pizza Classica ", 2);

        Assert.Equal("Pizza Classica", category.Name);
        Assert.Equal("PIZZA CLASSICA", category.NormalizedName);
        Assert.Equal(2, category.SortOrder);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Category_RejectsBlankName(string? name)
    {
        Assert.ThrowsAny<ArgumentException>(() => new MenuCategory(TestData.Place(), name!));
    }

    [Fact]
    public void Product_SetsAllFields()
    {
        var product = new Product(
            TestData.Category(), " Margherita ", 950,
            description: "  Tomato, mozzarella, basil ",
            imageUrl: "https://images.example.com/margherita.jpg",
            dietaryFlags: DietaryFlags.Vegetarian | DietaryFlags.Spicy,
            sortOrder: 3);

        Assert.Equal("Margherita", product.Name);
        Assert.Equal(950, product.PriceInCents);
        Assert.Equal("Tomato, mozzarella, basil", product.Description);
        Assert.Equal("https://images.example.com/margherita.jpg", product.ImageUrl);
        Assert.Equal(DietaryFlags.Vegetarian | DietaryFlags.Spicy, product.DietaryFlags);
        Assert.True(product.IsAvailable);
        Assert.Equal(3, product.SortOrder);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void Product_RejectsBlankName(string? name)
    {
        Assert.ThrowsAny<ArgumentException>(() => new Product(TestData.Category(), name!, 100));
    }

    [Fact]
    public void Product_RejectsNegativePriceAndKeepsOldPriceOnChange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new Product(TestData.Category(), "Water", -1));

        var product = TestData.Product(priceInCents: 500);
        Assert.Throws<ArgumentOutOfRangeException>(() => product.ChangePrice(-10));
        Assert.Equal(500, product.PriceInCents);
    }

    [Fact]
    public void Product_AllowsFreeProducts()
    {
        Assert.Equal(0, new Product(TestData.Category(), "Tap Water", 0).PriceInCents);
    }

    [Theory]
    [InlineData("images/margherita.jpg")]
    [InlineData("ftp://example.com/a.jpg")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///etc/passwd")]
    public void Product_RejectsNonHttpImageUrls(string imageUrl)
    {
        Assert.Throws<ArgumentException>(() => new Product(TestData.Category(), "Pizza", 900, imageUrl: imageUrl));
    }

    [Fact]
    public void Product_TreatsBlankDescriptionAndImageAsMissing()
    {
        var product = new Product(TestData.Category(), "Pizza", 900, description: "  ", imageUrl: " ");

        Assert.Null(product.Description);
        Assert.Null(product.ImageUrl);
    }

    [Fact]
    public void Place_SetsDeliveryTermsAndAcceptsOrdersByDefault()
    {
        var place = TestData.Place();
        Assert.True(place.IsAcceptingOrders);

        place.SetDeliveryTerms(minimumOrderInCents: 1500, deliveryFeeInCents: 0);

        Assert.Equal(1500, place.MinimumOrderInCents);
        Assert.Equal(0, place.DeliveryFeeInCents);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    public void Place_RejectsNegativeDeliveryTerms(int minimumOrder, int deliveryFee)
    {
        var place = TestData.Place();
        place.SetDeliveryTerms(1000, 200);

        Assert.Throws<ArgumentOutOfRangeException>(() => place.SetDeliveryTerms(minimumOrder, deliveryFee));
        Assert.Equal((1000, 200), (place.MinimumOrderInCents, place.DeliveryFeeInCents));
    }
}
