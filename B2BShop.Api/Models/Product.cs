namespace B2BShop.Api.Models;

public class Product
{
    public int Id { get; internal set; }
    public int CategoryId { get; private set; }
    public MenuCategory Category { get; private set; } = null!;
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public string? ImageUrl { get; private set; }
    public int PriceInCents { get; private set; }
    public bool IsAvailable { get; private set; } = true;
    public DietaryFlags DietaryFlags { get; private set; }
    public int SortOrder { get; private set; }

    private readonly List<OptionGroup> _optionGroups = [];
    public IReadOnlyList<OptionGroup> OptionGroups => _optionGroups;

    // Used by EF Core when loading from the database
    private Product()
    {
    }

    public Product(
        MenuCategory category,
        string name,
        int priceInCents,
        string? description = null,
        string? imageUrl = null,
        DietaryFlags dietaryFlags = DietaryFlags.None,
        int sortOrder = 0)
    {
        AssignTo(category);
        Rename(name);
        ChangePrice(priceInCents);
        Describe(description, imageUrl);
        DietaryFlags = dietaryFlags;
        SortOrder = sortOrder;
    }

    /// <summary>
    /// Test fixtures use fixed product IDs. The product still needs a category before it can be saved.
    /// </summary>
    internal Product(int id, string name, int priceInCents)
    {
        Id = id;
        Rename(name);
        ChangePrice(priceInCents);
    }

    public void AssignTo(MenuCategory category)
    {
        ArgumentNullException.ThrowIfNull(category);
        Category = category;
        CategoryId = category.Id;
    }

    public void Rename(string name) => Name = MenuText.RequiredName(name, nameof(name));

    public void ChangePrice(int priceInCents) =>
        PriceInCents = MenuText.NotNegative(priceInCents, nameof(priceInCents));

    public void Describe(string? description, string? imageUrl)
    {
        Description = MenuText.OptionalText(description);
        ImageUrl = MenuText.OptionalImageUrl(imageUrl, nameof(imageUrl));
    }

    public void SetAvailability(bool isAvailable) => IsAvailable = isAvailable;

    public void SetDietaryFlags(DietaryFlags dietaryFlags) => DietaryFlags = dietaryFlags;

    public void MoveTo(int sortOrder) => SortOrder = sortOrder;

    public OptionGroup AddOptionGroup(string name, int minSelections, int maxSelections, int sortOrder = 0)
    {
        var group = new OptionGroup(this, name, minSelections, maxSelections, sortOrder);
        _optionGroups.Add(group);
        return group;
    }
}
