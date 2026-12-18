using Warhammer.Models.Domain;
using Warhammer.Models.Enums;

namespace Warhammer.Services;

/// <summary>
/// Checks an army list against a collection: shares the collection's models out across the
/// list's units and reports, per unit, what it received and what it is short.
/// </summary>
/// <remarks>
/// The sharing is greedy. The units with the fewest compatible entries go first, and each draws
/// from its most-pinned entries first, so specific models go where only they fit and the "any"
/// entries are kept for the gaps. Greedy can miss a split an exact (max-flow) allocation would
/// find; with the handful of entries a real list draws on, the simple pass is preferred.
/// </remarks>
public class CollectionMatcher
{
    /// <summary>Checks <paramref name="list"/> against the entries of <paramref name="collection"/> in the list's faction.</summary>
    /// <param name="list">The army list to field.</param>
    /// <param name="collection">The models available.</param>
    /// <returns>One coverage line per list unit, in list order.</returns>
    public CollectionCheckResult Check(ArmyList list, Collection collection)
    {
        List<EntrySupply> supplies = collection.Entries
            .Where(entry => entry.Faction == list.Faction)
            .Select(entry => new EntrySupply(entry))
            .ToList();

        List<DemandCandidates> demands = list.Units
            .Select((listUnit, listIndex) => new DemandCandidates(listUnit, listIndex, CompatibleSupplies(listUnit, supplies)))
            .ToList();

        IEnumerable<DemandCandidates> hardestFirst = demands
            .OrderBy(demand => demand.Candidates.Count)
            .ThenBy(demand => demand.ListIndex);

        UnitCoverage[] coverageInListOrder = new UnitCoverage[demands.Count];
        foreach (DemandCandidates demand in hardestFirst)
        {
            coverageInListOrder[demand.ListIndex] = Allocate(demand, supplies);
        }

        return new CollectionCheckResult { Units = coverageInListOrder };
    }

    private static List<EntrySupply> CompatibleSupplies(UnitConfiguration listUnit, List<EntrySupply> supplies)
    {
        IEnumerable<EntrySupply> compatible = supplies.Where(supply => FirstMismatch(supply.Entry, listUnit) is null);
        return compatible
            .OrderByDescending(supply => supply.Entry.Pins.Count)
            .ToList();
    }

    private static UnitCoverage Allocate(DemandCandidates demand, List<EntrySupply> supplies)
    {
        UnitConfiguration listUnit = demand.ListUnit;
        int modelsNeeded = ModelsIn(listUnit);
        List<CoverageDraw> draws = new();
        List<string> shortfalls = new();
        int modelsSupplied = 0;

        // Command models are physical models of the unit, so each one is drawn first, from an
        // entry that has one free, and counts towards the unit's size.
        foreach (CommandRole role in RolesNeeded(listUnit))
        {
            EntrySupply? supplyWithRole = demand.Candidates
                .FirstOrDefault(supply => supply.RemainingModels > 0 && supply.HasFree(role, listUnit));
            if (supplyWithRole is null)
            {
                shortfalls.Add($"needs a {RoleName(role)}");
                continue;
            }

            supplyWithRole.Use(role);
            supplyWithRole.RemainingModels--;
            modelsSupplied++;
            AddDraw(draws, supplyWithRole.Entry, 1);
        }

        foreach (EntrySupply supply in demand.Candidates)
        {
            int modelsStillNeeded = modelsNeeded - modelsSupplied;
            if (modelsStillNeeded <= 0)
            {
                break;
            }

            int modelsTaken = Math.Min(modelsStillNeeded, supply.RemainingModels);
            if (modelsTaken == 0)
            {
                continue;
            }

            supply.RemainingModels -= modelsTaken;
            modelsSupplied += modelsTaken;
            AddDraw(draws, supply.Entry, modelsTaken);
        }

        if (modelsSupplied < modelsNeeded)
        {
            shortfalls.Add(ShortOfModelsReason(demand, modelsNeeded, modelsSupplied, supplies));
        }

        return new UnitCoverage
        {
            ListUnit = listUnit,
            ModelsNeeded = modelsNeeded,
            ModelsSupplied = modelsSupplied,
            Draws = draws,
            Shortfalls = shortfalls,
        };
    }

    private static void AddDraw(List<CoverageDraw> draws, CollectionEntry entry, int models)
    {
        int existingIndex = draws.FindIndex(draw => draw.Entry == entry);
        if (existingIndex < 0)
        {
            draws.Add(new CoverageDraw(entry, models));
            return;
        }

        draws[existingIndex] = draws[existingIndex] with { Models = draws[existingIndex].Models + models };
    }

    /// <summary>
    /// The models a unit stands for. A character is one model however it is mounted or what its
    /// count says; anything else is its model count.
    /// </summary>
    private static int ModelsIn(UnitConfiguration configuration)
    {
        bool isCharacter = configuration.ResolvedUnit.Category.IsCharacterCategory()
            || configuration.TroopType.IsCharacter;
        return isCharacter ? 1 : configuration.ModelCount;
    }

    private static IEnumerable<CommandRole> RolesNeeded(UnitConfiguration listUnit)
    {
        if (listUnit.HasChampion)
        {
            yield return CommandRole.Champion;
        }

        if (listUnit.HasStandardBearer)
        {
            yield return CommandRole.StandardBearer;
        }

        if (listUnit.HasMusician)
        {
            yield return CommandRole.Musician;
        }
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

    /// <summary>
    /// The reason a list unit ends short: none owned at all, too few owned that fit (and how many
    /// of those other units took), what keeps the other owned ones out, or that enough fit but
    /// other units in the list took them.
    /// </summary>
    private static string ShortOfModelsReason(
        DemandCandidates demand,
        int modelsNeeded,
        int modelsSupplied,
        List<EntrySupply> supplies)
    {
        UnitConfiguration listUnit = demand.ListUnit;
        int modelsShort = modelsNeeded - modelsSupplied;
        List<CollectionEntry> sameUnitEntries = supplies
            .Select(supply => supply.Entry)
            .Where(entry => IsSameUnit(entry, listUnit))
            .ToList();

        string shortText = $"{modelsShort} model{(modelsShort == 1 ? "" : "s")} short";
        if (sameUnitEntries.Count == 0)
        {
            return $"{shortText}: none in the collection";
        }

        // The candidates are exactly the entries that fit, and this unit drew only from them, so
        // whatever of theirs is neither drawn here nor still free went to other units.
        int fittingModelsOwned = demand.Candidates.Sum(supply => ModelsIn(supply.Entry.Configuration));
        int fittingModelsFree = demand.Candidates.Sum(supply => supply.RemainingModels);
        int usedByOtherUnits = fittingModelsOwned - modelsSupplied - fittingModelsFree;
        List<string> reasons = sameUnitEntries
            .Select(entry => FirstMismatch(entry, listUnit))
            .OfType<string>()
            .Distinct()
            .ToList();

        if (fittingModelsOwned >= modelsNeeded)
        {
            reasons.Add("the rest are used by other units");
        }
        else if (usedByOtherUnits > 0)
        {
            string usedText = usedByOtherUnits == 1 ? "1 of them is" : $"{usedByOtherUnits} of them are";
            reasons.Insert(0, $"only {fittingModelsOwned} owned that fit, and {usedText} used by other units");
        }
        else if (fittingModelsOwned > 0)
        {
            reasons.Insert(0, $"only {fittingModelsOwned} owned that fit");
        }

        return $"{shortText}: {string.Join("; ", reasons)}";
    }

    private static bool IsSameUnit(CollectionEntry entry, UnitConfiguration listUnit)
    {
        return string.Equals(entry.Configuration.ResolvedUnit.Name, listUnit.ResolvedUnit.Name, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Null when the entry can supply the list unit; otherwise the first reason it cannot, in words.</summary>
    private static string? FirstMismatch(CollectionEntry entry, UnitConfiguration listUnit)
    {
        if (!IsSameUnit(entry, listUnit))
        {
            return "a different unit";
        }

        if (listUnit.Loadout.IsBattleStandardBearer && !entry.CanBeBattleStandardBearer)
        {
            return "needs a model that can carry the Battle Standard";
        }

        UnitConfiguration owned = entry.Configuration;
        foreach (int optionIndex in entry.Pins.OptionIndices.Order())
        {
            List<int> ownedChoices = owned.SelectedChoicesIn(optionIndex).Order().ToList();
            List<int> neededChoices = listUnit.SelectedChoicesIn(optionIndex).Order().ToList();
            if (ownedChoices.SequenceEqual(neededChoices))
            {
                continue;
            }

            string needed = listUnit.DescribeChoicesIn(optionIndex);
            string pinned = owned.DescribeChoicesIn(optionIndex);
            string pinnedModels = owned.ModelCount == 1 ? "1 is" : $"{owned.ModelCount} are";
            return $"needs {needed}, but {pinnedModels} pinned to {pinned}";
        }

        return null;
    }

    private sealed record DemandCandidates(UnitConfiguration ListUnit, int ListIndex, List<EntrySupply> Candidates);

    /// <summary>An entry's models and command models still free while the list is shared out.</summary>
    private sealed class EntrySupply
    {
        private readonly HashSet<CommandRole> _rolesUsed = new();

        public EntrySupply(CollectionEntry entry)
        {
            Entry = entry;
            RemainingModels = ModelsIn(entry.Configuration);
        }

        public CollectionEntry Entry { get; }

        public int RemainingModels { get; set; }

        /// <summary>
        /// Whether the entry still has a free model for <paramref name="role"/> as
        /// <paramref name="listUnit"/> wants it. An unpinned flag counts as present: unpinned means
        /// any. Pinned command gear binds only the command models, never the rank and file.
        /// </summary>
        public bool HasFree(CommandRole role, UnitConfiguration listUnit)
        {
            if (_rolesUsed.Contains(role))
            {
                return false;
            }

            UnitConfiguration owned = Entry.Configuration;
            CollectionPins pins = Entry.Pins;
            bool present = role switch
            {
                CommandRole.Champion => !pins.Champion || owned.HasChampion,
                CommandRole.StandardBearer => !pins.StandardBearer || owned.HasStandardBearer,
                CommandRole.Musician => !pins.Musician || owned.HasMusician,
                _ => false,
            };
            if (!present)
            {
                return false;
            }

            return !pins.CommandUpgrades || GearOf(owned, role).SetEquals(GearOf(listUnit, role));
        }

        private static HashSet<string> GearOf(UnitConfiguration configuration, CommandRole role)
        {
            IEnumerable<string> names = configuration.TakenCommandUpgrades
                .Where(upgrade => upgrade.Role == role)
                .Select(upgrade => upgrade.Name);
            return names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        public void Use(CommandRole role)
        {
            _rolesUsed.Add(role);
        }
    }
}
