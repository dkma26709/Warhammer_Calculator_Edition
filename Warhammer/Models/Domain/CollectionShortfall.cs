using Warhammer.Models.Enums;

namespace Warhammer.Models.Domain;

/// <summary>
/// Why a list unit is not covered by a collection, as data. <see cref="ShortfallText"/> puts it in
/// words.
/// </summary>
public abstract record CollectionShortfall;

/// <summary>No entry the unit can use has a free <paramref name="Role"/> model.</summary>
public sealed record MissingCommandModel(CommandRole Role) : CollectionShortfall;

/// <summary>
/// The unit ends <paramref name="Count"/> models short, for the <paramref name="Reasons"/> given,
/// in the order a player should read them. Equality compares the list by reference, so tests
/// compare <see cref="Count"/> and the reasons apart.
/// </summary>
public sealed record ModelsShort(int Count, IReadOnlyList<ShortReason> Reasons) : CollectionShortfall;

/// <summary>One reason a unit ends short of models.</summary>
public abstract record ShortReason;

/// <summary>The collection has no entry of this unit at all.</summary>
public sealed record NoneInCollection : ShortReason;

/// <summary>Fewer models fit than the unit needs.</summary>
public sealed record TooFewFit : ShortReason
{
    /// <summary>Owned models that fit the unit, in all.</summary>
    public required int ModelsThatFit { get; init; }

    /// <summary>Of those, the ones other units in the list drew.</summary>
    public required int UsedByOtherUnits { get; init; }
}

/// <summary>Enough models fit, but other units in the list drew them first.</summary>
public sealed record TakenByOtherUnits : ShortReason;

/// <summary>The list unit is the Battle Standard Bearer and an entry is not marked as able to be.</summary>
public sealed record CannotCarryBattleStandard : ShortReason;

/// <summary>An entry of the same unit is pinned to a different choice than the list unit takes.</summary>
public sealed record PinnedDifferently : ShortReason
{
    /// <summary>Index of the option the two differ in.</summary>
    public required int OptionIndex { get; init; }

    /// <summary>What the list unit takes in that option.</summary>
    public required string Needed { get; init; }

    /// <summary>What the entry is pinned to there.</summary>
    public required string Pinned { get; init; }

    /// <summary>How many models the entry holds.</summary>
    public required int ModelsPinned { get; init; }
}

/// <summary>The words a player reads for a <see cref="CollectionShortfall"/>.</summary>
public static class ShortfallText
{
    /// <summary>A shortfall in words: "needs a musician", "4 models short: only 16 owned that fit".</summary>
    /// <param name="shortfall">The shortfall to describe.</param>
    /// <returns>One line, without a closing full stop.</returns>
    public static string Describe(CollectionShortfall shortfall)
    {
        return shortfall switch
        {
            MissingCommandModel missing => $"needs a {RoleName(missing.Role)}",
            ModelsShort modelsShort => $"{Plural(modelsShort.Count, "model")} short: {string.Join("; ", modelsShort.Reasons.Select(Describe))}",
            _ => throw new ArgumentOutOfRangeException(nameof(shortfall), shortfall, "No wording for this shortfall."),
        };
    }

    /// <summary>One reason in words, as it reads after "N models short:".</summary>
    /// <param name="reason">The reason to describe.</param>
    /// <returns>The phrase.</returns>
    public static string Describe(ShortReason reason)
    {
        return reason switch
        {
            NoneInCollection => "none in the collection",
            TooFewFit { UsedByOtherUnits: 0 } tooFew => $"only {tooFew.ModelsThatFit} owned that fit",
            TooFewFit tooFew => $"only {tooFew.ModelsThatFit} owned that fit, and {CountOfThem(tooFew.UsedByOtherUnits)} used by other units",
            TakenByOtherUnits => "the rest are used by other units",
            CannotCarryBattleStandard => "needs a model that can carry the Battle Standard",
            PinnedDifferently pinned => $"needs {pinned.Needed}, but {CountIs(pinned.ModelsPinned)} pinned to {pinned.Pinned}",
            _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "No wording for this reason."),
        };
    }

    private static string RoleName(CommandRole role)
    {
        return role switch
        {
            CommandRole.Champion => "Leader",
            CommandRole.StandardBearer => "standard bearer",
            CommandRole.Musician => "musician",
            _ => role.ToString(),
        };
    }

    /// <summary>"1 of them is" or "10 of them are".</summary>
    private static string CountOfThem(int count)
    {
        return count == 1 ? "1 of them is" : $"{count} of them are";
    }

    /// <summary>"1 is" or "20 are".</summary>
    private static string CountIs(int count)
    {
        return count == 1 ? "1 is" : $"{count} are";
    }

    private static string Plural(int count, string noun)
    {
        return $"{count} {noun}{(count == 1 ? "" : "s")}";
    }
}
