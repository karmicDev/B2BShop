using B2BShop.Api.Models;

namespace B2BShop.Api.Contracts;

public record MenuResponse(
    PlaceResponse Place,
    IReadOnlyList<MenuCategoryResponse> Categories);

public record MenuCategoryResponse(
    int Id,
    string Name,
    IReadOnlyList<MenuProductResponse> Products);

public record MenuProductResponse(
    int Id,
    string Name,
    string? Description,
    string? ImageUrl,
    int PriceInCents,
    bool IsAvailable,
    IReadOnlyList<string> Dietary,
    IReadOnlyList<OptionGroupResponse> OptionGroups);

public record OptionGroupResponse(
    int Id,
    string Name,
    int MinSelections,
    int MaxSelections,
    IReadOnlyList<OptionChoiceResponse> Choices);

public record OptionChoiceResponse(
    int Id,
    string Name,
    int PriceDeltaInCents,
    bool IsAvailable);

public static class MenuMapping
{
    public static MenuProductResponse ToResponse(this Product product) => new(
        product.Id,
        product.Name,
        product.Description,
        product.ImageUrl,
        product.PriceInCents,
        product.IsAvailable,
        DietaryNames(product.DietaryFlags),
        product.OptionGroups
            .OrderBy(group => group.SortOrder).ThenBy(group => group.Name).ThenBy(group => group.Id)
            .Select(group => new OptionGroupResponse(
                group.Id,
                group.Name,
                group.MinSelections,
                group.MaxSelections,
                group.Choices
                    .OrderBy(choice => choice.SortOrder).ThenBy(choice => choice.Name).ThenBy(choice => choice.Id)
                    .Select(choice => new OptionChoiceResponse(
                        choice.Id, choice.Name, choice.PriceDeltaInCents, choice.IsAvailable))
                    .ToList()))
            .ToList());

    /// <summary>Flags as a list of names, e.g. ["Vegetarian", "GlutenFree"], easy to decode on any client.</summary>
    public static IReadOnlyList<string> DietaryNames(DietaryFlags flags) =>
        Enum.GetValues<DietaryFlags>()
            .Where(flag => flag != DietaryFlags.None && flags.HasFlag(flag))
            .Select(flag => flag.ToString())
            .ToList();
}
