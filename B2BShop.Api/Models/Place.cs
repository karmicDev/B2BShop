using System.Diagnostics.CodeAnalysis;

namespace B2BShop.Api.Models;

public class Place
{
    public int Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string NormalizedName { get; private set; } = string.Empty;

    public PlaceType PlaceType { get; private set; }

    public Address? Address { get; private set; }

    /// <summary>Minimum subtotal for checkout, in cents.</summary>
    public int MinimumOrderInCents { get; private set; }

    public int DeliveryFeeInCents { get; private set; }

    /// <summary>When false, nothing can be added to carts of this place (e.g. closed or overloaded).</summary>
    public bool IsAcceptingOrders { get; private set; } = true;
    
    public Place(string name)
    {
        Rename(name);
    }
    
    public Place(string name, Address address, PlaceType placeType)
    {
        Rename(name);
        ChangeAddress(address);
        PlaceType = placeType;
    }

    public void Rename(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name.Trim();
        NormalizedName = Name.ToUpperInvariant();
    }

    [MemberNotNull(nameof(Address))]
    public void ChangeAddress(Address address)
    {
        ArgumentNullException.ThrowIfNull(address);
        Address = address;   
    }

    public void SetDeliveryTerms(int minimumOrderInCents, int deliveryFeeInCents)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(minimumOrderInCents);
        ArgumentOutOfRangeException.ThrowIfNegative(deliveryFeeInCents);
        MinimumOrderInCents = minimumOrderInCents;
        DeliveryFeeInCents = deliveryFeeInCents;
    }

    public void SetAcceptingOrders(bool isAcceptingOrders) => IsAcceptingOrders = isAcceptingOrders;
}
