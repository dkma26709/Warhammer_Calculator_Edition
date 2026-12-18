using Warhammer.Models.Enums;

namespace Warhammer.Models.Domain;

/// <summary>
/// Why a list unit is not covered by a collection, as data. <see cref="ShortfallText"/> puts it in
/// words; anything else that reads a check (an API, another page) can use the fields.
/// </summary>
public abstract record CollectionShortfall;

/// <summary>No entry the unit can use has a free <paramref name="Role"/> model.</summary>
public sealed record MissingCommandModel(CommandRole Role) : CollectionShortfall;

/// <summary>
/// The unit ends <paramref name="Count"/> models short, for the <paramref name="Reasons"/> given,
/// in the order a player should read them.
/// </summary>
public sealed record ModelsShort(int Count, IReadOnlyList<ShortReason> Reasons) : CollectionShortfall;

/// <summary>One reason a unit ends short of models.</summary>
public abstract record ShortReason;

/// <summary>The collection has no entry of this unit at all.</summary>
public sealed record NoneInCollection : ShortReason;

/// <summary>
/// Fewer models fit than the unit needs: <paramref name="ModelsThatFit"/> in all, of which
/// <paramref name="UsedByOtherUnits"/> went to other units in the list.
/// </summary>
public sealed record TooFewFit(int ModelsThatFit, int UsedByOtherUnits) : ShortReason;

/// <summary>Enough models fit, but other units in the list drew them first.</summary>
public sealed record TakenByOtherUnits : ShortReason;

/// <summary>The list unit is the Battle Standard Bearer and an entry is not marked as able to be.</summary>
public sealed record CannotCarryBattleStandard : ShortReason;

/// <summary>
/// An entry of <paramref name="ModelsPinned"/> models is pinned to <paramref name="Pinned"/> in
/// option <paramref name="OptionIndex"/>, where the list unit takes <paramref name="Needed"/>.
/// </summary>
public sealed record PinnedDifferently(int OptionIndex, string Needed, string Pinned, int ModelsPinned) : ShortReason;

/// <summary>The words a player reads for a <see cref="CollectionShortfall"/>.</summary>
public static class ShortfallText
{
    /// <summary>A shortfall in words: "needs a musician", "4 models short: only 16 owned that fit".</summary>
    /// <param name="shortfall">The shortfall to describe.</param>
    /// <returns>One line, lower case first, without a closing full stop.</returns>
    public static string Describe(CollectionShortfall shortfall)
    {
        return shortfall switch
        {
            MissingCommandModel missing => $"needs a {RoleName(missing.Role)}",
            ModelsShort modelsShort => $"{Plural(modelsShort.Count, "model")} short: {string.Join("; ", modelsShort.Reasons.Select(Describe))}",
            _ => shortfall.ToString(),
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
            TooFewFit tooFew => $"only {tooFew.ModelsThatFit} owned that fit, and {(tooFew.UsedByOtherUnits == 1 ? "1 of them is" : $"{tooFew.UsedByOtherUnits} of them are")} used by other units",
            TakenByOtherUnits => "the rest are used by other units",
            CannotCarryBattleStandard => "needs a model that can carry the Battle Standard",
            PinnedDifferently pinned => $"needs {pinned.Needed}, but {(pinned.ModelsPinned == 1 ? "1 is" : $"{pinned.ModelsPinned} are")} pinned to {pinned.Pinned}",
            _ => reason.ToString(),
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

    private static string Plural(int count, string noun)
    {
        return $"{count} {noun}{(count == 1 ? "" : "s")}";
    }
}
