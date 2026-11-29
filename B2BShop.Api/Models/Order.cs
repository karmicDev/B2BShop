namespace B2BShop.Api.Models;

/// <summary>Order states. Transitions between them follow in BS-012.</summary>
public enum OrderStatus
{
    Placed,
    Accepted,
    Preparing,
    OutForDelivery,
    Delivered,
    Rejected,
    Cancelled
}

/// <summary>
/// A placed order. Everything the customer saw at checkout is copied (snapshot), so later menu
/// changes never change an order.
/// </summary>
public class Order
{
    public const int MaxNoteLength = 500;
    public const int MaxIdempotencyKeyLength = 100;

    public Guid Id { get; private set; } = Guid.NewGuid();
    public string UserId { get; private set; } = string.Empty;
    public int PlaceId { get; private set; }
    public string PlaceName { get; private set; } = string.Empty;
    public OrderStatus Status { get; private set; }
    public DateTimeOffset PlacedAt { get; private set; }
    public Address DeliveryAddress { get; private set; } = null!;
    public string? Note { get; private set; }
    public long SubtotalInCents { get; private set; }
    public long DeliveryFeeInCents { get; private set; }
    public long TotalInCents { get; private set; }

    /// <summary>Client-chosen key; the same key from the same user never creates a second order.</summary>
    public string IdempotencyKey { get; private set; } = string.Empty;

    /// <summary>Fingerprint of the checkout request, to detect a key reused for a different request.</summary>
    public string RequestHash { get; private set; } = string.Empty;

    private readonly List<OrderLine> _lines = [];
    public IReadOnlyList<OrderLine> Lines => _lines;

    // Used by EF Core when loading from the database
    private Order()
    {
    }

    public Order(
        string userId,
        int placeId,
        string placeName,
        Address deliveryAddress,
        string? note,
        IReadOnlyCollection<OrderLine> lines,
        int deliveryFeeInCents,
        string idempotencyKey,
        string requestHash,
        DateTimeOffset placedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(placeName);
        ArgumentNullException.ThrowIfNull(deliveryAddress);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentException.ThrowIfNullOrWhiteSpace(requestHash);
        ArgumentOutOfRangeException.ThrowIfNegative(deliveryFeeInCents);
        if (lines.Count == 0)
        {
            throw new ArgumentException("An order needs at least one line.", nameof(lines));
        }

        if (!IsValidIdempotencyKey(idempotencyKey))
        {
            throw new ArgumentException("Invalid idempotency key.", nameof(idempotencyKey));
        }

        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmedNote?.Length > MaxNoteLength)
        {
            throw new ArgumentException($"The note must not be longer than {MaxNoteLength} characters.", nameof(note));
        }

        UserId = userId;
        PlaceId = placeId;
        PlaceName = placeName;
        DeliveryAddress = deliveryAddress;
        Note = trimmedNote;
        _lines.AddRange(lines);
        for (var index = 0; index < _lines.Count; index++)
        {
            _lines[index].Position = index + 1;
        }
        IdempotencyKey = idempotencyKey;
        RequestHash = requestHash;
        PlacedAt = placedAt;
        Status = OrderStatus.Placed;

        var totals = PriceCalculator.Totals(
            lines.Select(line => line.LineTotalInCents), minimumOrderInCents: 0, deliveryFeeInCents);
        SubtotalInCents = totals.SubtotalInCents;
        DeliveryFeeInCents = totals.DeliveryFeeInCents;
        TotalInCents = totals.TotalInCents;
    }

    public static bool IsValidIdempotencyKey(string? key) =>
        !string.IsNullOrWhiteSpace(key) && key.Length <= MaxIdempotencyKeyLength;
}

public class OrderLine
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OrderId { get; private set; }

    /// <summary>1-based position in the order, in the order the lines were added to the cart.</summary>
    public int Position { get; internal set; }

    /// <summary>For reference only; deliberately no foreign key, the snapshot must outlive the menu.</summary>
    public int ProductId { get; private set; }

    public string ProductName { get; private set; } = string.Empty;
    public long UnitPriceInCents { get; private set; }
    public int Quantity { get; private set; }
    public long LineTotalInCents { get; private set; }

    private readonly List<OrderLineChoice> _choices = [];
    public IReadOnlyList<OrderLineChoice> Choices => _choices;

    // Used by EF Core when loading from the database
    private OrderLine()
    {
    }

    /// <summary>Snapshot of a cart line with the product's base price and the chosen options as they are now.</summary>
    public OrderLine(int productId, string productName, int basePriceInCents, int quantity, IReadOnlyCollection<OptionChoice> choices)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(productName);
        ArgumentNullException.ThrowIfNull(choices);
        if (!CartLine.IsValidQuantity(quantity))
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), quantity, "Invalid quantity.");
        }

        ProductId = productId;
        ProductName = productName;
        Quantity = quantity;
        UnitPriceInCents = PriceCalculator.UnitPrice(basePriceInCents, choices.Select(choice => choice.PriceDeltaInCents));
        LineTotalInCents = PriceCalculator.LineTotal(UnitPriceInCents, quantity);
        _choices.AddRange(choices
            .OrderBy(choice => choice.Id)
            .Select(choice => new OrderLineChoice(Id, choice.Id, choice.Name, choice.PriceDeltaInCents)));
    }
}

public class OrderLineChoice
{
    public Guid OrderLineId { get; private set; }

    /// <summary>For reference only; no foreign key.</summary>
    public int OptionChoiceId { get; private set; }

    public string Name { get; private set; } = string.Empty;
    public int PriceDeltaInCents { get; private set; }

    // Used by EF Core when loading from the database
    private OrderLineChoice()
    {
    }

    public OrderLineChoice(Guid orderLineId, int optionChoiceId, string name, int priceDeltaInCents)
    {
        OrderLineId = orderLineId;
        OptionChoiceId = optionChoiceId;
        Name = name;
        PriceDeltaInCents = priceDeltaInCents;
    }
}
