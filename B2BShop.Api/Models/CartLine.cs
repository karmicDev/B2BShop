namespace B2BShop.Api.Models;

/// <summary>
/// A product with chosen options and a quantity. Two lines in one cart never share the same
/// product and configuration key: equal configurations are merged into one line.
/// </summary>
public class CartLine
{
    public const int MinQuantity = 1;
    public const int MaxQuantity = 99;

    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid CartId { get; private set; }
    public Cart Cart { get; private set; } = null!;
    public int ProductId { get; private set; }
    public Product Product { get; private set; } = null!;

    /// <summary>Concurrency token: a parallel change of the same line is detected and retried.</summary>
    public int Quantity { get; private set; }

    /// <summary>Sorted choice IDs, e.g. "2,11,13"; "" without options. Part of a unique index.</summary>
    public string ConfigurationKey { get; private set; } = string.Empty;

    public DateTimeOffset AddedAt { get; private set; }

    private readonly List<CartLineChoice> _choices = [];
    public IReadOnlyList<CartLineChoice> Choices => _choices;

    // Used by EF Core when loading from the database
    private CartLine()
    {
    }

    public CartLine(Guid cartId, int productId, int quantity, IReadOnlyCollection<int> choiceIds, DateTimeOffset addedAt)
    {
        CartId = cartId;
        ProductId = productId;
        SetQuantity(quantity);
        Configure(choiceIds);
        AddedAt = addedAt;
    }

    public static bool IsValidQuantity(int quantity) => quantity is >= MinQuantity and <= MaxQuantity;

    public static string ConfigurationKeyFor(IEnumerable<int> choiceIds) =>
        string.Join(',', choiceIds.Distinct().Order());

    public void SetQuantity(int quantity)
    {
        if (!IsValidQuantity(quantity))
        {
            throw new ArgumentOutOfRangeException(
                nameof(quantity), quantity, $"Quantity must be between {MinQuantity} and {MaxQuantity}.");
        }

        Quantity = quantity;
    }

    /// <summary>Replaces the chosen options. Validation against the menu happens before (OptionSelection).</summary>
    public void Configure(IReadOnlyCollection<int> choiceIds)
    {
        ArgumentNullException.ThrowIfNull(choiceIds);
        var distinct = choiceIds.Distinct().Order().ToList();
        _choices.RemoveAll(choice => !distinct.Contains(choice.OptionChoiceId));
        foreach (var choiceId in distinct.Where(id => _choices.All(choice => choice.OptionChoiceId != id)))
        {
            _choices.Add(new CartLineChoice(Id, choiceId));
        }

        ConfigurationKey = ConfigurationKeyFor(distinct);
    }
}

public class CartLineChoice
{
    public Guid CartLineId { get; private set; }
    public int OptionChoiceId { get; private set; }
    public OptionChoice OptionChoice { get; private set; } = null!;

    // Used by EF Core when loading from the database
    private CartLineChoice()
    {
    }

    public CartLineChoice(Guid cartLineId, int optionChoiceId)
    {
        CartLineId = cartLineId;
        OptionChoiceId = optionChoiceId;
    }
}
