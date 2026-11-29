using B2BShop.Api.Models;

namespace B2BShop.Api.Tests;

/// <summary>Builders for valid domain objects, so tests only spell out what they are about.</summary>
public static class TestData
{
    public static Address Address(double latitude = 52.4812, double longitude = 13.4351) =>
        new("Sonnenallee", "12", "12045", "Berlin", new GeoLocation(latitude, longitude));

    public static Place Place(string name = "Bella Pizza") =>
        new(name, Address(), PlaceType.Restaurant);

    public static MenuCategory Category(Place? place = null, string name = "Pizza", int sortOrder = 0) =>
        new(place ?? Place(), name, sortOrder);

    public static Product Product(MenuCategory? category = null, string name = "Margherita", int priceInCents = 900) =>
        new(category ?? Category(), name, priceInCents);
}
