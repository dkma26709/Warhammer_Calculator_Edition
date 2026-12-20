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
        int cachedAttackerI = -1)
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
        var aggMod = isRider ? attacker.AggregateModifier : null;
        bool isCharging = context.IsCharging(isAttackerSide);
        bool isBeingCharged = context.IsHoldingAgainstCharge(isAttackerSide);
        bool isFirstRound = context.CombatRound == 1;

        var weaponRules = isRider ? cachedWeaponRules : null;
        var profile = isMountAttack ? attacker.MountProfile! : attacker.FighterProfile;

        // ── Strike order ───────────────────────────────────────────
        // The Initiative the group strikes at: a rider's by RiderInitiative (a Swordmaster keeps its profile's), a mount's own.
        int effectiveAttackerI = cachedAttackerI >= 0
            ? cachedAttackerI
            : isRider && weaponRules != null
                ? CombatResolver.RiderInitiative(attacker, weaponRules, isCharging, isBeingCharged, context.CombatRound)
                : profile.I ?? 1;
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
        // "not against enemies that attack before the model": by strike order; blows struck together are not before.
        int dodgeValue = DodgeAgainst(defenderRules, strikesFirst,
            afterTheTargetStrikes: CombatResolver.StrikePriority(effectiveAttackerI, attackASF, attackASL)
                <= CombatResolver.StrikePriority(effectiveDefenderI, defenderRules.AlwaysStrikesFirst, defenderRules.AlwaysStrikesLast));

        // ── Tree Whack (replaces normal attacks) ──────────────────
        if (attacker.UseTreeWhack && ownRules.TreeWhack)
            return ResolveTreeWhacks(attacker, defender, defenderRules, dodgeValue, ref targetCursor, rng);

        // ── Primal Fury (Beastmen) ────────────────────────────────
        // PRIMAL FURY: a Leadership test at the start of every round; passed, Hatred, and on a double Frenzy too.
        bool primalFuryHatred = false;
        bool primalFuryFrenzy = false;
        if (ownRules.PrimalFury)
        {
            int d1 = rng.Next(1, 7);
            int d2 = rng.Next(1, 7);
            // The fighter's Leadership, as UnitConfiguration.Leadership; SPLIT PROFILE: never the mount's. A "-" counts as 0 and, like 1, always fails.
            int ld = attacker.FighterProfile.Ld ?? attacker.PrimaryProfile.Ld ?? 0;
            primalFuryHatred = ld > 1 && d1 + d2 <= ld;
            primalFuryFrenzy = primalFuryHatred && d1 == d2;
        }

        // ── Count attacks ──────────────────────────────────────────
        // Primal Fury's Frenzy: +1 Attack, a second one on a Frenzied model (FRENZY), supporting models only to their type's cap.
        int totalAttacks = CountAttacks(attacker, attackerRules, weaponRules,
            isCharging, context.CombatRound, isMountAttack, rng, primalFuryFrenzy ? 1 : 0);
        if (totalAttacks <= 0) return default;

        // ── Effective strength ─────────────────────────────────────
        int effectiveStrength = ComputeEffectiveStrength(
            attacker, defender, weapon, weaponRules, profile,
            isMountAttack, isCharging, isBeingCharged, context.CombatRound);

        // ── Roll to hit ────────────────────────────────────────────
        int defenderEffWS = defender.BestWS;
        if (defenderRules.Minus1WSToAttackers)
            defenderEffWS = Math.Max(1, defenderEffWS + 1);

        // To-hit charts are plain scores in every system, enforced when the chart is loaded,
        // so the existing clamp-at-6 arithmetic stays correct here.
        int toHitNeeded = _repo.GetToHitRequirement(profile.WS ?? 1, defenderEffWS).FirstRoll ?? 6;

        if (defenderRules.Minus1ToBeHit)
            toHitNeeded = Math.Min(toHitNeeded + 1, 6);

        string? opponentFaction = context.GetOpponentFactionKey(isAttackerSide);
        bool hatredApplies = ownRules.Hatred
            && FactionRaces.HatredApplies(ownRules.HatredTarget, opponentFaction);
        bool rerollMisses = (hatredApplies && (isFirstRound || ownRules.EternalHatred))
            || primalFuryHatred
            || (strikesFirst && effectiveAttackerI > effectiveDefenderI);
        bool rerollHits = strikesLast && effectiveAttackerI < effectiveDefenderI;

        // Ethereal is the whole model's, so its mount's attacks are magical too (attackerRules is the unit's for a mount).
        // A character's magic weapon is the rider's alone: magic items apply to the rider (WAR's Cavalry notes).
        bool magicalAttack = ownRules.HasMagicalAttacks || (isMountAttack && attackerRules.Ethereal)
            || (isRider && attacker.MagicWeaponMakesAttacksMagical);

        // ── Tier 3 roll modifiers (to-hit) ──────────────────────────
        if (aggMod?.FixedToHit is { } fixedHit)
            toHitNeeded = fixedHit;
        else if (aggMod?.ToHitModifier is { } hitMod)
            toHitNeeded = Math.Clamp(toHitNeeded + hitMod, 2, 6);
        if (aggMod is { RerollFailedToHit: true })
            rerollMisses = true;

        bool predatoryFighter = ownRules.PredatoryFighter;
        bool rerollOnesToHit = ownRules.MartialProwess || ownRules.MartialMemories;
        int hits = RollToHit(totalAttacks, toHitNeeded, rerollMisses, rerollHits, predatoryFighter, rerollOnesToHit, rng);
        if (hits == 0) return new AttackResult { TotalHits = 0 };

        // ── Roll to wound ──────────────────────────────────────────
        var toWound = _repo.GetToWoundRequirement(effectiveStrength, defender.BestT);
        int poisonMod = (ownRules.PoisonedAttacks && !defenderRules.ImmunityPoisonedAttacks) ? 1 : 0;
        int vampiricPenalty = defenderRules.Vampiric
            && !magicalAttack
            && !ownRules.FlamingAttacks ? 1 : 0;
        var effectiveToWound = toWound.Step(vampiricPenalty - poisonMod);

        // ── Tier 3 roll modifiers (to-wound) ─────────────────────────
        // A fixed requirement is a plain score by definition; a modifier is a step along the
        // chart's ladder, which spends a compound result's second roll first.
        if (aggMod?.FixedToWound is { } fixedWound)
            effectiveToWound = RollRequirement.Plain(fixedWound);
        else if (aggMod?.ToWoundModifier is { } woundMod)
            effectiveToWound = effectiveToWound.Step(woundMod);

        bool flamingReroll = ownRules.FlamingAttacks && defenderRules.Flammable && !defenderRules.ImmunityFlamingAttacks;
        if (aggMod is { RerollFailedToWound: true })
            flamingReroll = true;
        bool murderousProwess = ownRules.MurderousProwess || ownRules.MartialMemories;

        bool defenderImmuneKB = defenderRules.ImmunityKillingBlow;
        bool rerollSuccessfulWounds = defenderRules.RerollSuccessfulWoundsAgainst;

        var (totalWoundsRolled, killingBlows, nonEligibleKBWounds, normalWounds) =
            RollToWound(hits, effectiveToWound, flamingReroll, murderousProwess,
                ownRules.KillingBlow && !defenderImmuneKB,
                ownRules.HeroicKillingBlow && !defenderImmuneKB,
                defender.TroopType, rerollSuccessfulWounds, rng);

        // ── Armour saves (normal wounds only) ──────────────────────
        int ap = ownRules.ArmourPiercing ?? 0;
        int strengthMod = _repo.GetArmourSaveModifier(effectiveStrength);
        bool ignoresArmour = ownRules.IgnoresArmourSaves;
        bool lightningAttacks = ownRules.LightningAttacks;

        int defBaseArmour = cachedDefenderBaseArmour >= 0
            ? cachedDefenderBaseArmour
            : ComputeBaseArmour(defender);
        int unsavedNormal = RollArmourSaves(normalWounds, defender, defenderRules,
            ap, strengthMod, ignoresArmour, lightningAttacks, rng, defBaseArmour);

        // ── Invulnerable saves ─────────────────────────────────────
        // INVULNERABLE SAVES: the usable ones combine, never better than 4+ by combining (dodgeValue is by strike order, above).
        int wardValue = MagicalWardAgainst(defenderRules, magicalAttack);
        int regenValue = defenderRules.Regeneration ?? 7;
        int parryValue = cachedDefenderParry;
        bool flamingNegatesRegen = ownRules.FlamingAttacks && !defenderRules.ImmunityFlamingAttacks;

        // KILLING BLOW: no armour or Regeneration save, but the other invulnerable saves as normal.
        int nonRegenSave = InvulnerableSave.Combine(wardValue, parryValue, dodgeValue);
        int kbUnsaved = RollWardSaves(killingBlows, nonRegenSave, rng);
        int nonEligKBUnsaved = RollWardSaves(nonEligibleKBWounds, nonRegenSave, rng);

        int effectiveWard = flamingNegatesRegen
            ? nonRegenSave
            : InvulnerableSave.Combine(nonRegenSave, regenValue);
        int normalUnsaved = RollWardSaves(unsavedNormal, effectiveWard, rng);

        // ── Wound allocation ───────────────────────────────────────
        int mwValue = ownRules.MultipleWounds ?? 1;
        string? mwRoll = ownRules.MultipleWoundsRoll;

        int finalWounds = AllocateWoundsToModels(
            kbUnsaved, nonEligKBUnsaved, normalUnsaved,
            ref targetCursor, mwValue, mwRoll, rng);

        return new AttackResult
        {
            TotalHits = hits,
            TotalWoundsInflicted = totalWoundsRolled,
            KillingBlowWounds = kbUnsaved,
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

        int strength = charger.BodyProfile.S ?? charger.PrimaryProfile.S ?? 3;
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

        int defenderS = defender.FighterProfile.S ?? 3;
        if (attackerStrength >= defenderS + 3 || defender.HasMount)
            parryValue = 7;

        return parryValue;
    }

    /// <summary>Compute base armour modifier for a unit from resolved armour data.</summary>
    public int ComputeBaseArmour(UnitConfiguration unit)
    {
        return unit.ComputeBaseArmourModifier();
    }

    // ─── Private helpers ───────────────────────────────────────────

    private int ComputeEffectiveI(UnitConfiguration unit, CombatContext context, bool isAttackerSide) =>
        CombatResolver.RiderInitiative(unit, CombatResolver.ResolveWeapon(unit, _repo).Rules,
            context.IsCharging(isAttackerSide), context.IsHoldingAgainstCharge(isAttackerSide),
            context.CombatRound);

    private static int CountAttacks(
        UnitConfiguration attacker, ParsedSpecialRules rules,
        ParsedWeaponRules? weaponRules, bool isCharging, int combatRound,
        bool isMountAttack, Random rng, int extraAttacks)
    {
        if (isMountAttack) return attacker.MountAttacks();

        int? attacksOverride = null;
        if (rules.RandomAttacksRoll != null)
            attacksOverride = DiceRoller.Roll(rules.RandomAttacksRoll, rng);
        else if (rules.RandomAttacks.HasValue)
            attacksOverride = rules.RandomAttacks.Value;

        return attacker.TotalAttacks(isCharging, combatRound,
            (weaponRules?.ExtraAttacks ?? 0) + extraAttacks,
            weaponRules?.FightInExtraRanks ?? 0,
            attacksOverride);
    }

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

            return (profile.S ?? 3) + mountBonus;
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

    private static int RollToHit(int attacks, int needed, bool rerollMisses, bool rerollHits,
        bool predatoryFighter, bool rerollOnesToHit, Random rng)
    {
        int hits = 0;
        int bonusAttacks = 0;

        for (int i = 0; i < attacks; i++)
        {
            int roll = rng.Next(1, 7);
            bool hit = roll == 6 || (roll != 1 && roll >= needed);
            bool wasNatural6 = roll == 6;

            if (!hit && rerollMisses)
            {
                roll = rng.Next(1, 7);
                hit = roll == 6 || (roll != 1 && roll >= needed);
                wasNatural6 = roll == 6;
            }
            else if (!hit && roll == 1 && rerollOnesToHit)
            {
                roll = rng.Next(1, 7);
                hit = roll == 6 || (roll != 1 && roll >= needed);
                wasNatural6 = roll == 6;
            }
            else if (hit && rerollHits)
            {
                roll = rng.Next(1, 7);
                hit = roll == 6 || (roll != 1 && roll >= needed);
                wasNatural6 = roll == 6;
            }

            if (hit)
            {
                hits++;
                // wasNatural6 is refreshed in every re-roll branch above: the effect depends
                // on the roll that stands, not the one originally thrown.
                if (predatoryFighter && wasNatural6)
                    bonusAttacks++;
            }
        }

        for (int i = 0; i < bonusAttacks; i++)
        {
            int roll = rng.Next(1, 7);
            bool hit = roll == 6 || (roll != 1 && roll >= needed);

            if (!hit && rerollMisses)
            {
                roll = rng.Next(1, 7);
                hit = roll == 6 || (roll != 1 && roll >= needed);
            }
            else if (!hit && roll == 1 && rerollOnesToHit)
            {
                roll = rng.Next(1, 7);
                hit = roll == 6 || (roll != 1 && roll >= needed);
            }
            else if (hit && rerollHits)
            {
                roll = rng.Next(1, 7);
                hit = roll == 6 || (roll != 1 && roll >= needed);
            }

            if (hit) hits++;
        }

        return hits;
    }

    private static (int TotalWounds, int KillingBlows, int NonEligibleKB, int NormalWounds) RollToWound(
        int hits, RollRequirement toWoundNeeded, bool flamingReroll, bool rerollOnes,
        bool hasKB, bool hasHKB, TroopTypeInfo defenderType,
        bool rerollSuccessfulWounds, Random rng)
    {
        int totalWounds = 0, killingBlows = 0, nonEligKB = 0, normalWounds = 0;

        if (!toWoundNeeded.CanSucceed)
            return (0, 0, 0, 0);

        for (int i = 0; i < hits; i++)
        {
            var (wounded, roll) = toWoundNeeded.Roll(rng);

            if (!wounded && roll == 1 && rerollOnes)
            {
                (wounded, roll) = toWoundNeeded.Roll(rng);
            }
            else if (!wounded && flamingReroll)
            {
                (wounded, roll) = toWoundNeeded.Roll(rng);
            }

            if (!wounded) continue;

            if (rerollSuccessfulWounds)
            {
                (wounded, roll) = toWoundNeeded.Roll(rng);
                if (!wounded) continue;
            }

            totalWounds++;

            // Any effect that depends on a roll reads the result after re-rolls, never the
            // die originally thrown — so `roll` must stay the reassigned value above.
            bool isKB = hasKB && roll == 6;
            bool isHKB = hasHKB && roll == 6;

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

    private static int RollArmourSaves(
        int wounds, UnitConfiguration defender, ParsedSpecialRules defenderRules,
        int ap, int strengthMod,
        bool ignoresArmour, bool lightningAttacks, Random rng,
        int defenderBaseArmour)
    {
        int unsaved = 0;
        int armourSave = ignoresArmour ? 7 : defender.EffectiveArmourSaveFast(defenderBaseArmour, ap, strengthMod);

        for (int i = 0; i < wounds; i++)
        {
            if (ignoresArmour || lightningAttacks)
            {
                if (lightningAttacks && defenderRules.NaturalArmour.HasValue)
                {
                    int modNatSave = defenderRules.NaturalArmour.Value - strengthMod;
                    if (modNatSave >= 2 && rng.Next(1, 7) >= modNatSave)
                        continue;
                }
                unsaved++;
            }
            else
            {
                if (armourSave <= 6 && rng.Next(1, 7) >= armourSave)
                    continue;
                unsaved++;
            }
        }
        return unsaved;
    }

    private static int RollWardSaves(int wounds, int wardNeeded, Random rng)
    {
        if (wardNeeded > 6) return wounds;
        int unsaved = 0;
        for (int i = 0; i < wounds; i++)
        {
            if (rng.Next(1, 7) >= wardNeeded) continue;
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
