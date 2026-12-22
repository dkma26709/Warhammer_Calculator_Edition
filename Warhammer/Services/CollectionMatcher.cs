using Warhammer.Models.Domain;
using Warhammer.Models.Enums;

namespace Warhammer.Services;

/// <summary>
/// Checks an army list against a collection: shares the collection's models out across the
/// list's units and reports, per unit, what it received and what it is short.
/// </summary>
/// <remarks>
/// The units with the fewest compatible entries are filled first, each from its most-pinned
/// entries first. When what a unit needs is taken, a model already given to another unit is moved
/// to a different entry that also fits it, as far as that takes (augmenting paths, as in maximum
/// bipartite matching). So a unit is short only when no way of sharing the models would fill it
/// without leaving a unit filled before it short, and the order of the collection never decides
/// whether the list can be built.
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

        List<UnitDraw> unitDraws = new();
        foreach (DemandCandidates demand in hardestFirst)
        {
            unitDraws.Add(DrawModels(demand));
        }

        // Models move between entries until the last unit is filled, so coverage is read only now.
        List<UnitCoverage> coverageInListOrder = unitDraws
            .OrderBy(unitDraw => unitDraw.Demand.ListIndex)
            .Select(unitDraw => CoverageOf(unitDraw, supplies))
            .ToList();

        return new CollectionCheckResult { Units = coverageInListOrder };
    }

    private static List<EntrySupply> CompatibleSupplies(UnitConfiguration listUnit, List<EntrySupply> supplies)
    {
        IEnumerable<EntrySupply> compatible = supplies.Where(supply => FirstMismatch(supply.Entry, listUnit) is null);
        return compatible
            .OrderByDescending(supply => supply.Entry.Pins.Count)
            .ToList();
    }

    /// <summary>
    /// Draws the unit's models, its command models first: each is a physical model of the unit, so
    /// it comes from an entry that has one to give and counts towards the unit's size.
    /// </summary>
    private static UnitDraw DrawModels(DemandCandidates demand)
    {
        UnitConfiguration listUnit = demand.ListUnit;
        int modelsNeeded = listUnit.PhysicalModelCount();
        UnitDraw unitDraw = new(demand, modelsNeeded);

        foreach (CommandRole role in RolesNeeded(listUnit))
        {
            // A unit smaller than its command group (one model with a full command) is all
            // command; its size, not its roles, is what it draws.
            if (unitDraw.Models.Count >= modelsNeeded)
            {
                break;
            }

            DrawnModel commandModel = new(demand, role);
            if (!TryDraw(commandModel, new VisitedSupplies()))
            {
                unitDraw.RolesMissing.Add(role);
                continue;
            }

            unitDraw.Models.Add(commandModel);
        }

        while (unitDraw.Models.Count < modelsNeeded)
        {
            // The rank and file are interchangeable, so once one cannot be drawn none can.
            DrawnModel rankAndFileModel = new(demand, role: null);
            if (!TryDraw(rankAndFileModel, new VisitedSupplies()))
            {
                break;
            }

            unitDraw.Models.Add(rankAndFileModel);
        }

        return unitDraw;
    }

    /// <summary>
    /// Gives <paramref name="model"/> a place in one of its unit's compatible entries: a free one
    /// if there is any, otherwise one freed by moving a model already drawn to another entry.
    /// </summary>
    /// <param name="model">The model to place.</param>
    /// <param name="visited">What this search has already tried to free, so it ends.</param>
    /// <returns>Whether it was placed. When not, every model is where it was.</returns>
    private static bool TryDraw(DrawnModel model, VisitedSupplies visited)
    {
        if (!visited.Models.Add(model))
        {
            return false;
        }

        List<EntrySupply> suppliers = model.Demand.Candidates
            .Where(supply => model.Role is not { } role || supply.CanGive(role, model.Demand.ListUnit))
            .ToList();

        EntrySupply? freeSupply = suppliers.FirstOrDefault(supply => supply.HasRoomFor(model.Role));
        if (freeSupply is not null)
        {
            freeSupply.Drawn.Add(model);
            return true;
        }

        foreach (EntrySupply supply in suppliers)
        {
            foreach (DrawnModel occupant in OccupantsInTheWay(model, supply, visited))
            {
                if (!TryDraw(occupant, visited))
                {
                    continue;
                }

                supply.Drawn.Remove(occupant);
                supply.Drawn.Add(model);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The models any one of which would make way for <paramref name="model"/> by leaving
    /// <paramref name="supply"/>: the holder of the same command model, or, with that free but no
    /// model left, any of them. Empty when this search has been here before.
    /// </summary>
    private static List<DrawnModel> OccupantsInTheWay(DrawnModel model, EntrySupply supply, VisitedSupplies visited)
    {
        DrawnModel? roleHolder = model.Role is { } role ? supply.HolderOf(role) : null;
        if (roleHolder is not null)
        {
            return visited.CommandModels.Add((supply, roleHolder.Role!.Value)) ? [roleHolder] : [];
        }

        return visited.Entries.Add(supply) ? supply.Drawn.ToList() : [];
    }

    private static UnitCoverage CoverageOf(UnitDraw unitDraw, List<EntrySupply> supplies)
    {
        UnitConfiguration listUnit = unitDraw.Demand.ListUnit;
        int modelsSupplied = unitDraw.Models.Count;
        List<string> shortfalls = unitDraw.RolesMissing
            .Select(role => $"needs a {RoleName(role)}")
            .ToList();
        if (modelsSupplied < unitDraw.ModelsNeeded)
        {
            shortfalls.Add(ShortOfModelsReason(unitDraw.Demand, unitDraw.ModelsNeeded, modelsSupplied, supplies));
        }

        List<CoverageDraw> draws = unitDraw.Demand.Candidates
            .Select(supply => new CoverageDraw(supply.Entry, supply.Drawn.Count(model => model.Demand == unitDraw.Demand)))
            .Where(draw => draw.Models > 0)
            .ToList();

        return new UnitCoverage
        {
            ListUnit = listUnit,
            ModelsNeeded = unitDraw.ModelsNeeded,
            ModelsSupplied = modelsSupplied,
            Draws = draws,
            Shortfalls = shortfalls,
        };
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
        int fittingModelsOwned = demand.Candidates.Sum(supply => supply.Entry.Configuration.PhysicalModelCount());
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

    /// <summary>One physical model given to a list unit; a null role is rank and file.</summary>
    private sealed class DrawnModel
    {
        public DrawnModel(DemandCandidates demand, CommandRole? role)
        {
            Demand = demand;
            Role = role;
        }

        public DemandCandidates Demand { get; }

        public CommandRole? Role { get; }
    }

    /// <summary>What one list unit has been given, and the command models no entry could give it.</summary>
    private sealed class UnitDraw
    {
        public UnitDraw(DemandCandidates demand, int modelsNeeded)
        {
            Demand = demand;
            ModelsNeeded = modelsNeeded;
        }

        public DemandCandidates Demand { get; }

        public int ModelsNeeded { get; }

        public List<DrawnModel> Models { get; } = new();

        public List<CommandRole> RolesMissing { get; } = new();
    }

    /// <summary>What one search has already tried: models to move, entries and command models to free.</summary>
    private sealed class VisitedSupplies
    {
        public HashSet<DrawnModel> Models { get; } = new();

        public HashSet<EntrySupply> Entries { get; } = new();

        public HashSet<(EntrySupply Supply, CommandRole Role)> CommandModels { get; } = new();
    }

    /// <summary>An entry and the models drawn from it so far.</summary>
    private sealed class EntrySupply
    {
        private readonly int _modelsOwned;

        public EntrySupply(CollectionEntry entry)
        {
            Entry = entry;
            _modelsOwned = entry.Configuration.PhysicalModelCount();
        }

        public CollectionEntry Entry { get; }

        public List<DrawnModel> Drawn { get; } = new();

        public int RemainingModels => _modelsOwned - Drawn.Count;

        public DrawnModel? HolderOf(CommandRole role)
        {
            return Drawn.FirstOrDefault(model => model.Role == role);
        }

        public bool HasRoomFor(CommandRole? role)
        {
            return RemainingModels > 0 && (role is null || HolderOf(role.Value) is null);
        }

        /// <summary>
        /// Whether the entry has a model for <paramref name="role"/> as <paramref name="listUnit"/>
        /// wants it, free or not. An unpinned flag counts as present: unpinned means any. Pinned
        /// command gear binds only the command models, never the rank and file.
        /// </summary>
        public bool CanGive(CommandRole role, UnitConfiguration listUnit)
        {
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
    }
}
