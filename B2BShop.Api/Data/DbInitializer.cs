using B2BShop.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace B2BShop.Api.Data;

public class DbInitializer
{
    public const string DemoPlaceName = "Demo Markt";
    public const string DemoCategoryName = "Sortiment";

    /// <summary>Development seed: one demo place with a small assortment, only if no products exist.</summary>
    public static async Task SeedAsync(ShopDbContext dbContext)
    {
        if (await dbContext.Products.AnyAsync())
        {
            return;
        }

        var place = await dbContext.Places
                        .FirstOrDefaultAsync(p => p.NormalizedName == DemoPlaceName.ToUpperInvariant())
                    ?? dbContext.Places.Add(new Place(DemoPlaceName)).Entity;

        var category = await dbContext.MenuCategories
                           .FirstOrDefaultAsync(c => c.Place == place &&
                                                     c.NormalizedName == DemoCategoryName.ToUpperInvariant())
                       ?? dbContext.MenuCategories.Add(new MenuCategory(place, DemoCategoryName)).Entity;

        dbContext.Products.AddRange(
            new Product(category, "Mineral Water", 99, sortOrder: 1),
            new Product(category, "Apple Juice", 249, sortOrder: 2),
            new Product(category, "Coffee Beans", 1299, sortOrder: 3));

        await dbContext.SaveChangesAsync();
    }
}
