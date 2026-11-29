namespace B2BShop.Api.Models;

/// <summary>Outcome of validating a set of chosen option choices for a product.</summary>
public abstract record SelectionResult
{
    public abstract string Message { get; }

    public sealed record Valid(IReadOnlyList<OptionChoice> Choices) : SelectionResult
    {
        public override string Message => "Valid.";
    }

    public sealed record ProductUnavailable(string ProductName) : SelectionResult
    {
        public override string Message => $"'{ProductName}' is currently not available.";
    }

    public sealed record DuplicateChoice(int ChoiceId) : SelectionResult
    {
        public override string Message => $"Choice {ChoiceId} was selected more than once.";
    }

    public sealed record UnknownChoice(int ChoiceId) : SelectionResult
    {
        public override string Message => $"Choice {ChoiceId} does not belong to this product.";
    }

    public sealed record ChoiceUnavailable(int ChoiceId, string ChoiceName) : SelectionResult
    {
        public override string Message => $"'{ChoiceName}' is currently not available.";
    }

    public sealed record TooFewChoices(int GroupId, string GroupName, int MinSelections) : SelectionResult
    {
        public override string Message => $"'{GroupName}' needs at least {MinSelections} choice(s).";
    }

    public sealed record TooManyChoices(int GroupId, string GroupName, int MaxSelections) : SelectionResult
    {
        public override string Message => $"'{GroupName}' allows at most {MaxSelections} choice(s).";
    }
}

public static class OptionSelection
{
    /// <summary>
    /// Validates chosen choice IDs against a product with its option groups and choices loaded.
    /// The checks run in a fixed order, so the same input always yields the same result:
    /// product availability, duplicates, unknown choices, unavailable choices, then the groups
    /// in their sort order (then ID), each checked for too few and too many choices.
    /// </summary>
    public static SelectionResult Validate(Product product, IReadOnlyCollection<int> choiceIds)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(choiceIds);

        if (!product.IsAvailable)
        {
            return new SelectionResult.ProductUnavailable(product.Name);
        }

        var seen = new HashSet<int>();
        foreach (var choiceId in choiceIds)
        {
            if (!seen.Add(choiceId))
            {
                return new SelectionResult.DuplicateChoice(choiceId);
            }
        }

        var choicesById = product.OptionGroups
            .SelectMany(group => group.Choices)
            .ToDictionary(choice => choice.Id);

        var chosen = new List<OptionChoice>();
        foreach (var choiceId in choiceIds.Order())
        {
            if (!choicesById.TryGetValue(choiceId, out var choice))
            {
                return new SelectionResult.UnknownChoice(choiceId);
            }

            chosen.Add(choice);
        }

        foreach (var choice in chosen)
        {
            if (!choice.IsAvailable)
            {
                return new SelectionResult.ChoiceUnavailable(choice.Id, choice.Name);
            }
        }

        foreach (var group in product.OptionGroups.OrderBy(group => group.SortOrder).ThenBy(group => group.Id))
        {
            var count = chosen.Count(choice => group.Choices.Contains(choice));
            if (count < group.MinSelections)
            {
                return new SelectionResult.TooFewChoices(group.Id, group.Name, group.MinSelections);
            }

            if (count > group.MaxSelections)
            {
                return new SelectionResult.TooManyChoices(group.Id, group.Name, group.MaxSelections);
            }
        }

        return new SelectionResult.Valid(chosen);
    }
}
