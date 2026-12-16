using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;

namespace Warhammer.Services;

/// <summary>
/// Loads JSON data, resolves all domain objects (weapons, armour, units), caches results.
/// Composes <see cref="CoreRulesService"/> and <see cref="FactionDataService"/> internally.
/// </summary>
public class GameDataRepository : IGameDataRepository
{
    private readonly CoreRulesService _coreRules;
    private readonly FactionDataService _factionData;
    private readonly GameSystemService _system;

    private Dictionary<CloseCombatWeaponKey, Weapon>? _weapons;
    private Dictionary<ArmourKey, Armour>? _armour;
    private IReadOnlyList<FactionKey>? _factions;
    private readonly Dictionary<FactionKey, IReadOnlyList<Unit>> _unitCache = new();
    private IReadOnlyList<MagicItemEntry>? _commonMagicItems;
    private CompositionRules? _composition;
    private Dictionary<BaseTroopType, TroopTypeRules>? _troopTypes;

    public GameDataRepository(CoreRulesService coreRules, FactionDataService factionData, GameSystemService system)
    {
        _coreRules = coreRules;
        _factionData = factionData;
        _system = system;
    }

    // ─── Initialisation ──────────────────────────────────────────

    private Task? _loading;

    /// <summary>
    /// One load however many callers ask at once: a page and the faction pickers on it all
    /// await it as they render, and would otherwise each fetch the files. A failed load is not
    /// kept, so the next call tries again.
    /// </summary>
    public Task EnsureLoadedAsync()
    {
        if (_loading is null || _loading.IsFaulted || _loading.IsCanceled)
            _loading = LoadAsync();
        return _loading;
    }

    private async Task LoadAsync()
    {
        await _coreRules.EnsureLoadedAsync();
        ResolveWeapons();
        ResolveArmour();
        ResolveTroopTypes();
        await ResolveFactionsAsync();
    }

    private InvalidOperationException CoreRulesError(string what) =>
        new($"core-rules.json for '{_system.CurrentSystem}': {what}.");

    /// <summary>
    /// Read the active system's Troop Types chapter. Must run before any unit is resolved —
    /// <see cref="TroopTypeInfo"/> carries no defaults of its own, deliberately, so that a type
    /// the file lacks, or one the engine has no member for, fails here rather than silently
    /// handing out another type's rules.
    /// </summary>
    private void ResolveTroopTypes()
    {
        if (_troopTypes != null) return;

        var types = _coreRules.Data.TroopTypes?.Types ?? [];
        var resolved = new Dictionary<BaseTroopType, TroopTypeRules>();

        foreach (var entry in types)
        {
            if (!BaseTroopTypeExtensions.TryFromTypeName(entry.Name, out var type))
                throw CoreRulesError($"troop type '{entry.Name}' has no BaseTroopType");

            // A bare number is the whole model's, or the rider's; null is no section, so none.
            var support = entry.SupportingAttacks;
            int rider = support?.Value ?? support?.Rider ?? 0;
            int mount = support?.Mount ?? 0;
            int nonSplit = support?.Value ?? support?.WithoutSplitProfile ?? 0;

            var sight = entry.LineOfSight
                ?? throw CoreRulesError($"troop type '{entry.Name}' has no line-of-sight");

            resolved[type] = new TroopTypeRules(
                entry.Ranks,
                rider,
                mount,
                nonSplit,
                entry.SplitProfile,
                ParsedSpecialRules.Parse(string.Join(", ", entry.SpecialRules)),
                ResolveUnitStrength(entry),
                sight.Value,
                sight.Ridden ?? sight.Value);
        }

        foreach (var type in Enum.GetValues<BaseTroopType>())
        {
            if (!resolved.ContainsKey(type))
                throw CoreRulesError($"troop-types has no '{type.ToTypeName()}'");
        }

        _troopTypes = resolved;
    }

    private UnitStrengthRule ResolveUnitStrength(TroopTypeData entry)
    {
        var strength = entry.UnitStrength
            ?? throw CoreRulesError($"troop type '{entry.Name}' has no unit-strength");

        var (kind, factor) = (strength.Value, strength.PerWound, strength.PerCrew) switch
        {
            ({ } value, null, null) => (UnitStrengthKind.Value, value),
            (null, { } perWound, null) => (UnitStrengthKind.PerWound, perWound),
            (null, null, { } perCrew) => (UnitStrengthKind.PerCrew, perCrew),
            _ => throw CoreRulesError(
                $"troop type '{entry.Name}' unit-strength needs exactly one of value, per-wound and per-crew"),
        };
        return new UnitStrengthRule(kind, factor, strength.PlusRiders, strength.PlusCrew);
    }

    /// <summary>The active system's figures for a troop type.</summary>
    public TroopTypeRules GetTroopTypeRules(BaseTroopType type) =>
        (_troopTypes ?? throw new InvalidOperationException(
            "Troop type figures not loaded — call EnsureLoadedAsync first."))[type];

    private async Task ResolveFactionsAsync()
    {
        if (_factions != null) return;

        var manifest = await _factionData.GetManifestAsync();
        var factions = new List<FactionKey>(manifest.Factions.Count);
        foreach (var jsonKey in manifest.Factions)
        {
            if (FactionKeyExtensions.TryFromJsonKey(jsonKey, out var key))
                factions.Add(key);
            else
                Console.Error.WriteLine($"Manifest faction '{jsonKey}' has no FactionKey — skipped.");
        }

        _factions = factions;
    }

    /// <summary>
    /// The close combat weapons, by name. A name with no <see cref="CloseCombatWeaponKey"/> is
    /// skipped; missile weapons are not resolved, since shooting is not simulated.
    /// </summary>
    private void ResolveWeapons()
    {
        if (_weapons != null) return;
        _weapons = new Dictionary<CloseCombatWeaponKey, Weapon>();

        foreach (var entry in _coreRules.Data.Weapons?.CloseCombat.Items ?? [])
        {
            if (CloseCombatWeaponKeyExtensions.TryFromName(entry.Name, out var key))
            {
                _weapons[key] = new Weapon
                {
                    Key = key,
                    Name = entry.Name,
                    Strength = ResolveStrength(entry),
                    Rules = ParsedWeaponRules.Parse(
                        MarkedRules(entry.SpecialRules, entry.Marks),
                        CoreRulesService.FlattenText(entry.Notes)),
                };
            }
        }
    }

    /// <summary>A fixed Strength, or "As user" plus n, written <c>{"user": n}</c>.</summary>
    private WeaponStrength ResolveStrength(WeaponItemData entry) => entry.Strength switch
    {
        { Value: { } value } => new WeaponStrength.Fixed(value),
        { User: 0 } => new WeaponStrength.AsUser(),
        { User: { } plus } => new WeaponStrength.Modifier(plus),
        _ => throw CoreRulesError($"weapon '{entry.Name}' has no strength"),
    };

    /// <summary>
    /// The rules as the page prints them, each followed by its asterisks — "Mighty Blow (1)*" —
    /// which tie it to the note that conditions it.
    /// </summary>
    private static string MarkedRules(List<string> rules, Dictionary<string, int>? marks) =>
        string.Join(", ", rules.Select(rule =>
            rule + new string('*', marks?.GetValueOrDefault(rule) ?? 0)));

    /// <summary>
    /// The armour, by name. Its standalone save is the save chart's for its modifier, as the
    /// page prints "+1/6+". A name with no <see cref="ArmourKey"/> is skipped.
    /// </summary>
    private void ResolveArmour()
    {
        if (_armour != null) return;
        _armour = new Dictionary<ArmourKey, Armour>();

        foreach (var entry in _coreRules.Data.Weapons?.Armour.Items ?? [])
        {
            if (ArmourKeyExtensions.TryFromName(entry.Name, out var key))
            {
                _armour[key] = new Armour
                {
                    Key = key,
                    Name = entry.Name,
                    CombatSaveModifier = entry.Combat,
                    CombatStandaloneSave = _coreRules.GetArmourSave(entry.Combat),
                    MissileSaveModifier = entry.Missile,
                    MissileStandaloneSave = _coreRules.GetArmourSave(entry.Missile),
                    ParryValue = Models.Domain.Armour.ParseParryValue(string.Join(", ", entry.SpecialRules)),
                };
            }
        }
    }

    // ─── Factions ────────────────────────────────────────────────

    // Empty until EnsureLoadedAsync resolves the manifest, since components may render before
    // initialisation; the enum spans every system, so it is not a usable fallback.
    public IReadOnlyList<FactionKey> AllFactions => _factions ?? [];

    public string GetFactionDisplayName(FactionKey faction) => faction.ToDisplayName();

    // ─── Units ───────────────────────────────────────────────────

    public async Task<IReadOnlyList<Unit>> GetUnitsAsync(FactionKey faction)
    {
        if (_unitCache.TryGetValue(faction, out var cached))
            return cached;

        await EnsureLoadedAsync();

        var factionData = await _factionData.GetFactionUnitsAsync(faction.ToJsonKey());
        var units = new List<Unit>(factionData.Units.Count);

        foreach (var entry in factionData.Units)
        {
            var unit = ResolveUnit(entry, faction);
            if (unit != null)
                units.Add(unit);
        }

        _unitCache[faction] = units;
        return units;
    }

    public async Task<FactionExtrasData> GetFactionExtrasAsync(FactionKey faction)
    {
        return await _factionData.GetFactionExtrasAsync(faction.ToJsonKey());
    }

    /// <summary>
    /// The rulebook's magic items, from core-rules.json's <c>magic-items</c>, in its order and
    /// shaped as a faction's are: the name in normal case, the cost as text.
    /// </summary>
    public async Task<IReadOnlyList<MagicItemEntry>> GetCommonMagicItemsAsync()
    {
        if (_commonMagicItems != null)
            return _commonMagicItems;

        await _coreRules.EnsureLoadedAsync();
        var items = new List<MagicItemEntry>();
        foreach (var section in _coreRules.Data.MagicItems?.Sections ?? [])
        {
            if (!ItemCategories.TryGetValue(section.Category, out var category))
                throw CoreRulesError($"magic-items section '{section.Category}' has no item category");

            foreach (var item in section.Items)
            {
                items.Add(new MagicItemEntry
                {
                    Name = CoreRulesService.ItemName(item.Name),
                    Points = CoreRulesService.CostText(item.Cost),
                    Category = category,
                    Description = CoreRulesService.FlattenText(item.Body),
                    Restriction = item.Only,
                });
            }
        }

        _commonMagicItems = items;
        return _commonMagicItems;
    }

    /// <summary>A magic-items section's category as the builder's item category.</summary>
    private static readonly Dictionary<string, string> ItemCategories = new()
    {
        ["weapon"] = "magic_weapon",
        ["armour"] = "magic_armour",
        ["talisman"] = "talisman",
        ["arcane"] = "arcane_item",
        ["enchanted"] = "enchanted_item",
        ["standard"] = "magic_standard",
    };

    // ─── Weapons & Armour ────────────────────────────────────────

    public Weapon? GetWeapon(CloseCombatWeaponKey key)
    {
        return _weapons?.TryGetValue(key, out var w) == true ? w : null;
    }

    public Weapon GetHandWeapon()
    {
        return _weapons?[CloseCombatWeaponKey.HandWeapon]
            ?? throw new InvalidOperationException("Core rules not loaded. Call EnsureLoadedAsync first.");
    }

    public Armour? GetArmour(ArmourKey key)
    {
        return _armour?.TryGetValue(key, out var a) == true ? a : null;
    }

    // ─── Combat Tables ───────────────────────────────────────────

    public RollRequirement GetToHitRequirement(int attackerWS, int defenderWS) =>
        _coreRules.GetToHitRequirement(attackerWS, defenderWS);

    public RollRequirement GetToWoundRequirement(int strength, int toughness) =>
        _coreRules.GetToWoundRequirement(strength, toughness);
    public int GetArmourSaveModifier(int strength) => _coreRules.GetArmourSaveModifier(strength);

    // ─── Composition ─────────────────────────────────────────────

    /// <summary>
    /// The army composition limits from core-rules.json's <c>composition</c>, whole percentages
    /// as fractions. Every limit the engine reads is required; WAR has no Lords or Heroes caps.
    /// </summary>
    public async Task<CompositionRules> GetCompositionRulesAsync()
    {
        if (_composition != null) return _composition;

        await _coreRules.EnsureLoadedAsync();
        var data = _coreRules.Data.Composition ?? throw CoreRulesError("there is no composition");

        double Percent(int? value, string what) =>
            (value ?? throw CoreRulesError($"composition.{what} is missing")) / 100.0;

        var duplicates = data.Duplicates ?? throw CoreRulesError("composition.duplicates is missing");
        if (duplicates.Band < 1)
            throw CoreRulesError("composition.duplicates.band must be 1 or more");

        _composition = new CompositionRules
        {
            CharactersCombinedMaxPercent = Percent(data.Characters?.Max, "characters.max"),
            SingleUnitMaxPercent = Percent(data.CostLimit?.Max, "cost-limit.max"),
            CoreMinPercent = Percent(data.Core?.Min, "core.min"),
            SpecialMaxPercent = Percent(data.Special?.Max, "special.max"),
            RareMaxPercent = Percent(data.Rare?.Max, "rare.max"),
            DuplicateBand = duplicates.Band,
            SpecialDuplicates = DuplicateRule(duplicates.Special, "special"),
            RareDuplicates = DuplicateRule(duplicates.Rare, "rare"),
        };
        return _composition;
    }

    /// <summary>A duplicates column: <c>base</c> plus a coefficient on <c>bands</c>, and its floor.</summary>
    private DuplicateLimitRule DuplicateRule(DuplicateColumnData? column, string key)
    {
        var formula = column?.Formula ?? throw CoreRulesError($"composition.duplicates.{key}.formula is missing");
        foreach (var name in formula.Keys)
        {
            if (name is not ("base" or "bands"))
                throw CoreRulesError($"composition.duplicates.{key}.formula names '{name}', not base or bands");
        }
        return new DuplicateLimitRule(
            formula.GetValueOrDefault("base"), formula.GetValueOrDefault("bands"), column.AtLeast);
    }

    // ─── Unit Resolution ─────────────────────────────────────────

    private Unit? ResolveUnit(UnitEntry entry, FactionKey faction)
    {
        if (!UnitCategoryExtensions.TryFromJsonKey(entry.Category, out var category))
            return null;

        var (primaryProfile, mountProfile) = UnitConfiguration.ResolveProfiles(entry);
        var troopType = TroopTypeInfo.Parse(entry.TroopType, GetTroopTypeRules);
        var parsed = ParsedSpecialRules.ParseScoped(entry.SpecialRules);

        // A rule the book scopes to one model — "Mighty Blow (2) (War Boars only)" — belongs to
        // whichever profile that name picks out. Only two profiles are modelled as fighters, the
        // rider and its mount, so a scope naming a handler, a chariot's beasts or a third crew
        // profile lands nowhere and is deliberately not applied: the engine fields no model for it
        // to arm. Applying such a rule unit-wide is what used to happen, and it armed every model
        // in the unit with a single champion's or mount's rule.
        var mountRole = UnitConfiguration.ResolveMountRole(entry, primaryProfile, troopType, mountProfile);

        // Match against EVERY profile, not just the two that fight. A unit of Slaves lists
        // "Murderous Prowess (Slave Master only)" and has profiles Slave and Slave Master; offered
        // only the Slave, the scope half-matches it on the shared word and arms all twenty slaves
        // with their champion's rule. Offered both, it picks the Slave Master — a profile the
        // engine fields no fighter for, so the rule correctly goes nowhere.
        var profileNames = entry.Profiles?.Select(p => p.Name).ToList() ?? [];
        var specialRules = parsed.UnitWide;
        var mountRules = new ParsedSpecialRules();
        foreach (var scoped in parsed.Scoped)
        {
            var index = ModelScope.BestMatch(scoped.Scope, profileNames);
            if (index is null)
                continue;

            var named = profileNames[index.Value];
            if (named == primaryProfile.Name)
                specialRules = specialRules.Merge(scoped.Rules);
            else if (mountRole != MountRole.None && named == mountProfile!.Name)
                mountRules = mountRules.Merge(scoped.Rules);
        }

        var (weaponKeys, armourKeys) = ResolveEquipmentKeys(entry.Equipment);
        var weapons = ResolveWeaponList(weaponKeys);
        var armour = ResolveArmourList(armourKeys);

        var baseModel = new Model
        {
            Name = primaryProfile.Name,
            Stats = primaryProfile,
            TroopType = troopType,
            SpecialRules = specialRules,
            Weapons = weapons,
            Armour = armour,
        };

        Model? mount = null;
        if (mountRole != MountRole.None)
        {
            mount = new Model
            {
                Name = mountProfile!.Name,
                Stats = mountProfile,
                TroopType = troopType,
                SpecialRules = mountRules,
                Weapons = [],
                Armour = [],
            };
        }

        var command = ResolveCommandAvailability(entry.Options);
        var magicItemAllowance = Unit.ResolveMagicItemAllowance(entry.Name, entry.Options);

        return new Unit
        {
            Name = entry.Name,
            Faction = faction,
            Category = category,
            BaseModel = baseModel,
            Mount = mount,
            MountRole = mountRole,
            SecondProfile = mountProfile,
            BaseWidthMm = UnitConfiguration.ParseBaseWidthMm(entry.BaseSize),
            Options = entry.Options ?? [],
            MinUnitSize = troopType.IsCharacter ? 1 : UnitConfiguration.ParseMinUnitSize(entry.UnitSize),
            MaxUnitSize = ParseMaxUnitSize(entry.UnitSize),
            BaseModelCost = entry.PointsCost ?? primaryProfile.Points ?? 0,
            Command = command,
            MagicItemAllowance = magicItemAllowance,
            BattleStandardMagicStandard = Unit.ResolveBattleStandardMagicStandard(_system.CurrentSystem, entry.Notes),
            AvailableArmour = _armour ?? new Dictionary<ArmourKey, Armour>(),
            RawEntry = entry,
        };
    }

    private (List<CloseCombatWeaponKey>, List<ArmourKey>) ResolveEquipmentKeys(string? equipment)
    {
        var (weaponStringKeys, armourStringKeys) = EquipmentParser.Parse(equipment);

        var weaponKeys = new List<CloseCombatWeaponKey>();
        foreach (var key in weaponStringKeys)
        {
            if (CloseCombatWeaponKeyExtensions.TryFromJsonKey(key, out var weaponKey))
                weaponKeys.Add(weaponKey);
        }

        var armourKeys = new List<ArmourKey>();
        foreach (var key in armourStringKeys)
        {
            if (ArmourKeyExtensions.TryFromJsonKey(key, out var armourKey))
                armourKeys.Add(armourKey);
        }

        return (weaponKeys, armourKeys);
    }

    private List<Weapon> ResolveWeaponList(List<CloseCombatWeaponKey> keys)
    {
        var result = new List<Weapon>(keys.Count);
        foreach (var key in keys)
        {
            if (_weapons?.TryGetValue(key, out var weapon) == true)
                result.Add(weapon);
        }

        return result;
    }

    private List<Armour> ResolveArmourList(List<ArmourKey> keys)
    {
        var result = new List<Armour>(keys.Count);
        foreach (var key in keys)
        {
            if (_armour?.TryGetValue(key, out var armour) == true)
                result.Add(armour);
        }

        return result;
    }

    private static CommandAvailability ResolveCommandAvailability(List<UnitOption>? options)
    {
        if (options == null || options.Count == 0)
            return CommandAvailability.None;

        bool canChamp = false, canMus = false, canStd = false;
        double champCost = 0, musCost = 0, stdCost = 0;

        foreach (var opt in options)
        {
            if (opt.Type != "command" || opt.Role == null) continue;
            double cost = opt.Points ?? 0;

            if (CommandRoleExtensions.TryFromRoleText(opt.Role, out var role))
            {
                switch (role)
                {
                    case CommandRole.Champion:
                        canChamp = true;
                        champCost = cost;
                        break;
                    case CommandRole.Musician:
                        canMus = true;
                        musCost = cost;
                        break;
                    case CommandRole.StandardBearer:
                        canStd = true;
                        stdCost = cost;
                        break;
                }
            }
        }

        return new CommandAvailability
        {
            CanHaveChampion = canChamp,
            ChampionCost = champCost,
            CanHaveMusician = canMus,
            MusicianCost = musCost,
            CanHaveStandardBearer = canStd,
            StandardBearerCost = stdCost,
        };
    }

    private static int? ParseMaxUnitSize(string? unitSize)
    {
        if (string.IsNullOrWhiteSpace(unitSize)) return null;
        var match = System.Text.RegularExpressions.Regex.Match(unitSize, @"(\d+)\s*[-–]\s*(\d+)");
        return match.Success ? int.Parse(match.Groups[2].Value) : null;
    }
}
