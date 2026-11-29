using B2BShop.Api.Contracts;
using B2BShop.Api.Data;
using B2BShop.Api.Models;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace B2BShop.Api.Services;

public abstract record CreatePlaceResult
{
    public sealed record Created(PlaceResponse Place) : CreatePlaceResult;
    public sealed record Invalid(string Detail) : CreatePlaceResult;
    public sealed record DuplicateName : CreatePlaceResult;
}

public class PlaceService
{
    private const string UniqueNameIndex = "IX_Places_NormalizedName";

    private readonly ShopDbContext _dbContext;

    public PlaceService(ShopDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<List<PlaceResponse>> GetAllAsync()
    {
        var places = await _dbContext.Places
            .AsNoTracking()
            .OrderBy(place => place.NormalizedName)
            .ToListAsync();

        return places.Select(PlaceResponse.From).ToList();
    }

    public async Task<PlaceResponse?> GetByIdAsync(int id)
    {
        var place = await _dbContext.Places
            .AsNoTracking()
            .FirstOrDefaultAsync(place => place.Id == id);

        return place is null ? null : PlaceResponse.From(place);
    }

    public async Task<CreatePlaceResult> CreateAsync(CreatePlaceRequest request)
    {
        if (request.Address is null)
        {
            return new CreatePlaceResult.Invalid("Address is required.");
        }

        if (!Enum.IsDefined(request.Type))
        {
            return new CreatePlaceResult.Invalid("Unknown place type.");
        }

        Place place;
        try
        {
            var location = new GeoLocation(request.Address.Latitude, request.Address.Longitude);
            var address = new Address(
                request.Address.Street,
                request.Address.HouseNumber,
                request.Address.PostalCode,
                request.Address.City,
                location);
            place = new Place(request.Name, address, request.Type);
        }
        catch (ArgumentException exception)
        {
            // The domain constructors validate their input; their messages are safe to return.
            return new CreatePlaceResult.Invalid(exception.Message);
        }

        _dbContext.Places.Add(place);
        try
        {
            await _dbContext.SaveChangesAsync();
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
                                                  {
                                                      SqlState: PostgresErrorCodes.UniqueViolation,
                                                      ConstraintName: UniqueNameIndex
                                                  })
        {
            return new CreatePlaceResult.DuplicateName();
        }

        return new CreatePlaceResult.Created(PlaceResponse.From(place));
    }
}
