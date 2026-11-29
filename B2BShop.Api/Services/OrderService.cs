using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using B2BShop.Api.Contracts;
using B2BShop.Api.Data;
using B2BShop.Api.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace B2BShop.Api.Services;

public abstract record CheckoutResult
{
    public sealed record Created(OrderResponse Order) : CheckoutResult;
    public sealed record AlreadyPlaced(OrderResponse Order) : CheckoutResult;
    public sealed record KeyReusedForDifferentRequest : CheckoutResult;
    public sealed record InvalidKey : CheckoutResult;
    public sealed record Invalid(string Detail) : CheckoutResult;
    public sealed record CartNotFound : CheckoutResult;
    public sealed record CartEmpty : CheckoutResult;
    public sealed record PlaceNotAcceptingOrders : CheckoutResult;
    public sealed record LineNoLongerValid(string Detail) : CheckoutResult;
    public sealed record BelowMinimumOrder(long MinimumOrderInCents, long AmountToMinimumInCents) : CheckoutResult;
}

public class OrderService
{
    private const string UniqueKeyIndex = "IX_Orders_UserId_IdempotencyKey";

    private readonly ShopDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public OrderService(ShopDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    /// <summary>Turns the caller's cart into an order. The checks run in the order listed in BS-011.</summary>
    public async Task<CheckoutResult> CheckoutAsync(string userId, string? idempotencyKey, CheckoutRequest request)
    {
        if (!Order.IsValidIdempotencyKey(idempotencyKey))
        {
            return new CheckoutResult.InvalidKey();
        }

        var key = idempotencyKey!;
        var requestHash = Hash(request);
        if (await ReplayAsync(userId, key, requestHash) is { } replay)
        {
            return replay;
        }

        if (request.DeliveryAddress is null)
        {
            return new CheckoutResult.Invalid("A delivery address is required.");
        }

        Address deliveryAddress;
        try
        {
            deliveryAddress = new Address(
                request.DeliveryAddress.Street,
                request.DeliveryAddress.HouseNumber,
                request.DeliveryAddress.PostalCode,
                request.DeliveryAddress.City,
                new GeoLocation(request.DeliveryAddress.Latitude, request.DeliveryAddress.Longitude));
        }
        catch (ArgumentException exception)
        {
            return new CheckoutResult.Invalid(exception.Message);
        }

        if (request.Note?.Trim().Length > Order.MaxNoteLength)
        {
            return new CheckoutResult.Invalid($"The note must not be longer than {Order.MaxNoteLength} characters.");
        }

        await using var transaction = await _dbContext.Database.BeginTransactionAsync();

        // Lock the cart row: a parallel checkout of the same cart waits here until this one has
        // committed (and deleted the cart) or rolled back.
        var locked = await _dbContext.Database
            .SqlQuery<Guid>($"""SELECT "Id" AS "Value" FROM "Carts" WHERE "Id" = {request.CartId} AND "UserId" = {userId} FOR UPDATE""")
            .ToListAsync();
        if (locked.Count == 0)
        {
            await transaction.RollbackAsync();
            // A parallel request with the same key may just have turned this cart into an order.
            return await ReplayAsync(userId, key, requestHash) ?? new CheckoutResult.CartNotFound();
        }

        var cart = await _dbContext.Carts
            .AsSplitQuery()
            .Include(c => c.Place)
            .Include(c => c.Lines).ThenInclude(line => line.Choices)
            .Include(c => c.Lines).ThenInclude(line => line.Product)
            .ThenInclude(product => product.OptionGroups).ThenInclude(group => group.Choices)
            .SingleAsync(c => c.Id == request.CartId);

        if (cart.Lines.Count == 0)
        {
            return new CheckoutResult.CartEmpty();
        }

        if (!cart.Place.IsAcceptingOrders)
        {
            return new CheckoutResult.PlaceNotAcceptingOrders();
        }

        // The menu may have changed since the lines were added: validate every line again.
        var orderLines = new List<OrderLine>();
        foreach (var line in cart.Lines.OrderBy(line => line.AddedAt).ThenBy(line => line.Id))
        {
            var selection = OptionSelection.Validate(
                line.Product, line.Choices.Select(choice => choice.OptionChoiceId).ToList());
            if (selection is not SelectionResult.Valid valid)
            {
                return new CheckoutResult.LineNoLongerValid($"{line.Product.Name}: {selection.Message}");
            }

            orderLines.Add(new OrderLine(line.ProductId, line.Product.Name, line.Product.PriceInCents, line.Quantity, valid.Choices));
        }

        var totals = PriceCalculator.Totals(
            orderLines.Select(line => line.LineTotalInCents),
            cart.Place.MinimumOrderInCents,
            cart.Place.DeliveryFeeInCents);
        if (!totals.MeetsMinimumOrder)
        {
            return new CheckoutResult.BelowMinimumOrder(totals.MinimumOrderInCents, totals.AmountToMinimumInCents);
        }

        var order = new Order(
            userId, cart.PlaceId, cart.Place.Name, deliveryAddress, request.Note, orderLines,
            cart.Place.DeliveryFeeInCents, key, requestHash, _timeProvider.GetUtcNow());
        _dbContext.Orders.Add(order);
        _dbContext.Carts.Remove(cart);

        try
        {
            await _dbContext.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
                                                  {
                                                      SqlState: PostgresErrorCodes.UniqueViolation,
                                                      ConstraintName: UniqueKeyIndex
                                                  })
        {
            await transaction.RollbackAsync();
            _dbContext.ChangeTracker.Clear();
            return await ReplayAsync(userId, key, requestHash)
                   ?? throw new InvalidOperationException("Order vanished after a unique violation.");
        }

        return new CheckoutResult.Created(OrderResponse.From(order));
    }

    public async Task<IReadOnlyList<OrderResponse>> GetAllAsync(string userId)
    {
        var orders = await OrdersWithLines()
            .Where(order => order.UserId == userId)
            .OrderByDescending(order => order.PlacedAt).ThenByDescending(order => order.Id)
            .ToListAsync();
        return orders.Select(OrderResponse.From).ToList();
    }

    public async Task<OrderResponse?> GetByIdAsync(Guid orderId, string userId)
    {
        var order = await OrdersWithLines().SingleOrDefaultAsync(o => o.Id == orderId && o.UserId == userId);
        return order is null ? null : OrderResponse.From(order);
    }

    /// <summary>The result for a key that was already used by this user, or null if it was not.</summary>
    private async Task<CheckoutResult?> ReplayAsync(string userId, string key, string requestHash)
    {
        var existing = await OrdersWithLines().SingleOrDefaultAsync(o => o.UserId == userId && o.IdempotencyKey == key);
        if (existing is null)
        {
            return null;
        }

        return existing.RequestHash == requestHash
            ? new CheckoutResult.AlreadyPlaced(OrderResponse.From(existing))
            : new CheckoutResult.KeyReusedForDifferentRequest();
    }

    private IQueryable<Order> OrdersWithLines() =>
        _dbContext.Orders
            .AsNoTracking()
            .AsSplitQuery()
            .Include(order => order.Lines).ThenInclude(line => line.Choices);

    /// <summary>SHA-256 of the request as JSON; the record's property order makes it deterministic.</summary>
    private static string Hash(CheckoutRequest request) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request))));

    public static string FormatEuro(long cents) =>
        (cents / 100m).ToString("0.00", CultureInfo.InvariantCulture) + " EUR";
}
