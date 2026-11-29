namespace B2BShop.Api.Models;

public class OptionChoice
{
    public int Id { get; internal set; }
    public int OptionGroupId { get; private set; }
    public OptionGroup OptionGroup { get; private set; } = null!;
    public string Name { get; private set; } = string.Empty;

    /// <summary>Added to the product's base price. May be zero or negative.</summary>
    public int PriceDeltaInCents { get; private set; }

    public bool IsAvailable { get; private set; } = true;
    public int SortOrder { get; private set; }

    // Used by EF Core when loading from the database
    private OptionChoice()
    {
    }

    internal OptionChoice(OptionGroup group, string name, int priceDeltaInCents, int sortOrder)
    {
        ArgumentNullException.ThrowIfNull(group);
        OptionGroup = group;
        OptionGroupId = group.Id;
        Rename(name);
        PriceDeltaInCents = priceDeltaInCents;
        SortOrder = sortOrder;
    }

    public void Rename(string name) => Name = MenuText.RequiredName(name, nameof(name));

    public void ChangePriceDelta(int priceDeltaInCents) => PriceDeltaInCents = priceDeltaInCents;

    public void SetAvailability(bool isAvailable) => IsAvailable = isAvailable;
}
