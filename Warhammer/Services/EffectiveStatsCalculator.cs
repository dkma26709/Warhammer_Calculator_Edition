using Warhammer.Calculator;
using Warhammer.Calculator.Models;
using Warhammer.Models.Domain;

namespace Warhammer.Services;

/// <summary>
/// One side's first-round numbers in a matchup, as the Matchup page states them.
/// </summary>
public sealed record EffectiveStats
{
    public int BaseContact { get; init; }
    public int TotalAttacks { get; init; }
    /// <summary>RANDOM ATTACKS: what each model rolls with its bonuses, "D6+1"; null where <see cref="TotalAttacks"/> is the number.</summary>
    public string? AttacksRoll { get; init; }
    /// <summary>The models that strike, supporting ones included.</summary>
    public int StrikingModels { get; init; }
    public int MountAttacks { get; init; }
    public bool HasMount { get; init; }
    public int EffectiveStrength { get; init; }
    public int EffectiveInitiative { get; init; }
    /// <summary>The roll to hit with every modifier, as the engine rolls it; <see cref="ToWoundNeeded"/> to wound, poison included.</summary>
    public int ToHitNeeded { get; init; }
    /// <summary>The To Hit re-roll, without Primal Fury's, which depends on a test each round.</summary>
    public RerollKind ToHitReroll { get; init; }
    public RollRequirement ToWoundNeeded { get; init; }
    public RerollKind ToWoundReroll { get; init; }
    /// <summary>Poisoned Attacks the opponent is not immune to.</summary>
    public bool HasPoison { get; init; }
    public int ArmourSave { get; init; }
    public int WardSave { get; init; }
    /// <summary>
    /// The impact hits as stated, e.g. "D6" or "2" (see <see cref="ImpactHitFormula.Text"/>);
    /// null when there are none or the unit is not charging.
    /// </summary>
    public string? ImpactHits { get; init; }
    public bool IsCharging { get; init; }

    /// <summary>Strike order: higher strikes first, equal strikes simultaneously.</summary>
    public int StrikePriority { get; init; }

    /// <summary>
    /// The Matchup hero band's "This fight" phrase, without its prefix. Strike order is stated
    /// only against an opponent and when neither side has a mount.
    /// </summary>
    public string FightSummary(EffectiveStats? opponent)
    {
        var attacks = AttacksRoll is null
            ? $"{TotalAttacks} attack{(TotalAttacks == 1 ? "" : "s")} at S{EffectiveStrength}"
            : $"{AttacksRoll} attacks{(StrikingModels > 1 ? " per model" : "")} at S{EffectiveStrength}";
        if (HasMount) attacks += $" (+{MountAttacks} mount)";

        var parts = new List<string>
        {
            $"{BaseContact} in base contact",
            attacks,
            $"hits on {ToHitNeeded}+{Tag(RerollText(ToHitReroll, "misses", "hits"))}",
            ToWoundNeeded.CanSucceed
                ? $"wounds on {ToWoundNeeded}{Tag(HasPoison ? "poison" : null, RerollText(ToWoundReroll, "failures", "successes"))}"
                : "cannot wound",
        };
        if (ImpactHits != null) parts.Add($"{ImpactHits} impact hit{(ImpactHits == "1" ? "" : "s")}");
        if (ArmourSave <= 6) parts.Add($"{ArmourSave}+ armour");
        if (WardSave <= 6) parts.Add($"{WardSave}+ ward");

        // A mount strikes at its own Initiative, so one phrase can't state the order.
        var initiative = $"I{EffectiveInitiative}";
        if (opponent != null && !HasMount && !opponent.HasMount)
            initiative += $", {StrikeOrder(StrikePriority, opponent.StrikePriority)}";
        parts.Add(initiative);

        return string.Join(" · ", parts);
    }

    // What applies to a roll, in brackets after it; nothing when nothing does.
    private static string Tag(params string?[] notes)
    {
        var stated = string.Join(", ", notes.OfType<string>());
        return stated.Length > 0 ? $" ({stated})" : "";
    }

    private static string? RerollText(RerollKind reroll, string failures, string successes) => reroll switch
    {
        RerollKind.Ones => "re-roll 1s",
        RerollKind.Failures => $"re-roll {failures}",
        RerollKind.Successes => $"re-roll {successes}",
        _ => null,
    };

    // Same rule as the engine: higher priority strikes first, equal priority simultaneously.
    private static string StrikeOrder(int mine, int theirs) =>
        mine > theirs ? "strikes first" : mine < theirs ? "strikes last" : "strikes simultaneously";
}

/// <summary>
/// Per-unit effective stats for a matchup, which the Matchup hero band states.
/// </summary>
public sealed class EffectiveStatsCalculator(IGameDataRepository repo)
{
    /// <param name="opponentFactionKey">The opponent's faction, for a Hatred that names its foe; null counts it against anyone.</param>
    public EffectiveStats Compute(
        UnitConfiguration unit, UnitConfiguration opponent, ChargeState charge, bool isAttackerSide,
        string? opponentFactionKey = null)
    {
        var context = new CombatContext { Charge = charge, CombatRound = 1 };
        bool isCharging = context.IsCharging(isAttackerSide);
        bool isBeingCharged = context.IsHoldingAgainstCharge(isAttackerSide);

        // Weapon and weapon rules
        var weapon = CombatResolver.ResolveWeapon(unit, repo);

        // Effective initiative, as the engine's rider group strikes at it
        int effectiveI = CombatResolver.RiderInitiative(
            unit, weapon.Rules, isCharging, isBeingCharged, context.CombatRound);

        // Effective strength, as the engine strikes: a weapon's Mighty Blow when its condition holds, not against light targets where it says so
        int effectiveS = AttackResolver.ComputeEffectiveStrength(unit, opponent, weapon, weapon.Rules,
            unit.FighterProfile, isMountAttack: false, isCharging, isBeingCharged, context.CombatRound);

        // Total attacks
        int totalAttacks = unit.TotalAttacks(isCharging, context.CombatRound,
            weapon.Rules.ExtraAttacks, weapon.Rules.FightInExtraRanks ?? 0);
        var striking = unit.AttackingModels(isCharging, weapon.Rules.ExtraAttacks, weapon.Rules.FightInExtraRanks ?? 0);
        int mountAttacks = unit.MountAttacks();

        // The rules on each side: those arming a unit's own attacks (a crew's where it fights in its body's place), and those it defends with
        var fighterRules = unit.FighterRules;
        var unitRules = unit.EffectiveSpecialRules;
        var opponentRules = opponent.FighterRules;
        var opponentDefence = opponent.EffectiveSpecialRules;
        var modifier = unit.AggregateModifier;

        // RANDOM ATTACKS, with what the engine adds to each model's roll
        string? attacksRoll = DiceExpression.TryParse(fighterRules.RandomAttacksRoll, out var dice)
            ? (dice with { Modifier = dice.Modifier + striking.Bonus + striking.WeaponAttacks }).ToString()
            : null;

        // To-hit and to-wound, by the helpers the engine rolls by
        int toHitNeeded = AttackResolver.ToHitNeeded(repo, unit.FighterProfile, modifier, unitRules, opponent, opponentDefence);
        var toWoundNeeded = AttackResolver.ToWoundNeeded(repo, effectiveS, fighterRules, modifier,
            fighterRules.HasMagicalAttacks || unit.MagicWeaponMakesAttacksMagical, opponent, opponentDefence);
        var toWoundReroll = AttackResolver.ToWoundReroll(fighterRules, modifier, opponentDefence);

        // Armour save (this unit's save vs opponent's attacks)
        var opponentWeapon = CombatResolver.ResolveWeapon(opponent, repo);
        // Derive the opponent's flags from the context rather than mirroring this unit's — with
        // both sides charging neither is the negation of the other.
        bool opponentIsCharging = context.IsCharging(!isAttackerSide);
        bool opponentIsBeingCharged = context.IsHoldingAgainstCharge(!isAttackerSide);
        int opponentS = AttackResolver.ComputeEffectiveStrength(opponent, unit, opponentWeapon, opponentWeapon.Rules,
            opponent.FighterProfile, isMountAttack: false, opponentIsCharging, opponentIsBeingCharged, context.CombatRound);
        int armourSave = AttackResolver.ArmourSaveNeeded(opponentRules, opponentRules.ArmourPiercing ?? 0,
            repo.GetArmourSaveModifier(opponentS), unit, unitRules, unit.ComputeBaseArmourModifier());

        // The invulnerable save the engine rolls against the opponent's rider's ordinary wounds, each save as it limits itself.
        // The ward: one worse against Magical Attacks.
        int wardValue = AttackResolver.MagicalWardAgainst(unitRules,
            opponentRules.HasMagicalAttacks || opponent.MagicWeaponMakesAttacksMagical);
        // Regeneration: none against Flaming Attacks, unless immune to them.
        int regenValue = opponentRules.FlamingAttacks && !unitRules.ImmunityFlamingAttacks ? 7 : unitRules.Regeneration ?? 7;
        // Parry: the model's, its weapon's or its shield's, none at the opponent's Strength +3 or for a mounted model.
        int parryValue = new AttackResolver(repo).ComputeDefenderParry(unit, opponentS);
        // Dodge: Elven Grace's 6+ unless the opponent strikes before the unit, by the engine's strike order.
        int opponentI = CombatResolver.RiderInitiative(
            opponent, opponentWeapon.Rules, opponentIsCharging, opponentIsBeingCharged, context.CombatRound);
        int opponentPriority = CombatResolver.StrikePriority(
            opponentI, opponentRules.AlwaysStrikesFirst, opponentRules.AlwaysStrikesLast);
        bool opponentStrikesFirst = opponentRules.AlwaysStrikesFirst && !opponentRules.AlwaysStrikesLast;
        int dodgeValue = AttackResolver.DodgeAgainst(unitRules, opponentStrikesFirst,
            afterTheTargetStrikes: opponentPriority <= CombatResolver.StrikePriority(
                effectiveI, unitRules.AlwaysStrikesFirst, unitRules.AlwaysStrikesLast));
        // INVULNERABLE SAVES of different kinds combine, never better than 4+ by combining.
        int bestWard = InvulnerableSave.Combine(wardValue, regenValue, parryValue, dodgeValue);

        // The formula the engine rolls; a troop type's own impact hits arrive among its granted rules.
        string? impactHits = isCharging ? ImpactHitFormula.For(unit).Text : null;

        // Base contact
        int baseContact = BaseContactCalculator.ModelsInBaseContact(unit, opponent);

        // Strike order, by the formula the engine sorts its attack groups with
        int strikePriority = CombatResolver.StrikePriority(
            effectiveI, fighterRules.AlwaysStrikesFirst, fighterRules.AlwaysStrikesLast);

        var toHitReroll = AttackResolver.ToHitReroll(fighterRules, modifier,
            AttackResolver.HatredRerolls(fighterRules, opponentFactionKey, opponent, isFirstRound: true),
            strikesFirst: fighterRules.AlwaysStrikesFirst && !fighterRules.AlwaysStrikesLast,
            strikesLast: fighterRules.AlwaysStrikesLast && !fighterRules.AlwaysStrikesFirst,
            effectiveI, opponentI);

        return new EffectiveStats
        {
            BaseContact = baseContact,
            TotalAttacks = totalAttacks,
            AttacksRoll = attacksRoll,
            StrikingModels = striking.Fighting + striking.Supporting,
            MountAttacks = mountAttacks,
            // A crew that fights as the rider makes no second attack, as the engine fields none.
            HasMount = unit.HasMount && !unit.CrewFightsAsRider,
            EffectiveStrength = effectiveS,
            EffectiveInitiative = effectiveI,
            ToHitNeeded = toHitNeeded,
            ToHitReroll = toHitReroll,
            ToWoundNeeded = toWoundNeeded,
            ToWoundReroll = toWoundReroll,
            HasPoison = AttackResolver.PoisonApplies(fighterRules, opponentDefence),
            ArmourSave = armourSave,
            WardSave = bestWard,
            ImpactHits = impactHits,
            IsCharging = isCharging,
            StrikePriority = strikePriority
        };
    }
}
