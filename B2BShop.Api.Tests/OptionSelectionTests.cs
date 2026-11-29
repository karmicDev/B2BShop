using B2BShop.Api.Models;

namespace B2BShop.Api.Tests;

public class OptionSelectionTests
{
    // Pizza with "Size" (exactly 1: Small=1, Medium=2, Large=3) and "Extras" (up to 3: 11..14).
    private static (Product Pizza, OptionGroup Size, OptionGroup Extras) Pizza()
    {
        var pizza = TestData.Product(name: "Margherita");
        pizza.Id = 100;

        var size = pizza.AddOptionGroup("Size", 1, 1, sortOrder: 1);
        size.Id = 10;
        size.AddChoice("Small", -100).Id = 1;
        size.AddChoice("Medium").Id = 2;
        size.AddChoice("Large", 300).Id = 3;

        var extras = pizza.AddOptionGroup("Extras", 0, 3, sortOrder: 2);
        extras.Id = 20;
        extras.AddChoice("Cheese", 150).Id = 11;
        extras.AddChoice("Mushrooms", 100).Id = 12;
        extras.AddChoice("Olives", 100).Id = 13;
        extras.AddChoice("Basil").Id = 14;

        return (pizza, size, extras);
    }

    [Fact]
    public void ProductWithoutGroups_EmptySelectionIsValid()
    {
        var water = TestData.Product(name: "Water");

        var result = OptionSelection.Validate(water, []);

        Assert.Empty(Assert.IsType<SelectionResult.Valid>(result).Choices);
    }

    [Fact]
    public void ProductWithoutGroups_AnyChoiceIsUnknown()
    {
        var water = TestData.Product(name: "Water");

        var result = OptionSelection.Validate(water, [7]);

        Assert.Equal(7, Assert.IsType<SelectionResult.UnknownChoice>(result).ChoiceId);
    }

    [Fact]
    public void ExactlyOne_NoneIsTooFew()
    {
        var (pizza, _, _) = Pizza();

        var result = OptionSelection.Validate(pizza, []);

        var tooFew = Assert.IsType<SelectionResult.TooFewChoices>(result);
        Assert.Equal("Size", tooFew.GroupName);
        Assert.Equal(1, tooFew.MinSelections);
    }

    [Fact]
    public void ExactlyOne_OneIsValid()
    {
        var (pizza, _, _) = Pizza();

        var result = OptionSelection.Validate(pizza, [2]);

        Assert.Equal(["Medium"], Assert.IsType<SelectionResult.Valid>(result).Choices.Select(c => c.Name));
    }

    [Fact]
    public void ExactlyOne_TwoIsTooMany()
    {
        var (pizza, _, _) = Pizza();

        var result = OptionSelection.Validate(pizza, [1, 3]);

        Assert.Equal("Size", Assert.IsType<SelectionResult.TooManyChoices>(result).GroupName);
    }

    [Theory]
    [InlineData(new int[0])]
    [InlineData(new[] { 11 })]
    [InlineData(new[] { 11, 12 })]
    [InlineData(new[] { 11, 12, 13 })]
    public void UpToThree_ZeroToThreeAreValid(int[] extras)
    {
        var (pizza, _, _) = Pizza();

        var result = OptionSelection.Validate(pizza, [2, .. extras]);

        Assert.IsType<SelectionResult.Valid>(result);
    }

    [Fact]
    public void UpToThree_FourIsTooMany()
    {
        var (pizza, _, _) = Pizza();

        var result = OptionSelection.Validate(pizza, [2, 11, 12, 13, 14]);

        var tooMany = Assert.IsType<SelectionResult.TooManyChoices>(result);
        Assert.Equal("Extras", tooMany.GroupName);
        Assert.Equal(3, tooMany.MaxSelections);
    }

    [Fact]
    public void ChoiceOfAnotherProduct_IsUnknown()
    {
        var (pizza, _, _) = Pizza();
        var salad = TestData.Product(name: "Salad");
        salad.AddOptionGroup("Dressing", 1, 1).AddChoice("Balsamico").Id = 99;

        var result = OptionSelection.Validate(pizza, [2, 99]);

        Assert.Equal(99, Assert.IsType<SelectionResult.UnknownChoice>(result).ChoiceId);
    }

    [Fact]
    public void SameChoiceTwice_IsDuplicate()
    {
        var (pizza, _, _) = Pizza();

        var result = OptionSelection.Validate(pizza, [2, 11, 11]);

        Assert.Equal(11, Assert.IsType<SelectionResult.DuplicateChoice>(result).ChoiceId);
    }

    [Fact]
    public void UnavailableChoice_IsRejected()
    {
        var (pizza, _, extras) = Pizza();
        extras.Choices.Single(c => c.Id == 12).SetAvailability(false);

        var result = OptionSelection.Validate(pizza, [2, 12]);

        Assert.Equal("Mushrooms", Assert.IsType<SelectionResult.ChoiceUnavailable>(result).ChoiceName);
    }

    [Fact]
    public void UnavailableProduct_IsRejectedFirst()
    {
        var (pizza, _, _) = Pizza();
        pizza.SetAvailability(false);

        // Also has a duplicate and an unknown choice: product availability wins (fixed order).
        var result = OptionSelection.Validate(pizza, [2, 2, 999]);

        Assert.IsType<SelectionResult.ProductUnavailable>(result);
    }

    [Fact]
    public void SeveralGroups_ErrorNamesTheFailingGroup()
    {
        var (pizza, _, _) = Pizza();

        // Size is fine, Extras has four: the error must name Extras, not Size.
        var tooMany = OptionSelection.Validate(pizza, [3, 11, 12, 13, 14]);
        Assert.Equal(20, Assert.IsType<SelectionResult.TooManyChoices>(tooMany).GroupId);

        // Extras is fine, Size is missing: the error must name Size.
        var tooFew = OptionSelection.Validate(pizza, [11]);
        Assert.Equal(10, Assert.IsType<SelectionResult.TooFewChoices>(tooFew).GroupId);
    }

    [Fact]
    public void OrderOfChoiceIds_DoesNotMatter()
    {
        var (pizza, _, _) = Pizza();

        var first = Assert.IsType<SelectionResult.Valid>(OptionSelection.Validate(pizza, [13, 2, 11]));
        var second = Assert.IsType<SelectionResult.Valid>(OptionSelection.Validate(pizza, [11, 13, 2]));

        Assert.Equal(first.Choices.Select(c => c.Id), second.Choices.Select(c => c.Id));
    }

    [Fact]
    public void Message_IsReadable()
    {
        var (pizza, _, _) = Pizza();

        var result = OptionSelection.Validate(pizza, [2, 11, 12, 13, 14]);

        Assert.Equal("'Extras' allows at most 3 choice(s).", result.Message);
    }
}
