namespace B2BShop.Api.Models;

/// <summary>
/// A set of choices for one product, e.g. "Size: pick exactly 1" or "Extras: up to 3".
/// Owned by one product (decision D4).
/// </summary>
public class OptionGroup
{
    public int Id { get; internal set; }
    public int ProductId { get; private set; }
    public Product Product { get; private set; } = null!;
    public string Name { get; private set; } = string.Empty;
    public int MinSelections { get; private set; }
    public int MaxSelections { get; private set; }
    public int SortOrder { get; private set; }

    private readonly List<OptionChoice> _choices = [];
    public IReadOnlyList<OptionChoice> Choices => _choices;

    // Used by EF Core when loading from the database
    private OptionGroup()
    {
    }

    internal OptionGroup(Product product, string name, int minSelections, int maxSelections, int sortOrder)
    {
        ArgumentNullException.ThrowIfNull(product);
        Product = product;
        ProductId = product.Id;
        Rename(name);
        ChangeLimits(minSelections, maxSelections);
        SortOrder = sortOrder;
    }

    public void Rename(string name) => Name = MenuText.RequiredName(name, nameof(name));

    public void ChangeLimits(int minSelections, int maxSelections)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(minSelections, nameof(minSelections));
        ArgumentOutOfRangeException.ThrowIfLessThan(maxSelections, 1, nameof(maxSelections));
        if (minSelections > maxSelections)
        {
            throw new ArgumentException(
                "Minimum selections must not be greater than maximum selections.", nameof(minSelections));
        }

        MinSelections = minSelections;
        MaxSelections = maxSelections;
    }

    public OptionChoice AddChoice(string name, int priceDeltaInCents = 0, int sortOrder = 0)
    {
        var choice = new OptionChoice(this, name, priceDeltaInCents, sortOrder);
        _choices.Add(choice);
        return choice;
    }
}
