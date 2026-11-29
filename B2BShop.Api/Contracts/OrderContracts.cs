using B2BShop.Api.Models;

namespace B2BShop.Api.Contracts;

public record CheckoutRequest(Guid CartId, CreateAddressRequest DeliveryAddress, string? Note);

public record OrderResponse(
    Guid Id,
    int PlaceId,
    string PlaceName,
    OrderStatus Status,
    DateTimeOffset PlacedAt,
    AddressResponse DeliveryAddress,
    string? Note,
    IReadOnlyList<OrderLineResponse> Lines,
    long SubtotalInCents,
    long DeliveryFeeInCents,
    long TotalInCents)
{
    public static OrderResponse From(Order order) => new(
        order.Id,
        order.PlaceId,
        order.PlaceName,
        order.Status,
        order.PlacedAt,
        new AddressResponse(
            order.DeliveryAddress.Street,
            order.DeliveryAddress.HouseNumber,
            order.DeliveryAddress.PostalCode,
            order.DeliveryAddress.City,
            order.DeliveryAddress.CountryCode,
            order.DeliveryAddress.Location.Latitude,
            order.DeliveryAddress.Location.Longitude),
        order.Note,
        order.Lines
            .OrderBy(line => line.Position)
            .Select(line => new OrderLineResponse(
                line.ProductId,
                line.ProductName,
                line.Quantity,
                line.Choices
                    .OrderBy(choice => choice.OptionChoiceId)
                    .Select(choice => new OrderLineChoiceResponse(choice.OptionChoiceId, choice.Name, choice.PriceDeltaInCents))
                    .ToList(),
                line.UnitPriceInCents,
                line.LineTotalInCents))
            .ToList(),
        order.SubtotalInCents,
        order.DeliveryFeeInCents,
        order.TotalInCents);
}

public record OrderLineResponse(
    int ProductId,
    string ProductName,
    int Quantity,
    IReadOnlyList<OrderLineChoiceResponse> Choices,
    long UnitPriceInCents,
    long LineTotalInCents);

public record OrderLineChoiceResponse(int Id, string Name, int PriceDeltaInCents);
