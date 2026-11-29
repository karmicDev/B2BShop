using B2BShop.Api.Contracts;
using B2BShop.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace B2BShop.Api.Services;

public class MenuService
{
    private readonly ShopDbContext _dbContext;

    public MenuService(ShopDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    /// <summary>The complete menu of a place, or null if the place does not exist.</summary>
    public async Task<MenuResponse?> GetMenuAsync(int placeId)
    {
        var place = await _dbContext.Places
            .AsNoTracking()
            .FirstOrDefaultAsync(place => place.Id == placeId);
        if (place is null)
        {
            return null;
        }

        var categories = await _dbContext.MenuCategories
            .AsNoTracking()
            .AsSplitQuery()
            .Where(category => category.PlaceId == placeId)
            .Include(category => category.Products)
            .ThenInclude(product => product.OptionGroups)
            .ThenInclude(group => group.Choices)
            .ToListAsync();

        var categoryResponses = categories
            .Where(category => category.Products.Count > 0)
            .OrderBy(category => category.SortOrder).ThenBy(category => category.Name).ThenBy(category => category.Id)
            .Select(category => new MenuCategoryResponse(
                category.Id,
                category.Name,
                category.Products
                    .OrderBy(product => product.SortOrder).ThenBy(product => product.Name).ThenBy(product => product.Id)
                    .Select(product => product.ToResponse())
                    .ToList()))
            .ToList();

        return new MenuResponse(PlaceResponse.From(place), categoryResponses);
    }
}
