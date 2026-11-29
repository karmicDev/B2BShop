using B2BShop.Api.Models;

namespace B2BShop.Api.Tests;

/// <summary>
/// Bella Pizza (minimum order 15.00, delivery fee 2.50):
/// Margherita 9.50 with "Size" (exactly 1: Small -1.00, Medium, Large +3.00)
/// and "Extras" (up to 3: Cheese +1.50, Mushrooms +1.00, Olives +1.00, Basil 0);
/// Water 2.50 without options. Sushi Bar sells Kappa Maki 4.50.
/// </summary>
public sealed record TestMenu(
    int PlaceId, int PizzaId, int WaterId, int OtherPlaceProductId,
    int Small, int Medium, int Large, int Cheese, int Mushrooms, int Olives, int Basil)
{
    public static async Task<TestMenu> SeedAsync(ShopApiFactory factory, Action<Place>? configurePlace = null)
    {
        var place = TestData.Place("Bella Pizza");
        place.SetDeliveryTerms(minimumOrderInCents: 1500, deliveryFeeInCents: 250);
        configurePlace?.Invoke(place);

        var pizza = new Product(new MenuCategory(place, "Pizza"), "Margherita", 950);
        var size = pizza.AddOptionGroup("Size", 1, 1, sortOrder: 1);
        var small = size.AddChoice("Small", -100, 1);
        var medium = size.AddChoice("Medium", 0, 2);
        var large = size.AddChoice("Large", 300, 3);
        var extras = pizza.AddOptionGroup("Extras", 0, 3, sortOrder: 2);
        var cheese = extras.AddChoice("Cheese", 150, 1);
        var mushrooms = extras.AddChoice("Mushrooms", 100, 2);
        var olives = extras.AddChoice("Olives", 100, 3);
        var basil = extras.AddChoice("Basil", 0, 4);

        var water = new Product(new MenuCategory(place, "Drinks"), "Water", 250);
        var maki = new Product(new MenuCategory(TestData.Place("Sushi Bar"), "Maki"), "Kappa Maki", 450);

        await factory.SeedAsync(db => db.Products.AddRange(pizza, water, maki));

        return new TestMenu(place.Id, pizza.Id, water.Id, maki.Id,
            small.Id, medium.Id, large.Id, cheese.Id, mushrooms.Id, olives.Id, basil.Id);
    }
}
