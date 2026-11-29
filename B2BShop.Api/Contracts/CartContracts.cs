namespace B2BShop.Api.Contracts;

public record CreateCartRequest(int PlaceId);

public record AddCartLineRequest(int ProductId, int Quantity, IReadOnlyList<int>? ChoiceIds);

public record UpdateCartLineRequest(int Quantity, IReadOnlyList<int>? ChoiceIds);

public record CartResponse(
    Guid Id,
    int PlaceId,
    string PlaceName,
    bool IsAcceptingOrders,
    IReadOnlyList<CartLineResponse> Lines,
    long SubtotalInCents,
    long DeliveryFeeInCents,
    long TotalInCents,
    long MinimumOrderInCents,
    long AmountToMinimumInCents,
    bool MeetsMinimumOrder);

public record CartLineResponse(
    Guid Id,
    int ProductId,
    string ProductName,
    int Quantity,
    IReadOnlyList<CartLineChoiceResponse> Choices,
    long UnitPriceInCents,
    long LineTotalInCents,
    bool IsAvailable);

public record CartLineChoiceResponse(int Id, string Name, int PriceDeltaInCents);
