using Warhammer.Models.Enums;

namespace Warhammer.Models.Domain;

/// <summary>
/// The models one player owns, entered against one game system. Entries may come from any number
/// of factions. Army lists are checked against it by <see cref="Services.CollectionMatcher"/>.
/// </summary>
public sealed class Collection
{
    public string Name { get; set; } = "My collection";

    /// <summary>The game system the entries were set up in; their option picks are indices into its data.</summary>
    public required string System { get; init; }

    public List<CollectionEntry> Entries { get; } = new();
}

/// <summary>
/// One group of owned models: a unit set up exactly as the Builder sets one up, plus which of its
/// choices the owner has fixed and a free-text note. Choices that are not pinned count as any.
/// </summary>
public sealed class CollectionEntry
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public required FactionKey Faction { get; init; }

    /// <summary>The unit's setup, in the Builder's own form. Only its physical choices are read.</summary>
    public required UnitConfiguration Configuration { get; init; }

    public CollectionPins Pins { get; init; } = new();

    public string Note { get; set; } = "";

    /// <summary>
    /// Whether this model is built to carry the Battle Standard. Read from the Builder's own BSB
    /// toggle, so the editor needs no extra control. Unlike a pin, unset means it cannot.
    /// </summary>
    public bool CanBeBattleStandardBearer => Configuration.Loadout.IsBattleStandardBearer;

    /// <summary>
    /// The pinned choices in words, for the entry's row: "Mount: Cold One", "Standard",
    /// "no Musician". Empty when nothing is pinned, which means the entry counts as any setup.
    /// </summary>
    /// <returns>One phrase per pin, option groups first in book order, then the command models.</returns>
    public IReadOnlyList<string> DescribePins()
    {
        List<string> phrases = new();
        IReadOnlyList<Json.UnitOption> options = Configuration.ResolvedUnit.Options;
        foreach (int optionIndex in Pins.OptionIndices.Order())
        {
            string label = optionIndex < options.Count ? OptionLayout.LabelFor(options[optionIndex]) : "Option";
            phrases.Add($"{label}: {Configuration.DescribeChoicesIn(optionIndex)}");
        }

        AddCommandPhrase(phrases, Pins.Champion, Configuration.HasChampion, "Leader");
        AddCommandPhrase(phrases, Pins.Musician, Configuration.HasMusician, "Musician");
        AddCommandPhrase(phrases, Pins.StandardBearer, Configuration.HasStandardBearer, "Standard");
        if (Pins.CommandUpgrades)
        {
            phrases.Add("command gear as set");
        }

        return phrases;
    }

    private static void AddCommandPhrase(List<string> phrases, bool pinned, bool present, string role)
    {
        if (!pinned)
        {
            return;
        }

        phrases.Add(present ? role : $"no {role}");
    }
}

/// <summary>
/// The choices on a <see cref="CollectionEntry"/> the owner has fixed. A pinned choice must match
/// the list unit exactly; an unpinned one matches anything.
/// </summary>
public sealed class CollectionPins
{
    /// <summary>Indices into the unit's options (equipment, mount and upgrade groups) whose picks are fixed.</summary>
    public HashSet<int> OptionIndices { get; } = new();

    public bool Champion { get; set; }

    public bool Musician { get; set; }

    public bool StandardBearer { get; set; }

    /// <summary>The command models' own gear (a Leader's long rifle), fixed as one group.</summary>
    public bool CommandUpgrades { get; set; }

    /// <summary>How many choices are pinned; entries with more are used first, where only they fit.</summary>
    public int Count =>
        OptionIndices.Count
        + (Champion ? 1 : 0)
        + (Musician ? 1 : 0)
        + (StandardBearer ? 1 : 0)
        + (CommandUpgrades ? 1 : 0);
}
