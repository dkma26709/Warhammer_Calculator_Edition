using Warhammer.Calculator.Models;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;
using Warhammer.Services;

namespace Warhammer.Calculator;

public class AttackResolver
{
    private readonly IGameDataRepository _repo;

    public AttackResolver(IGameDataRepository repo)
    {
        _repo = repo;
    }

    /// <summary>
    /// Resolve all attacks from one unit against another, allocating the wounds from the defender's
    /// <see cref="UnitConfiguration.ModelCount"/> models at full <see cref="UnitConfiguration.BestW"/>.
    /// Accepts pre-cached weapon rules and defender parry to avoid per-iteration allocations.
    /// </summary>
    public AttackResult ResolveAttacks(
        UnitConfiguration attacker,
        UnitConfiguration defender,
        Weapon weapon,
        CombatContext context,
        bool isMountAttack,
        bool isAttackerSide,
        ParsedWeaponRules? cachedWeaponRules,
        int cachedDefenderParry,
        Random rng,
        int cachedDefenderBaseArmour = -1,
        int cachedEffectiveDefenderI = -1,
        int cachedAttackerI = -1)
    {
        var targetCursor = new CombatUnitState(defender.ModelCount, defender.BestW);
        return ResolveAttacks(attacker, defender, weapon, context, isMountAttack, isAttackerSide,
            cachedWeaponRules, cachedDefenderParry, rng, ref targetCursor,
            cachedDefenderBaseArmour, cachedEffectiveDefenderI, cachedAttackerI);
    }

    /// <summary>
    /// Resolve all attacks from one unit against another, causing the unsaved wounds on
    /// <paramref name="targetCursor"/>, the defender's casualties as these attacks land, which they
    /// advance: an earlier attack in the same initiative step leaves the unit fewer wounds to lose.
    /// </summary>
    /// <param name="cachedAttackerI">The attack group's Initiative; -1 works it out as the group would.</param>
    /// <param name="deathblows">
    /// DEATHBLOW: the slain models that each "make a single Attack back" with the rider's weapon and rules, in place of
    /// the unit's attacks; 0 for those.
    /// </param>
    public AttackResult ResolveAttacks(
        UnitConfiguration attacker,
        UnitConfiguration defender,
        Weapon weapon,
        CombatContext context,
        bool isMountAttack,
        bool isAttackerSide,
        ParsedWeaponRules? cachedWeaponRules,
        int cachedDefenderParry,
        Random rng,
        ref CombatUnitState targetCursor,
        int cachedDefenderBaseArmour = -1,
        int cachedEffectiveDefenderI = -1,
        int cachedAttackerI = -1,
        int deathblows = 0)
    {
        // The rider's attacks are its fighter's: the crew's, rules and all, where it fights in the body's place.
        var attackerRules = isMountAttack ? attacker.EffectiveSpecialRules : attacker.FighterRules;
        var defenderRules = defender.EffectiveSpecialRules;
        bool isRider = !isMountAttack;

        // The rules arming THIS attack. A unit's special rules belong to its riders — a Dark Elf's
        // Murderous Prowess is not its Cold One's — so a mount fights with only what the book
        // scopes to it by name, as in "Poisoned Attacks (Steed of Slaanesh only)". Every use below
        // that used to read `isRider && attackerRules.X` reads `ownRules.X` instead, which is the
        // same answer whenever the mount has no scoped rules of its own.
        var ownRules = isMountAttack ? attacker.MountSpecialRules : attackerRules;
        // WAR's Cavalry notes: magic items are the rider's alone, every other modifier the mount's too.
        var modifier = isRider ? attacker.AggregateModifier : attacker.WholeModelModifier;
        bool isCharging = context.IsCharging(isAttackerSide);
        bool isBeingCharged = context.IsHoldingAgainstCharge(isAttackerSide);
        bool isFirstRound = context.CombatRound == 1;
        bool isDeathblow = deathblows > 0;

        var weaponRules = isRider ? cachedWeaponRules : null;
        var profile = isMountAttack ? attacker.MountProfile! : attacker.FighterProfile;

        // ── Strike order ───────────────────────────────────────────
        // The Initiative the group strikes at: a rider's by RiderInitiative (a Swordmaster keeps its profile's), a mount's own.
        int effectiveAttackerI = cachedAttackerI >= 0
            ? cachedAttackerI
            : isRider
                ? CombatResolver.RiderInitiative(attacker, weaponRules ?? weapon.Rules, isCharging, isBeingCharged, context.CombatRound)
                : CombatResolver.MountInitiative(attacker, isCharging);
        int effectiveDefenderI = cachedEffectiveDefenderI >= 0
            ? cachedEffectiveDefenderI
            : ComputeEffectiveI(defender, context, !isAttackerSide);

        // WAR's Cavalry notes: Hatred and Always Strikes First are the rider's alone, Always Strikes Last the whole model's.
        bool attackASF = ownRules.AlwaysStrikesFirst;
        bool attackASL = isMountAttack
            ? attackerRules.AlwaysStrikesLast || ownRules.AlwaysStrikesLast
            : attackerRules.AlwaysStrikesLast;
        // The two cancel out.
        bool strikesFirst = attackASF && !attackASL;
        bool strikesLast = attackASL && !attackASF;

        // The defender's Dodge against this group, its melee attacks and its Tree Whack alike. ELVEN GRACE: Dodge (6+),
        // "not against enemies that attack before the model": by strike order; blows struck together are not before, nor is a Deathblow.
        int dodgeValue = DodgeAgainst(defenderRules, strikesFirst,
            afterTheTargetStrikes: isDeathblow || CombatResolver.StrikePriority(effectiveAttackerI, attackASF, attackASL)
                <= CombatResolver.StrikePriority(effectiveDefenderI, defenderRules.AlwaysStrikesFirst, defenderRules.AlwaysStrikesLast));

        // ── Tree Whack (replaces normal attacks) ──────────────────
        if (attacker.UseTreeWhack && ownRules.TreeWhack && !isDeathblow)
            return ResolveTreeWhacks(attacker, defender, defenderRules, dodgeValue, ref targetCursor, rng);

        // ── Primal Fury (Beastmen) ────────────────────────────────
        // PRIMAL FURY: a Leadership test at the start of every round; passed, Hatred, and on a double Frenzy too.
        bool primalFuryHatred = false;
        bool primalFuryFrenzy = false;
        if (ownRules.PrimalFury && !isDeathblow)
        {
            int d1 = rng.Next(1, 7);
            int d2 = rng.Next(1, 7);
            // The fighter's Leadership, as UnitConfiguration.Leadership; SPLIT PROFILE: never the mount's. A "-" counts as 0 and, like 1, always fails.
            int ld = attacker.FighterProfile.Ld ?? attacker.PrimaryProfile.Ld ?? 0;
            primalFuryHatred = ld > 1 && d1 + d2 <= ld;
            primalFuryFrenzy = primalFuryHatred && d1 == d2;
        }

        // ── Count attacks ──────────────────────────────────────────
        // Primal Fury's Frenzy: +1 Attack, a second one on a Frenzied model (FRENZY) but never a third, supporting models only to their type's cap.
        int totalAttacks = isDeathblow ? deathblows
            : isMountAttack ? attacker.MountAttacks()
            : attacker.TotalAttacks(isCharging, context.CombatRound,
                weaponRules?.ExtraAttacks ?? 0, weaponRules?.FightInExtraRanks ?? 0, rng, primalFuryFrenzy);
        if (totalAttacks <= 0) return default;

        // ── Effective strength ─────────────────────────────────────
        int effectiveStrength = ComputeEffectiveStrength(
            attacker, defender, weapon, weaponRules, profile,
            isMountAttack, isCharging, isBeingCharged, context.CombatRound);

        // ── Roll to hit ────────────────────────────────────────────
        int toHitNeeded = ToHitNeeded(_repo, profile, modifier, attackerRules, defender, defenderRules);
        bool hatred = primalFuryHatred
            || HatredRerolls(ownRules, context.GetOpponentFactionKey(isAttackerSide), defender, isFirstRound);
        var hitReroll = ToHitReroll(ownRules, modifier, hatred,
            strikesFirst, strikesLast, effectiveAttackerI, effectiveDefenderI);

        // Ethereal is the whole model's, so its mount's attacks are magical too (attackerRules is the unit's for a mount).
        // A character's magic weapon is the rider's alone: magic items apply to the rider (WAR's Cavalry notes).
        bool magicalAttack = ownRules.HasMagicalAttacks || (isMountAttack && attackerRules.Ethereal)
            || (isRider && attacker.MagicWeaponMakesAttacksMagical);

        // ── Roll to wound ──────────────────────────────────────────
        var toWoundNeeded = ToWoundNeeded(_repo, effectiveStrength, ownRules, modifier, magicalAttack, defender, defenderRules);
        var woundReroll = ToWoundReroll(ownRules, modifier, defenderRules);

        bool defenderImmuneKB = defenderRules.ImmunityKillingBlow;
        // KILLING BLOW: on a 6 To Wound, or "a 5+ rather than a 6" from two or more sources; the heroic one apart.
        int killingBlowFrom = !ownRules.KillingBlow || defenderImmuneKB ? 7 : ownRules.SecondKillingBlow ? 5 : 6;
        int heroicKillingBlowFrom = !ownRules.HeroicKillingBlow || defenderImmuneKB ? 7 : ownRules.SecondHeroicKillingBlow ? 5 : 6;

        // ── Armour saves (normal wounds only) ──────────────────────
        int defBaseArmour = cachedDefenderBaseArmour >= 0
            ? cachedDefenderBaseArmour
            : ComputeBaseArmour(defender);
        int armourSave = ArmourSaveNeeded(ownRules, ownRules.ArmourPiercing ?? 0,
            _repo.GetArmourSaveModifier(effectiveStrength), defender, defenderRules, defBaseArmour);

        // ── Invulnerable saves ─────────────────────────────────────
        // INVULNERABLE SAVES: the usable ones combine, never better than 4+ by combining (dodgeValue is by strike order, above).
        int wardValue = MagicalWardAgainst(defenderRules, magicalAttack);
        int regenValue = defenderRules.Regeneration ?? 7;
        int parryValue = cachedDefenderParry;
        bool flamingNegatesRegen = ownRules.FlamingAttacks && !defenderRules.ImmunityFlamingAttacks;

        // KILLING BLOW: no armour or Regeneration save, but the other invulnerable saves as normal.
        int nonRegenSave = InvulnerableSave.Combine(wardValue, parryValue, dodgeValue);
        int effectiveWard = flamingNegatesRegen
            ? nonRegenSave
            : InvulnerableSave.Combine(nonRegenSave, regenValue);

        // ── Strike ─────────────────────────────────────────────────
        var needed = new StrikeNeeds(toHitNeeded, hitReroll, toWoundNeeded, woundReroll,
            killingBlowFrom, heroicKillingBlowFrom, armourSave, nonRegenSave, effectiveWard);
        var struck = Strike(totalAttacks, needed, ownRules.PredatoryFighter && !isDeathblow, defender.TroopType, rng);

        // Daemon of Slaanesh: an additional Attack for each that caused an unsaved Wound, which "cannot generate further attacks".
        if (ownRules.AttackPerUnsavedWound && !isDeathblow && struck.Unsaved > 0)
            struck = struck.And(Strike(struck.Unsaved, needed, predatoryFighter: false, defender.TroopType, rng));

        // ── Wound allocation ───────────────────────────────────────
        int mwValue = ownRules.MultipleWounds ?? 1;
        string? mwRoll = ownRules.MultipleWoundsRoll;

        int finalWounds = AllocateWoundsToModels(
            struck.KillingBlows, struck.NonEligibleKB, struck.Normal,
            ref targetCursor, mwValue, mwRoll, rng);

        return new AttackResult
        {
            TotalHits = struck.Hits,
            TotalWoundsInflicted = struck.Wounds,
            KillingBlowWounds = struck.KillingBlows,
            UnsavedWounds = finalWounds
        };
    }

    /// <summary>
    /// Resolve impact hits (charge only).
    /// </summary>
    public int ResolveImpactHits(
        UnitConfiguration charger,
        UnitConfiguration target,
        CombatContext context,
        Random rng,
        int targetBaseArmour)
    {
        int impactHits = GetImpactHitCount(charger, rng);
        if (impactHits <= 0) return 0;

        // The body strikes the impact hits with its own rules: a mount, not its rider; a chariot's body, not its crew.
        var chargerRules = charger.BodyRules;
        var targetRules = target.EffectiveSpecialRules;

        int strength = charger.BodyStrength;
        if (context.CombatRound == 1 && chargerRules.MightyBlow.HasValue)
            strength += chargerRules.MightyBlow.Value;

        // OGRE CHARGE adds the current Rank Bonus, which a unit that charged this turn claims at most +2 of.
        if (chargerRules.OgreCharge)
            strength += charger.RankBonusFor(charging: true);

        if (chargerRules.Impale)
            strength += 1;

        var toWoundNeeded = _repo.GetToWoundRequirement(strength, target.BestT);
        int strengthMod = _repo.GetArmourSaveModifier(strength);

        if (!toWoundNeeded.CanSucceed) return 0;

        // FLAMING ATTACKS: "special attacks are unaffected", and IMPACT HITS take none of the model's attack rules.
        int impactWard = SpecialAttackSave(targetRules, flaming: false, afterTheTargetStrikes: false);

        int wounds = 0;
        for (int i = 0; i < impactHits; i++)
        {
            if (!toWoundNeeded.Roll(rng).Success) continue;

            int armourSave = target.EffectiveArmourSaveFast(targetBaseArmour, 0, strengthMod);
            if (armourSave <= 6 && rng.Next(1, 7) >= armourSave) continue;

            if (impactWard <= 6 && rng.Next(1, 7) >= impactWard) continue;

            wounds++;
        }

        return wounds;
    }

    /// <summary>
    /// Compute defender parry value for a given attacker weapon/rules combination.
    /// </summary>
    public int ComputeDefenderParry(
        UnitConfiguration defender,
        UnitConfiguration attacker,
        Weapon attackerWeapon,
        ParsedWeaponRules? attackerWeaponRules,
        CombatContext context,
        bool isAttackerSide)
    {
        bool isCharging = context.IsCharging(isAttackerSide);
        bool isBeingCharged = context.IsHoldingAgainstCharge(isAttackerSide);
        var profile = attacker.FighterProfile;
        int effectiveStrength = ComputeEffectiveStrength(
            attacker, defender, attackerWeapon, attackerWeaponRules, profile,
            false, isCharging, isBeingCharged, context.CombatRound);

        return ComputeDefenderParry(defender, effectiveStrength);
    }

    /// <summary>
    /// PARRY against a close combat attack at <paramref name="attackerStrength"/>: none against attacks "made at +3
    /// Strength over the model's own Strength value", nor for a mounted model.
    /// </summary>
    public int ComputeDefenderParry(UnitConfiguration defender, int attackerStrength)
    {
        // Own rule, weapon, and shield/buckler with a hand weapon — folded together by
        // UnitConfiguration so the roster sheet prints the figure this rolls against.
        var defenderWeapon = defender.GetSelectedResolvedWeapon()
            ?? _repo.GetWeapon(defender.SelectedWeapon);
        int parryValue = defender.BaseParry(defenderWeapon) ?? 7;

        if (attackerStrength >= defender.OwnStrength + 3 || defender.HasMount)
            parryValue = 7;

        return parryValue;
    }

    /// <summary>Compute base armour modifier for a unit from resolved armour data.</summary>
    public int ComputeBaseArmour(UnitConfiguration unit)
    {
        return unit.ComputeBaseArmourModifier();
    }

    // ─── What a roll needs ─────────────────────────────────────────
    // Shared by the rider's and the mount's attacks, the Deathblow and the Matchup band, so they cannot disagree.

    /// <summary>
    /// The D6 score <paramref name="striker"/> needs to hit: its WS with the modifier's bonus against the target's on the chart,
    /// each as a Daemon of Nurgle on the other side leaves it, then every To Hit modifier netted before the one clamp to 2-6.
    /// A fixed value stands instead. <paramref name="strikerRules"/> are the striking unit's own, its mount's attacks included.
    /// </summary>
    internal static int ToHitNeeded(IGameDataRepository repo, ProfileEntry striker, UnitModifier modifier,
        ParsedSpecialRules strikerRules, UnitConfiguration target, ParsedSpecialRules targetRules)
    {
        if (modifier.FixedToHit is { } fixedHit) return fixedHit;

        int strikerWS = WeaponSkillAgainst(targetRules, UnitModifier.Modified(striker.WS ?? 1, modifier.WeaponSkillBonus));
        // To-hit charts are plain scores, enforced when the chart is loaded.
        int chart = repo.GetToHitRequirement(strikerWS, WeaponSkillAgainst(strikerRules, target.BestWS)).FirstRoll ?? 6;
        return Math.Clamp(chart + (targetRules.Minus1ToBeHit ? 1 : 0) + (modifier.ToHitModifier ?? 0), 2, 6);
    }

    // Daemon of Nurgle: "Enemy models in base contact suffer -1 to their Weapon Skill"; no characteristic goes below 0.
    private static int WeaponSkillAgainst(ParsedSpecialRules enemyRules, int weaponSkill) =>
        enemyRules.Minus1WSToAttackers ? Math.Max(0, weaponSkill - 1) : weaponSkill;

    /// <summary>
    /// What an attack needs to wound: the chart's requirement, then POISONED ATTACKS, VAMPIRIC and the modifier netted into
    /// one step along its ladder, which spends a compound result's second roll first. A fixed value stands instead.
    /// </summary>
    internal static RollRequirement ToWoundNeeded(IGameDataRepository repo, int strength, ParsedSpecialRules attackRules,
        UnitModifier modifier, bool magicalAttack, UnitConfiguration target, ParsedSpecialRules targetRules)
    {
        if (modifier.FixedToWound is { } fixedWound) return RollRequirement.Plain(fixedWound);

        int steps = modifier.ToWoundModifier ?? 0;
        if (PoisonApplies(attackRules, targetRules)) steps--;
        // VAMPIRIC: "-1 To Wound rolls against them, unless they are using Magical Attacks or Flaming Attacks".
        if (targetRules.Vampiric && !magicalAttack && !attackRules.FlamingAttacks) steps++;
        return repo.GetToWoundRequirement(strength, target.BestT).Step(steps);
    }

    /// <summary>POISONED ATTACKS, against a target without Immunity (Poisoned Attacks).</summary>
    internal static bool PoisonApplies(ParsedSpecialRules attackRules, ParsedSpecialRules targetRules) =>
        attackRules.PoisonedAttacks && !targetRules.ImmunityPoisonedAttacks;

    /// <summary>HATRED re-rolls misses against its foe in the first round, and in every round from two or more sources.</summary>
    internal static bool HatredRerolls(ParsedSpecialRules attackRules, string? opponentFaction, UnitConfiguration opponent, bool isFirstRound) =>
        FactionRaces.HatredSources(attackRules, opponentFaction, opponent) >= (isFirstRound ? 1 : 2);

    /// <summary>
    /// The To Hit re-roll: misses for Hatred (<paramref name="hatred"/>), a modifier or Always Strikes First at the higher
    /// Initiative, 1s for Martial Prowess, against the hits Always Strikes Last re-rolls at the lower Initiative.
    /// </summary>
    internal static RerollKind ToHitReroll(ParsedSpecialRules attackRules, UnitModifier modifier, bool hatred,
        bool strikesFirst, bool strikesLast, int attackerI, int targetI) => Reroll(
            failures: hatred || modifier.RerollFailedToHit || (strikesFirst && attackerI > targetI),
            ones: attackRules.MartialProwess || attackRules.MartialMemories,
            forcedSuccesses: strikesLast && attackerI < targetI);

    /// <summary>
    /// The To Wound re-roll: failures for Flaming Attacks on a Flammable target, Poisoned Attacks from two sources or a
    /// modifier, 1s for Murderous Prowess, against the successes the target forces to be re-rolled.
    /// </summary>
    internal static RerollKind ToWoundReroll(ParsedSpecialRules attackRules, UnitModifier modifier, ParsedSpecialRules targetRules) => Reroll(
        failures: modifier.RerollFailedToWound
            || (attackRules.FlamingAttacks && targetRules.Flammable && !targetRules.ImmunityFlamingAttacks)
            || (attackRules.SecondPoisonedAttacks && !targetRules.ImmunityPoisonedAttacks),
        ones: attackRules.MurderousProwess || attackRules.MartialMemories,
        forcedSuccesses: targetRules.RerollSuccessfulWoundsAgainst);

    // RE-ROLL: a granted re-roll and one of successful rolls "cancel each other out and no re-rolls are made".
    private static RerollKind Reroll(bool failures, bool ones, bool forcedSuccesses)
    {
        var granted = failures ? RerollKind.Failures : ones ? RerollKind.Ones : RerollKind.None;
        if (!forcedSuccesses) return granted;
        return granted == RerollKind.None ? RerollKind.Successes : RerollKind.None;
    }

    /// <summary>
    /// The armour save <paramref name="target"/> needs, 7 or more for none. IGNORES ARMOUR SAVES leaves none "regardless of
    /// value", so not the Natural Armour that LIGHTNING ATTACKS alone still allow.
    /// </summary>
    internal static int ArmourSaveNeeded(ParsedSpecialRules attackRules, int armourPiercing, int strengthModifier,
        UnitConfiguration target, ParsedSpecialRules targetRules, int targetBaseArmour)
    {
        if (attackRules.IgnoresArmourSaves) return 7;
        int armour = !attackRules.LightningAttacks ? targetBaseArmour
            : targetRules.NaturalArmour is { } natural ? 7 - natural : 0;
        return target.EffectiveArmourSaveFast(armour, armourPiercing, strengthModifier);
    }

    // ─── Rolling ───────────────────────────────────────────────────

    /// <summary>Rolls one attack to hit, re-rolled at most once; the die returned is the one that stands.</summary>
    internal static (bool Hit, int Roll) RollHit(int needed, RerollKind reroll, Random rng)
    {
        int roll = rng.Next(1, 7);
        if (IsRerolled(reroll, IsHit(roll, needed), roll))
            roll = rng.Next(1, 7);
        return (IsHit(roll, needed), roll);
    }

    /// <summary>Rolls one hit to wound, re-rolled at most once; the die returned is the one that stands.</summary>
    internal static (bool Wounded, int Roll) RollWound(RollRequirement needed, RerollKind reroll, Random rng)
    {
        var (wounded, roll) = needed.Roll(rng);
        return IsRerolled(reroll, wounded, roll) ? needed.Roll(rng) : (wounded, roll);
    }

    private static bool IsHit(int roll, int needed) => roll == 6 || (roll != 1 && roll >= needed);

    private static bool IsRerolled(RerollKind reroll, bool success, int roll) => reroll switch
    {
        RerollKind.Failures => !success,
        RerollKind.Ones => roll == 1,
        RerollKind.Successes => success,
        _ => false,
    };

    // ─── Private helpers ───────────────────────────────────────────

    private int ComputeEffectiveI(UnitConfiguration unit, CombatContext context, bool isAttackerSide) =>
        CombatResolver.RiderInitiative(unit, CombatResolver.ResolveWeapon(unit, _repo).Rules,
            context.IsCharging(isAttackerSide), context.IsHoldingAgainstCharge(isAttackerSide),
            context.CombatRound);

    /// <summary>The Strength a group's attacks strike at against <paramref name="defender"/>, which the Matchup band states too.</summary>
    internal static int ComputeEffectiveStrength(
        UnitConfiguration attacker, UnitConfiguration defender,
        Weapon weapon, ParsedWeaponRules? weaponRules,
        ProfileEntry profile, bool isMountAttack,
        bool isCharging, bool isBeingCharged, int combatRound)
    {
        if (isMountAttack)
        {
            // A mount's Mighty Blow comes from the rules the book scopes to it — "Mighty Blow (2)
            // (War Boars only)" is the boar's, not the Orc's — and applies in the first round like
            // any other, per 2.32 p63 and 3.11 p64.
            var mountRules = attacker.MountSpecialRules;
            int mountBonus = combatRound == 1 ? mountRules.MightyBlow ?? 0 : 0;

            // Thunderous and Tusker Charge grant Mighty Blow in ANY turn the model charges, not
            // just the first round, so they are gated on the charge rather than the round.
            if (isCharging && mountRules.ThunderousCharge) mountBonus += 2;
            if (isCharging && mountRules.TuskerCharge) mountBonus += 1;

            return UnitModifier.Modified(profile.S ?? 3, attacker.WholeModelModifier.StrengthBonus) + mountBonus;
        }

        int weaponMB = 0;
        if (weaponRules?.MightyBlow != null)
        {
            bool applyWeaponMB = ParsedWeaponRules.Holds(
                weaponRules.MightyBlowCondition, isCharging, isBeingCharged, combatRound);

            if (applyWeaponMB && weaponRules.MightyBlowExcludesLightTargets)
            {
                bool targetIsLight = defender.TroopType.BaseType is
                    BaseTroopType.Infantry or BaseTroopType.Swarms or BaseTroopType.Shrine;
                if (targetIsLight)
                    applyWeaponMB = false;
            }

            if (applyWeaponMB)
                weaponMB = weaponRules.MightyBlow.Value;
        }

        return attacker.EffectiveStrength(weapon, isCharging, combatRound, weaponMB);
    }

    // What each roll of a group's attacks needs, the same for every attack it makes.
    private readonly record struct StrikeNeeds(
        int ToHit, RerollKind HitReroll, RollRequirement ToWound, RerollKind WoundReroll,
        int KillingBlowFrom, int HeroicKillingBlowFrom,
        int ArmourSave, int KillingBlowSave, int InvulnerableSave);

    // The hits and wounds of some attacks, and the wounds left unsaved, before Multiple Wounds.
    private readonly record struct StrikeResult(int Hits, int Wounds, int KillingBlows, int NonEligibleKB, int Normal)
    {
        public int Unsaved => KillingBlows + NonEligibleKB + Normal;

        public StrikeResult And(StrikeResult more) => new(Hits + more.Hits, Wounds + more.Wounds,
            KillingBlows + more.KillingBlows, NonEligibleKB + more.NonEligibleKB, Normal + more.Normal);
    }

    /// <summary>Rolls <paramref name="attacks"/> to hit, to wound and through the target's saves.</summary>
    private static StrikeResult Strike(int attacks, in StrikeNeeds needed, bool predatoryFighter, TroopTypeInfo targetType, Random rng)
    {
        int hits = RollToHit(attacks, needed.ToHit, needed.HitReroll, predatoryFighter, rng);
        var (wounds, killingBlows, nonEligibleKB, normal) = RollToWound(hits, needed.ToWound, needed.WoundReroll,
            needed.KillingBlowFrom, needed.HeroicKillingBlowFrom, targetType, rng);

        normal = RollSaves(normal, needed.ArmourSave, rng);
        killingBlows = RollSaves(killingBlows, needed.KillingBlowSave, rng);
        nonEligibleKB = RollSaves(nonEligibleKB, needed.KillingBlowSave, rng);
        normal = RollSaves(normal, needed.InvulnerableSave, rng);
        return new StrikeResult(hits, wounds, killingBlows, nonEligibleKB, normal);
    }

    private static int RollToHit(int attacks, int needed, RerollKind reroll, bool predatoryFighter, Random rng)
    {
        int hits = 0;
        int bonusAttacks = 0;

        for (int i = 0; i < attacks; i++)
        {
            var (hit, roll) = RollHit(needed, reroll, rng);
            if (!hit) continue;

            hits++;
            // The effect depends on the roll that stands, not the one originally thrown.
            if (predatoryFighter && roll == 6)
                bonusAttacks++;
        }

        for (int i = 0; i < bonusAttacks; i++)
        {
            if (RollHit(needed, reroll, rng).Hit) hits++;
        }

        return hits;
    }

    private static (int TotalWounds, int KillingBlows, int NonEligibleKB, int NormalWounds) RollToWound(
        int hits, RollRequirement toWoundNeeded, RerollKind reroll,
        int killingBlowFrom, int heroicKillingBlowFrom, TroopTypeInfo defenderType, Random rng)
    {
        int totalWounds = 0, killingBlows = 0, nonEligKB = 0, normalWounds = 0;

        if (!toWoundNeeded.CanSucceed)
            return (0, 0, 0, 0);

        for (int i = 0; i < hits; i++)
        {
            var (wounded, roll) = RollWound(toWoundNeeded, reroll, rng);
            if (!wounded) continue;

            totalWounds++;

            // Any effect that depends on a roll reads the result after re-rolls, never the
            // die originally thrown.
            bool isKB = roll >= killingBlowFrom;
            bool isHKB = roll >= heroicKillingBlowFrom;

            if (isKB || isHKB)
            {
                if (IsKBEligible(defenderType, isHKB))
                    killingBlows++;
                else
                    nonEligKB++;
            }
            else
            {
                normalWounds++;
            }
        }

        return (totalWounds, killingBlows, nonEligKB, normalWounds);
    }

    private static int RollSaves(int wounds, int saveNeeded, Random rng)
    {
        if (saveNeeded > 6) return wounds;
        int unsaved = 0;
        for (int i = 0; i < wounds; i++)
        {
            if (rng.Next(1, 7) >= saveNeeded) continue;
            unsaved++;
        }
        return unsaved;
    }

    /// <summary>
    /// MAGICAL ATTACKS: "a -1 penalty to Magical Wards" — a 3+ saves on a 4+, a 6+ not at all.
    /// The ward of <paramref name="targetRules"/> against an attack, magical or not.
    /// </summary>
    internal static int MagicalWardAgainst(ParsedSpecialRules targetRules, bool magicalAttack)
    {
        int ward = targetRules.MagicalWard ?? 7;
        return magicalAttack && ward <= 6 ? ward + 1 : ward;
    }

    /// <summary>
    /// DODGE: not against an attack that has Always Strikes First, nor for a model subject to
    /// Always Strikes Last (which Always Strikes First would cancel).
    /// </summary>
    internal static bool CanDodge(ParsedSpecialRules targetRules, bool attackStrikesFirst) =>
        !attackStrikesFirst && !(targetRules.AlwaysStrikesLast && !targetRules.AlwaysStrikesFirst);

    /// <summary>
    /// The target's Dodge against an attack, 7 where <see cref="CanDodge"/> bars it; with ELVEN GRACE's Dodge (6+)
    /// where the attack does not strike before the target (<paramref name="afterTheTargetStrikes"/>), combined with
    /// its own as DODGE "is cumulative with other sources of Dodge".
    /// </summary>
    internal static int DodgeAgainst(ParsedSpecialRules targetRules, bool attackStrikesFirst, bool afterTheTargetStrikes)
    {
        if (!CanDodge(targetRules, attackStrikesFirst)) return 7;
        int dodge = targetRules.Dodge ?? 7;
        // ELVEN GRACE: Dodge (6+) in close combat, "not against enemies that attack before the model".
        return afterTheTargetStrikes && targetRules.ElvenGrace ? InvulnerableSave.Combine(dodge, 6) : dodge;
    }

    /// <summary>
    /// The save against Impact Hits or a Stomp: the Magical Ward, not lowered (Magical Attacks leave special attacks
    /// unaffected), Dodge, and Regeneration unless the attack is Flaming, combined (<see cref="InvulnerableSave"/>). No Parry: they hit automatically.
    /// Elven Grace's Dodge (6+) counts only where the target has struck first (<paramref name="afterTheTargetStrikes"/>): a Stomp, which strikes last, not Impact Hits.
    /// </summary>
    internal static int SpecialAttackSave(ParsedSpecialRules targetRules, bool flaming, bool afterTheTargetStrikes)
    {
        int regeneration = flaming ? 7 : targetRules.Regeneration ?? 7;
        return InvulnerableSave.Combine(targetRules.MagicalWard ?? 7,
            DodgeAgainst(targetRules, attackStrikesFirst: false, afterTheTargetStrikes), regeneration);
    }

    /// <summary>
    /// Causes the unsaved wounds on <paramref name="cursor"/>, advancing it. MULTI-WOUND MODELS AND
    /// MULTI-WOUND WEAPONS: each wound is worked out on one model, assumed at its starting Wounds, and
    /// the unit keeps its spare wounds; so a Multiple Wounds roll causes at most a model's Wounds, and
    /// a Killing Blow slays a model, scoring its Wounds — never more than the unit has left.
    /// </summary>
    private static int AllocateWoundsToModels(
        int kbKills, int nonEligKBHits, int normalHits,
        ref CombatUnitState cursor,
        int mwValue, string? mwRoll, Random rng)
    {
        int finalWounds = 0;

        for (int i = 0; i < kbKills && cursor.CurrentModelCount > 0; i++)
            finalWounds += WoundOneModel(ref cursor, cursor.WoundsPerModel);

        for (int i = 0; i < nonEligKBHits && cursor.CurrentModelCount > 0; i++)
            finalWounds += WoundOneModel(ref cursor, 1);

        bool hasMultipleWounds = mwValue > 1 || mwRoll != null;
        for (int i = 0; i < normalHits && cursor.CurrentModelCount > 0; i++)
        {
            int damagePerHit = hasMultipleWounds
                ? (mwRoll != null ? DiceRoller.Roll(mwRoll, rng) : mwValue)
                : 1;

            finalWounds += WoundOneModel(ref cursor, damagePerHit);
        }

        return finalWounds;
    }

    // Causes wounds on one model at its starting Wounds: at most those, or what the unit has left. Returns the wounds caused.
    private static int WoundOneModel(ref CombatUnitState cursor, int wounds)
    {
        // A second model means the unit has a whole model's Wounds left; alone, the front model has what it has.
        int most = cursor.CurrentModelCount > 1 ? cursor.WoundsPerModel : cursor.WoundsOnPartialModel;
        int caused = Math.Clamp(wounds, 0, Math.Max(0, most));
        cursor.ApplyCasualties(caused);
        return caused;
    }

    // A troop type's own Impact Hits — a Chariot's D6 — arrive among its granted rules.
    private static int GetImpactHitCount(UnitConfiguration unit, Random rng) =>
        ImpactHitFormula.For(unit).Roll(rng);

    /// <summary>
    /// Tree Whack: each front-rank model nominates an enemy model, which takes an Initiative test and,
    /// failing it, suffers D6 wounds: at most its Wounds, or what <paramref name="targetCursor"/> has left.
    /// Saved by the Magical Ward, Regeneration and <paramref name="dodge"/> combined; no Parry, as it rolls no hit.
    /// </summary>
    private static AttackResult ResolveTreeWhacks(
        UnitConfiguration attacker, UnitConfiguration defender,
        ParsedSpecialRules defenderRules, int dodge, ref CombatUnitState targetCursor, Random rng)
    {
        int models = attacker.ModelsInFrontRank;
        // CHARACTERISTIC TESTS: against the highest of the model's values, its rider's or its mount's.
        int? defenderI = defender.InitiativeForTests;
        // A special attack, which MAGICAL ATTACKS leaves unaffected: the ward is not lowered.
        int effectiveWard = InvulnerableSave.Combine(defenderRules.MagicalWard ?? 7, defenderRules.Regeneration ?? 7, dodge);

        int totalWounds = 0;
        int totalHits = 0;

        for (int i = 0; i < models && targetCursor.CurrentModelCount > 0; i++)
        {
            if (CharacteristicTest.Roll(defenderI, rng)) continue;

            totalHits++;
            int damage = rng.Next(1, 7);

            int unsaved = 0;
            for (int w = 0; w < damage; w++)
            {
                if (effectiveWard <= 6 && rng.Next(1, 7) >= effectiveWard) continue;
                unsaved++;
            }

            totalWounds += WoundOneModel(ref targetCursor, unsaved);
        }

        return new AttackResult
        {
            TotalHits = totalHits,
            TotalWoundsInflicted = totalHits,
            UnsavedWounds = totalWounds
        };
    }

    private static bool IsKBEligible(TroopTypeInfo targetType, bool isHeroic)
    {
        if (isHeroic && targetType.BaseType != BaseTroopType.Swarms)
            return true;

        return targetType.BaseType is
            BaseTroopType.Infantry or
            BaseTroopType.Cavalry or
            BaseTroopType.WarBeasts;
    }
}
