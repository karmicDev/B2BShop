namespace B2BShop.Api.Models;

public class MenuCategory
{
    public int Id { get; internal set; }
    public int PlaceId { get; private set; }
    public Place Place { get; private set; } = null!;
    public string Name { get; private set; } = string.Empty;
    public string NormalizedName { get; private set; } = string.Empty;
    public int SortOrder { get; private set; }

    private readonly List<Product> _products = [];
    public IReadOnlyList<Product> Products => _products;

    // Used by EF Core when loading from the database
    private MenuCategory()
    {
    }

    public MenuCategory(Place place, string name, int sortOrder = 0)
    {
        ArgumentNullException.ThrowIfNull(place);
        Place = place;
        PlaceId = place.Id;
        Rename(name);
        SortOrder = sortOrder;
    }

    public void Rename(string name)
    {
        Name = MenuText.RequiredName(name, nameof(name));
        NormalizedName = Name.ToUpperInvariant();
    }

    public void MoveTo(int sortOrder) => SortOrder = sortOrder;
}
