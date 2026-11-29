using B2BShop.Api.Contracts;
using B2BShop.Api.Data;
using B2BShop.Api.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace B2BShop.Api.Services;

public abstract record CartResult
{
    public sealed record Ok(CartResponse Cart) : CartResult;
    public sealed record Created(CartResponse Cart) : CartResult;
    public sealed record Deleted : CartResult;
    public sealed record CartNotFound : CartResult;
    public sealed record PlaceNotFound : CartResult;
    public sealed record ProductNotFound : CartResult;
    public sealed record LineNotFound : CartResult;
    public sealed record InvalidQuantity : CartResult;
    public sealed record Invalid(string Detail) : CartResult;
    public sealed record PlaceNotAcceptingOrders : CartResult;
    public sealed record Conflict : CartResult;
}

public class CartService
{
    private const string UniqueCartIndex = "IX_Carts_UserId_PlaceId";
    private const string UniqueLineIndex = "IX_CartLines_CartId_ProductId_ConfigurationKey";
    private const int MaxAttempts = 20;

    private readonly ShopDbContext _dbContext;
    private readonly TimeProvider _timeProvider;

    public CartService(ShopDbContext dbContext, TimeProvider timeProvider)
    {
        _dbContext = dbContext;
        _timeProvider = timeProvider;
    }

    /// <summary>Returns the caller's cart for the place, creating it if there is none.</summary>
    public async Task<CartResult> GetOrCreateAsync(string userId, int placeId)
    {
        if (!await _dbContext.Places.AnyAsync(place => place.Id == placeId))
        {
            return new CartResult.PlaceNotFound();
        }

        var existingId = await FindCartIdAsync(userId, placeId);
        if (existingId is { } id)
        {
            return new CartResult.Ok(await BuildResponseAsync(id));
        }

        var cart = new Cart(userId, placeId);
        _dbContext.Carts.Add(cart);
        try
        {
            await _dbContext.SaveChangesAsync();
            return new CartResult.Created(await BuildResponseAsync(cart.Id));
        }
        catch (DbUpdateException exception) when (IsUniqueViolation(exception, UniqueCartIndex))
        {
            // A parallel request created the cart first: return that one.
            _dbContext.ChangeTracker.Clear();
            var winnerId = await FindCartIdAsync(userId, placeId)
                           ?? throw new InvalidOperationException("Cart vanished after a unique violation.");
            return new CartResult.Ok(await BuildResponseAsync(winnerId));
        }
    }

    public async Task<CartResponse?> GetByIdAsync(Guid cartId, string userId) =>
        await OwnsCartAsync(cartId, userId) ? await BuildResponseAsync(cartId) : null;

    public async Task<CartResponse?> GetForPlaceAsync(string userId, int placeId) =>
        await FindCartIdAsync(userId, placeId) is { } cartId ? await BuildResponseAsync(cartId) : null;

    /// <summary>Adds a configured product. An equal configuration already in the cart gets the quantity added.</summary>
    public async Task<CartResult> AddLineAsync(Guid cartId, string userId, AddCartLineRequest request)
    {
        if (!CartLine.IsValidQuantity(request.Quantity))
        {
            return new CartResult.InvalidQuantity();
        }

        var choiceIds = request.ChoiceIds ?? [];
        var check = await CheckConfigurationAsync(cartId, userId, request.ProductId, choiceIds);
        if (check is not null)
        {
            return check;
        }

        var key = CartLine.ConfigurationKeyFor(choiceIds);
        return await SaveWithRetryAsync(cartId, async () =>
        {
            var line = await _dbContext.CartLines.SingleOrDefaultAsync(l =>
                l.CartId == cartId && l.ProductId == request.ProductId && l.ConfigurationKey == key);

            if (line is null)
            {
                _dbContext.CartLines.Add(new CartLine(
                    cartId, request.ProductId, request.Quantity, choiceIds, _timeProvider.GetUtcNow()));
                return null;
            }

            var merged = line.Quantity + request.Quantity;
            if (!CartLine.IsValidQuantity(merged))
            {
                return new CartResult.InvalidQuantity();
            }

            line.SetQuantity(merged);
            return null;
        });
    }

    /// <summary>
    /// Sets quantity and options of a line. If the new configuration equals another line of the
    /// same product, the two lines are merged.
    /// </summary>
    public async Task<CartResult> UpdateLineAsync(Guid cartId, string userId, Guid lineId, UpdateCartLineRequest request)
    {
        if (!CartLine.IsValidQuantity(request.Quantity))
        {
            return new CartResult.InvalidQuantity();
        }

        if (!await OwnsCartAsync(cartId, userId))
        {
            return new CartResult.CartNotFound();
        }

        var productId = await _dbContext.CartLines
            .Where(line => line.Id == lineId && line.CartId == cartId)
            .Select(line => (int?)line.ProductId)
            .SingleOrDefaultAsync();
        if (productId is null)
        {
            return new CartResult.LineNotFound();
        }

        var choiceIds = request.ChoiceIds ?? [];
        var check = await CheckConfigurationAsync(cartId, userId, productId.Value, choiceIds);
        if (check is not null)
        {
            return check;
        }

        var key = CartLine.ConfigurationKeyFor(choiceIds);
        return await SaveWithRetryAsync(cartId, async () =>
        {
            var line = await _dbContext.CartLines
                .Include(l => l.Choices)
                .SingleOrDefaultAsync(l => l.Id == lineId && l.CartId == cartId);
            if (line is null)
            {
                return new CartResult.LineNotFound();
            }

            var twin = await _dbContext.CartLines.SingleOrDefaultAsync(l =>
                l.CartId == cartId && l.ProductId == line.ProductId && l.ConfigurationKey == key && l.Id != lineId);

            if (twin is null)
            {
                line.SetQuantity(request.Quantity);
                line.Configure(choiceIds);
                return null;
            }

            var merged = twin.Quantity + request.Quantity;
            if (!CartLine.IsValidQuantity(merged))
            {
                return new CartResult.InvalidQuantity();
            }

            twin.SetQuantity(merged);
            _dbContext.CartLines.Remove(line);
            return null;
        });
    }

    /// <summary>Removes a line. Removing a line that is not there (anymore) also succeeds.</summary>
    public async Task<CartResult> DeleteLineAsync(Guid cartId, string userId, Guid lineId)
    {
        if (!await OwnsCartAsync(cartId, userId))
        {
            return new CartResult.CartNotFound();
        }

        await _dbContext.CartLines
            .Where(line => line.Id == lineId && line.CartId == cartId)
            .ExecuteDeleteAsync();
        return new CartResult.Deleted();
    }

    /// <summary>
    /// Checks in a fixed order: cart ownership, place accepting orders, product exists,
    /// product belongs to the cart's place, option selection. Returns null if everything is valid.
    /// </summary>
    private async Task<CartResult?> CheckConfigurationAsync(
        Guid cartId, string userId, int productId, IReadOnlyCollection<int> choiceIds)
    {
        var cart = await _dbContext.Carts
            .AsNoTracking()
            .Where(c => c.Id == cartId && c.UserId == userId)
            .Select(c => new { c.PlaceId, c.Place.IsAcceptingOrders })
            .SingleOrDefaultAsync();
        if (cart is null)
        {
            return new CartResult.CartNotFound();
        }

        if (!cart.IsAcceptingOrders)
        {
            return new CartResult.PlaceNotAcceptingOrders();
        }

        var product = await _dbContext.Products
            .AsNoTracking()
            .AsSplitQuery()
            .Include(p => p.Category)
            .Include(p => p.OptionGroups).ThenInclude(group => group.Choices)
            .SingleOrDefaultAsync(p => p.Id == productId);
        if (product is null)
        {
            return new CartResult.ProductNotFound();
        }

        if (product.Category.PlaceId != cart.PlaceId)
        {
            return new CartResult.Invalid($"'{product.Name}' is not on the menu of this cart's place.");
        }

        var selection = OptionSelection.Validate(product, choiceIds);
        return selection is SelectionResult.Valid ? null : new CartResult.Invalid(selection.Message);
    }

    /// <summary>
    /// Runs a change and saves it. Parallel changes of the same line (quantity is the concurrency
    /// token) or parallel inserts of the same configuration (unique index) are retried.
    /// The change returns a result to stop early, or null to save.
    /// </summary>
    private async Task<CartResult> SaveWithRetryAsync(Guid cartId, Func<Task<CartResult?>> change)
    {
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            _dbContext.ChangeTracker.Clear();
            var stop = await change();
            if (stop is not null)
            {
                return stop;
            }

            try
            {
                await _dbContext.SaveChangesAsync();
                _dbContext.ChangeTracker.Clear();
                return new CartResult.Ok(await BuildResponseAsync(cartId));
            }
            catch (DbUpdateConcurrencyException)
            {
            }
            catch (DbUpdateException exception) when (IsUniqueViolation(exception, UniqueLineIndex))
            {
            }

            await Task.Delay(Random.Shared.Next(5, 25));
        }

        _dbContext.ChangeTracker.Clear();
        return new CartResult.Conflict();
    }

    private Task<bool> OwnsCartAsync(Guid cartId, string userId) =>
        _dbContext.Carts.AnyAsync(cart => cart.Id == cartId && cart.UserId == userId);

    private Task<Guid?> FindCartIdAsync(string userId, int placeId) =>
        _dbContext.Carts
            .Where(cart => cart.UserId == userId && cart.PlaceId == placeId)
            .Select(cart => (Guid?)cart.Id)
            .SingleOrDefaultAsync();

    private async Task<CartResponse> BuildResponseAsync(Guid cartId)
    {
        var cart = await _dbContext.Carts
            .AsNoTracking()
            .AsSplitQuery()
            .Include(c => c.Place)
            .Include(c => c.Lines).ThenInclude(line => line.Product)
            .Include(c => c.Lines).ThenInclude(line => line.Choices).ThenInclude(choice => choice.OptionChoice)
            .SingleAsync(c => c.Id == cartId);

        var lines = cart.Lines
            .OrderBy(line => line.AddedAt).ThenBy(line => line.Id)
            .Select(line =>
            {
                var choices = line.Choices
                    .Select(choice => choice.OptionChoice)
                    .OrderBy(choice => choice.Id)
                    .ToList();
                var unitPrice = PriceCalculator.UnitPrice(
                    line.Product.PriceInCents, choices.Select(choice => choice.PriceDeltaInCents));
                return new CartLineResponse(
                    line.Id,
                    line.ProductId,
                    line.Product.Name,
                    line.Quantity,
                    choices.Select(choice => new CartLineChoiceResponse(choice.Id, choice.Name, choice.PriceDeltaInCents)).ToList(),
                    unitPrice,
                    PriceCalculator.LineTotal(unitPrice, line.Quantity),
                    line.Product.IsAvailable && choices.All(choice => choice.IsAvailable));
            })
            .ToList();

        var totals = PriceCalculator.Totals(
            lines.Select(line => line.LineTotalInCents),
            cart.Place.MinimumOrderInCents,
            cart.Place.DeliveryFeeInCents);

        return new CartResponse(
            cart.Id,
            cart.PlaceId,
            cart.Place.Name,
            cart.Place.IsAcceptingOrders,
            lines,
            totals.SubtotalInCents,
            totals.DeliveryFeeInCents,
            totals.TotalInCents,
            totals.MinimumOrderInCents,
            totals.AmountToMinimumInCents,
            totals.MeetsMinimumOrder);
    }

    private static bool IsUniqueViolation(DbUpdateException exception, string constraint) =>
        exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation
        } postgres && postgres.ConstraintName == constraint;
}
