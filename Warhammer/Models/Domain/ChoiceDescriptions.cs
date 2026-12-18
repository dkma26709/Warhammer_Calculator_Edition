using Warhammer.Models.Json;

namespace Warhammer.Models.Domain;

/// <summary>Option picks in words, for the collection page and the collection check's shortfalls.</summary>
public static class ChoiceDescriptions
{
    /// <summary>
    /// What a configuration has picked in one option group, in the editor's own spelling:
    /// "Pikes", "Cold One", "none". Several picks in a "choose any" group are joined with " &amp; ".
    /// </summary>
    /// <param name="configuration">The unit set up as the Builder sets one up.</param>
    /// <param name="optionIndex">The index into the unit's options.</param>
    /// <returns>The picks in words, or "none" when nothing is taken.</returns>
    public static string DescribeChoicesIn(this UnitConfiguration configuration, int optionIndex)
    {
        List<int> choiceIndices = configuration.SelectedChoicesIn(optionIndex).Order().ToList();
        if (choiceIndices.Count == 0)
        {
            return "none";
        }

        IReadOnlyList<UnitOption> options = configuration.ResolvedUnit.Options;
        if (optionIndex >= options.Count)
        {
            return "an option the unit no longer has";
        }

        UnitOption option = options[optionIndex];
        IEnumerable<string> names = choiceIndices.Select(choiceIndex => DescribeChoice(option, choiceIndex));
        return string.Join(" & ", names);
    }

    private static string DescribeChoice(UnitOption option, int choiceIndex)
    {
        if (option.Choices is { } choices && choiceIndex < choices.Count)
        {
            return OptionLayout.ChoiceName(choices[choiceIndex]);
        }

        if (option.SubOptions is { } subOptions && choiceIndex < subOptions.Count)
        {
            return OptionLayout.LabelFor(subOptions[choiceIndex]);
        }

        // A flat upgrade has no choices: taking it is the one pick, named by the option itself.
        return OptionLayout.LabelFor(option);
    }
}
