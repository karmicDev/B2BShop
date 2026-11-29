namespace B2BShop.Api.Models;

/// <summary>Stored as an integer bit field; exposed to clients as a list of names.</summary>
[Flags]
public enum DietaryFlags
{
    None = 0,
    Vegetarian = 1,
    Vegan = 2,
    GlutenFree = 4,
    LactoseFree = 8,
    Spicy = 16
}
