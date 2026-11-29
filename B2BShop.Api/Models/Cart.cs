namespace B2BShop.Api.Models;

/// <summary>A user's basket for one place. At most one cart per user and place.</summary>
public class Cart
{
    public Guid Id { get; private set; } = Guid.NewGuid();

    public string UserId { get; private set; } = string.Empty;
    public ApplicationUser? User { get; private set; }

    public int PlaceId { get; private set; }
    public Place Place { get; private set; } = null!;

    private readonly List<CartLine> _lines = [];
    public IReadOnlyList<CartLine> Lines => _lines;

    // Used by EF Core when loading from the database
    private Cart()
    {
    }

    public Cart(string userId, int placeId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        UserId = userId;
        PlaceId = placeId;
    }
}
