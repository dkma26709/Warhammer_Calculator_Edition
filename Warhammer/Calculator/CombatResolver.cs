using Warhammer.Calculator.Models;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;
using Warhammer.Services;

namespace Warhammer.Calculator;

public class CombatResolver
{
    private readonly IGameDataRepository _repo;
    private readonly AttackResolver _attackResolver;

    public CombatResolver(IGameDataRepository repo)
    {
        _repo = repo;
        _attackResolver = new AttackResolver(repo);
    }

    /// <summary>
    /// Pre-build attack groups and cache weapon lookups. Call once before the simulation loop.
    /// </summary>
    public List<AttackGroup> PrepareAttackGroups(
        UnitConfiguration attacker, UnitConfiguration defender, CombatContext context)
    {
        return BuildAttackGroups(attacker, defender, context);
    }

    /// <summary>
    /// Attack groups for a multi-round combat, one set per distinct round context.
    /// </summary>
    /// <remarks>
    /// A group caches values that depend on the round and on who charged — strike order, the
    /// defender's effective Initiative, and the parry — so a set built for the charge round
    /// cannot be reused once the charge has lapsed or a first-round-only modifier has expired.
    /// Two sets cover any combat: every round after the first is resolved with the same
    /// context (nobody charging, round greater than one) and no weapon condition tells round
    /// two apart from round five.
    /// </remarks>
    public RoundGroupSets PrepareRoundGroups(
        UnitConfiguration attacker, UnitConfiguration defender, CombatContext context, int maxRounds)
    {
        var opening = BuildAttackGroups(attacker, defender, context);
        if (maxRounds <= 1)
            return new RoundGroupSets(opening, opening);

        var laterContext = context with { CombatRound = 2, Charge = ChargeState.Neither };
        return new RoundGroupSets(opening, BuildAttackGroups(attacker, defender, laterContext));
    }

    /// <summary>
    /// Resolve a single combat round. Creates internal casualty state and restores
    /// ModelCount after the round (safe for repeated single-round iterations).
    /// </summary>
    public RoundResult ResolveRound(
        UnitConfiguration attacker,
        UnitConfiguration defender,
        CombatContext context,
        List<AttackGroup> groups,
        Random rng)
    {
        int origAttModels = attacker.ModelCount;
        int origDefModels = defender.ModelCount;
        var attackerState = new CombatUnitState(attacker.ModelCount, attacker.BestW);
        var defenderState = new CombatUnitState(defender.ModelCount, defender.BestW);

        try
        {
            return ResolveRound(attacker, defender, context, groups, rng,
                ref attackerState, ref defenderState);
        }
        finally
        {
            attacker.ModelCount = origAttModels;
            defender.ModelCount = origDefModels;
        }
    }

    /// <summary>
    /// Resolve a single combat round with caller-provided casualty state.
    /// ModelCount on both units is updated to reflect casualties; the caller
    /// is responsible for restoring them if needed.
    /// </summary>
    public RoundResult ResolveRound(
        UnitConfiguration attacker,
        UnitConfiguration defender,
        CombatContext context,
        List<AttackGroup> groups,
        Random rng,
        ref CombatUnitState attackerState,
        ref CombatUnitState defenderState)
    {
        int attackerWoundsDealt = 0;
        int defenderWoundsDealt = 0;
        int attModelsAtStart = attackerState.CurrentModelCount;
        int defModelsAtStart = defenderState.CurrentModelCount;

        // THE RED THIRST counts the models a side's riders slew, a body's blows only where the rider is that body.
        bool attackerSlew = false, defenderSlew = false;

        // Phase 1: Impact Hits, from whichever side charged. On a counter-charge both sides
        // deliver them, and they land together — one side's casualties must not thin the
        // other's impact hits, so both are rolled before either is applied.
        bool attackerCharging = context.IsCharging(isAttackerSide: true);
        bool defenderCharging = context.IsCharging(isAttackerSide: false);

        if (attackerCharging || defenderCharging)
        {
            int fromAttacker = attackerCharging
                ? _attackResolver.ResolveImpactHits(attacker, defender, context, rng,
                    _attackResolver.ComputeBaseArmour(defender))
                : 0;
            int fromDefender = defenderCharging
                ? _attackResolver.ResolveImpactHits(defender, attacker, context, rng,
                    _attackResolver.ComputeBaseArmour(attacker))
                : 0;

            int cappedFromAttacker = Math.Min(fromAttacker, defenderState.TotalRemainingHP);
            int cappedFromDefender = Math.Min(fromDefender, attackerState.TotalRemainingHP);

            attackerSlew |= defenderState.ApplyCasualties(cappedFromAttacker) > 0 && !attacker.BodyIsTheMount;
            defenderSlew |= attackerState.ApplyCasualties(cappedFromDefender) > 0 && !defender.BodyIsTheMount;

            attackerWoundsDealt += cappedFromAttacker;
            defenderWoundsDealt += cappedFromDefender;

            attacker.ModelCount = attackerState.CurrentModelCount;
            defender.ModelCount = defenderState.CurrentModelCount;
        }

        // Phase 2-3: Melee attacks in strike order (groups are pre-sorted by Priority desc).
        // Groups at the same Priority strike simultaneously — casualties are applied
        // only between initiative steps, not within them.
        int attModelsBeforeMelee = attackerState.CurrentModelCount;
        int defModelsBeforeMelee = defenderState.CurrentModelCount;

        int gi = 0;
        while (gi < groups.Count)
        {
            int currentPriority = groups[gi].Priority;

            // Sync model counts for this initiative step
            attacker.ModelCount = attackerState.CurrentModelCount;
            defender.ModelCount = defenderState.CurrentModelCount;

            int stepAttackerWounds = 0;
            int stepDefenderWounds = 0;

            // Allocation cursors: each unit's casualties as this step's attacks land on it, so a
            // later group causes no more wounds than an earlier one left the unit.
            var attackerCursor = attackerState;
            var defenderCursor = defenderState;

            // Resolve all groups at this initiative simultaneously
            while (gi < groups.Count && groups[gi].Priority == currentPriority)
            {
                var group = groups[gi];
                gi++;

                // Skip if the attacking unit has no models left
                if (group.IsAttackerSide && attackerState.CurrentModelCount <= 0) continue;
                if (!group.IsAttackerSide && defenderState.CurrentModelCount <= 0) continue;
                // Skip if the target unit has no models left
                if (group.IsAttackerSide && defenderState.CurrentModelCount <= 0) continue;
                if (!group.IsAttackerSide && attackerState.CurrentModelCount <= 0) continue;

                ref var targetCursor = ref group.IsAttackerSide ? ref defenderCursor : ref attackerCursor;
                int targetModels = targetCursor.CurrentModelCount;
                var weapon = group.Weapon ?? _repo.GetHandWeapon();
                var result = _attackResolver.ResolveAttacks(
                    group.Unit, group.Opponent, weapon, context,
                    group.IsMountAttack, group.IsAttackerSide,
                    group.CachedWeaponRules, group.CachedDefenderParry,
                    rng, ref targetCursor,
                    group.CachedDefenderBaseArmour, group.CachedEffectiveDefenderI, group.Initiative);

                if (!group.IsMountAttack && targetCursor.CurrentModelCount < targetModels)
                {
                    if (group.IsAttackerSide) attackerSlew = true;
                    else defenderSlew = true;
                }

                if (group.IsAttackerSide)
                    stepAttackerWounds += result.UnsavedWounds;
                else
                    stepDefenderWounds += result.UnsavedWounds;
            }

            // Apply this step's casualties, which come to where the allocation cursors stopped
            int cappedAtt = Math.Min(stepAttackerWounds, defenderState.TotalRemainingHP);
            int cappedDef = Math.Min(stepDefenderWounds, attackerState.TotalRemainingHP);

            defenderState.ApplyCasualties(cappedAtt);
            attackerState.ApplyCasualties(cappedDef);

            attackerWoundsDealt += cappedAtt;
            defenderWoundsDealt += cappedDef;
        }

        // Phase 3.5: Deathblow — dying models get one last strike.
        // Use actual models killed during melee (not wounds, which may differ for multi-wound models).
        int attModelsKilledInMelee = attModelsBeforeMelee - attackerState.CurrentModelCount;
        int defModelsKilledInMelee = defModelsBeforeMelee - defenderState.CurrentModelCount;

        attackerWoundsDealt += ResolveDeathblows(groups, true, attModelsKilledInMelee, context, rng, ref defenderState);
        defenderWoundsDealt += ResolveDeathblows(groups, false, defModelsKilledInMelee, context, rng, ref attackerState);

        // Phase 4: Stomps
        attacker.ModelCount = attackerState.CurrentModelCount;
        defender.ModelCount = defenderState.CurrentModelCount;

        int stompAttWounds = ResolveStomp(attacker, defender, context, rng);
        int stompDefWounds = ResolveStomp(defender, attacker, context, rng);

        int cappedStompAtt = Math.Min(stompAttWounds, defenderState.TotalRemainingHP);
        int cappedStompDef = Math.Min(stompDefWounds, attackerState.TotalRemainingHP);

        attackerSlew |= defenderState.ApplyCasualties(cappedStompAtt) > 0 && !attacker.BodyIsTheMount;
        defenderSlew |= attackerState.ApplyCasualties(cappedStompDef) > 0 && !defender.BodyIsTheMount;

        attackerWoundsDealt += cappedStompAtt;
        defenderWoundsDealt += cappedStompDef;

        // Phase 4.5: the Curse of the Necropolis, for every model lost this round
        var (attackerCurse, defenderCurse) = ResolveCurses(
            attacker, attModelsAtStart - attackerState.CurrentModelCount, ref attackerState,
            defender, defModelsAtStart - defenderState.CurrentModelCount, ref defenderState, rng);
        attackerWoundsDealt += attackerCurse;
        defenderWoundsDealt += defenderCurse;

        // Sync final model counts for CR calculation (rank bonus, fear US)
        attacker.ModelCount = attackerState.CurrentModelCount;
        defender.ModelCount = defenderState.CurrentModelCount;

        // Phase 5: Combat Resolution
        var attackerBreakdown = ComputeCombatRes(attacker, defender, attackerWoundsDealt, context, isAttacker: true);
        var defenderBreakdown = ComputeCombatRes(defender, attacker, defenderWoundsDealt, context, isAttacker: false);

        int attackerCR = attackerBreakdown.Total();
        int defenderCR = defenderBreakdown.Total();

        // Musician tiebreaker, from a unit with models left
        bool attackerWipedOut = attackerState.CurrentModelCount <= 0;
        bool defenderWipedOut = defenderState.CurrentModelCount <= 0;
        bool attackerMusician = attacker.HasMusician && !attackerWipedOut;
        bool defenderMusician = defender.HasMusician && !defenderWipedOut;
        if (attackerCR == defenderCR)
        {
            if (attackerMusician && !defenderMusician)
            {
                attackerBreakdown.MusicianBonus = 1;
                attackerCR += 1;
            }
            else if (defenderMusician && !attackerMusician)
            {
                defenderBreakdown.MusicianBonus = 1;
                defenderCR += 1;
            }
        }

        return new RoundResult
        {
            AttackerWoundsDealt = attackerWoundsDealt,
            DefenderWoundsDealt = defenderWoundsDealt,
            AttackerCombatRes = attackerCR,
            DefenderCombatRes = defenderCR,
            AttackerBreakdown = attackerBreakdown,
            DefenderBreakdown = defenderBreakdown,
            AttackerSlewAModel = attackerSlew,
            DefenderSlewAModel = defenderSlew,
            Winner = RoundWinnerOf(attackerWipedOut, defenderWipedOut, attackerCR, defenderCR)
        };
    }

    /// <summary>
    /// WIPEOUT: a side wiped out loses whatever the score, and both wiped out is a draw; otherwise
    /// the higher combat result wins.
    /// </summary>
    public static RoundWinner RoundWinnerOf(bool attackerWipedOut, bool defenderWipedOut, int attackerCR, int defenderCR)
    {
        if (attackerWipedOut || defenderWipedOut)
            return attackerWipedOut && defenderWipedOut ? RoundWinner.Draw
                : attackerWipedOut ? RoundWinner.Defender : RoundWinner.Attacker;
        return attackerCR > defenderCR ? RoundWinner.Attacker
            : attackerCR < defenderCR ? RoundWinner.Defender
            : RoundWinner.Draw;
    }

    // ─── Attack Groups ─────────────────────────────────────────────

    /// <summary>
    /// Strike order: groups sort by this descending and equal values strike simultaneously.
    /// Always Strikes First and Always Strikes Last cancel each other out.
    /// </summary>
    public static int StrikePriority(int initiative, bool alwaysStrikesFirst, bool alwaysStrikesLast)
    {
        if (alwaysStrikesFirst && alwaysStrikesLast) return initiative;
        if (alwaysStrikesFirst) return 100 + initiative;
        if (alwaysStrikesLast) return -100 + initiative;
        return initiative;
    }

    /// <summary>
    /// The Initiative a unit's rider strikes at, its fighter's (<see cref="UnitConfiguration.FighterProfile"/>) with the
    /// modifiers' Initiative bonus and the charge's +1: its weapon's modifiers apply on top, except to a Swordmaster.
    /// </summary>
    public static int RiderInitiative(UnitConfiguration unit, ParsedWeaponRules weaponRules,
        bool isCharging, bool isBeingCharged, int combatRound)
    {
        int baseI = StrikingInitiative(unit.FighterProfile, unit.AggregateModifier, isCharging);
        return unit.FighterRules.Swordmaster
            ? baseI
            : weaponRules.ApplyToInitiative(baseI, isCharging, isBeingCharged, combatRound);
    }

    /// <summary>The Initiative a unit's mount strikes at: its own, with the bonuses the whole model has and the charge's +1.</summary>
    public static int MountInitiative(UnitConfiguration unit, bool isCharging) =>
        StrikingInitiative(unit.MountProfile!, unit.WholeModelModifier, isCharging);

    // STRIKING ORDER: "Models that charged the same turn add +1 to their Initiative."
    private static int StrikingInitiative(ProfileEntry striker, UnitModifier modifier, bool isCharging) =>
        UnitModifier.Modified(striker.I ?? 1, (modifier.InitiativeBonus ?? 0) + (isCharging ? 1 : 0));

    private List<AttackGroup> BuildAttackGroups(
        UnitConfiguration attacker, UnitConfiguration defender, CombatContext context)
    {
        var groups = new List<AttackGroup>(4);

        AddRiderGroup(groups, attacker, defender, isAttackerSide: true, context);
        AddMountGroup(groups, attacker, defender, isAttackerSide: true, context);
        AddRiderGroup(groups, defender, attacker, isAttackerSide: false, context);
        AddMountGroup(groups, defender, attacker, isAttackerSide: false, context);

        groups.Sort((a, b) => b.Priority.CompareTo(a.Priority));

        return groups;
    }

    private void AddRiderGroup(List<AttackGroup> groups,
        UnitConfiguration unit, UnitConfiguration opponent,
        bool isAttackerSide, CombatContext context)
    {
        var weapon = ResolveWeapon(unit, _repo);
        var weaponRules = weapon.Rules;

        bool isCharging = context.IsCharging(isAttackerSide);
        bool isBeingCharged = context.IsHoldingAgainstCharge(isAttackerSide);
        var unitRules = unit.FighterRules;
        int effectiveI = RiderInitiative(unit, weaponRules, isCharging, isBeingCharged, context.CombatRound);

        int defenderParry = _attackResolver.ComputeDefenderParry(opponent, unit, weapon, weaponRules, context, isAttackerSide);
        int defenderBaseArmour = _attackResolver.ComputeBaseArmour(opponent);

        groups.Add(new AttackGroup
        {
            Unit = unit,
            Opponent = opponent,
            Weapon = weapon,
            IsMountAttack = false,
            IsAttackerSide = isAttackerSide,
            Initiative = effectiveI,
            HasASF = unitRules.AlwaysStrikesFirst,
            HasASL = unitRules.AlwaysStrikesLast,
            CachedWeaponRules = weaponRules,
            CachedDefenderParry = defenderParry,
            CachedDefenderBaseArmour = defenderBaseArmour,
            CachedEffectiveDefenderI = OpponentInitiative(opponent, isAttackerSide, context)
        });
    }

    private void AddMountGroup(List<AttackGroup> groups,
        UnitConfiguration unit, UnitConfiguration opponent, bool isAttackerSide, CombatContext context)
    {
        // A crew that fights in its body's place has already fought as the rider.
        if (!unit.HasMount || unit.CrewFightsAsRider) return;

        groups.Add(new AttackGroup
        {
            Unit = unit,
            Opponent = opponent,
            Weapon = null,
            IsMountAttack = true,
            IsAttackerSide = isAttackerSide,
            Initiative = MountInitiative(unit, context.IsCharging(isAttackerSide)),
            // WAR's Cavalry notes: a rider's Always Strikes First is not its mount's; Always Strikes Last is the whole model's.
            HasASF = unit.MountSpecialRules.AlwaysStrikesFirst,
            HasASL = unit.EffectiveSpecialRules.AlwaysStrikesLast || unit.MountSpecialRules.AlwaysStrikesLast,
            CachedWeaponRules = null,
            CachedDefenderParry = 7,
            CachedDefenderBaseArmour = _attackResolver.ComputeBaseArmour(opponent),
            CachedEffectiveDefenderI = OpponentInitiative(opponent, isAttackerSide, context)
        });
    }

    // The Initiative the opponent's rider strikes at, which the attacker's re-rolls compare with.
    private int OpponentInitiative(UnitConfiguration opponent, bool isAttackerSide, CombatContext context) =>
        RiderInitiative(opponent, ResolveWeapon(opponent, _repo).Rules,
            context.IsCharging(!isAttackerSide), context.IsHoldingAgainstCharge(!isAttackerSide), context.CombatRound);

    /// <summary>
    /// Resolve a unit's selected weapon to a domain Weapon object.
    /// Uses resolved unit path first, falls back to enum key lookup.
    /// </summary>
    public static Weapon ResolveWeapon(UnitConfiguration unit, IGameDataRepository repo)
    {
        // Try resolved weapon from Unit domain object
        var resolved = unit.GetSelectedResolvedWeapon();
        if (resolved != null) return resolved;

        // Fall back to repository lookup by enum key
        var weapon = repo.GetWeapon(unit.SelectedWeapon);
        if (weapon != null) return weapon;

        // Final fallback: hand weapon
        return repo.GetHandWeapon();
    }

    // ─── Deathblow ─────────────────────────────────────────────────

    /// <summary>
    /// DEATHBLOW: each model slain by close combat attacks makes "a single Attack back", as its side's riders strike.
    /// Causes the unsaved wounds on <paramref name="targetState"/> and returns them.
    /// </summary>
    private int ResolveDeathblows(List<AttackGroup> groups, bool isAttackerSide, int slain,
        CombatContext context, Random rng, ref CombatUnitState targetState)
    {
        if (slain <= 0 || targetState.CurrentModelCount <= 0) return 0;

        foreach (var group in groups)
        {
            if (group.IsMountAttack || group.IsAttackerSide != isAttackerSide) continue;
            if (!group.Unit.FighterRules.Deathblow) return 0;

            return _attackResolver.ResolveAttacks(
                group.Unit, group.Opponent, group.Weapon ?? _repo.GetHandWeapon(), context,
                isMountAttack: false, isAttackerSide, group.CachedWeaponRules, group.CachedDefenderParry,
                rng, ref targetState,
                group.CachedDefenderBaseArmour, group.CachedEffectiveDefenderI, group.Initiative,
                deathblows: slain).UnsavedWounds;
        }

        return 0;
    }

    // ─── Curse of the Necropolis ───────────────────────────────────

    /// <summary>
    /// CURSE OF THE NECROPOLIS: each cursed model removed from play causes its hits on the enemy unit, both sides'
    /// at once; a curse that slays a cursed enemy sets off that one's. Causes the unsaved wounds on both states and
    /// returns what each side caused.
    /// </summary>
    internal (int FromFirst, int FromSecond) ResolveCurses(
        UnitConfiguration first, int firstLost, ref CombatUnitState firstState,
        UnitConfiguration second, int secondLost, ref CombatUnitState secondState, Random rng)
    {
        int fromFirst = 0, fromSecond = 0;
        while (firstLost > 0 || secondLost > 0)
        {
            int onSecond = Math.Min(CurseWounds(first, firstLost, second, rng), secondState.TotalRemainingHP);
            int onFirst = Math.Min(CurseWounds(second, secondLost, first, rng), firstState.TotalRemainingHP);

            secondLost = secondState.ApplyCasualties(onSecond);
            firstLost = firstState.ApplyCasualties(onFirst);

            fromFirst += onSecond;
            fromSecond += onFirst;
        }

        return (fromFirst, fromSecond);
    }

    private int CurseWounds(UnitConfiguration cursed, int lost, UnitConfiguration target, Random rng)
    {
        if (lost <= 0 || cursed.NecropolisCurse is not { } curse) return 0;

        int hits = 0;
        for (int m = 0; m < lost; m++)
            hits += DiceRoller.Roll(curse.Hits, rng);

        var toWoundNeeded = _repo.GetToWoundRequirement(curse.Strength, target.BestT);
        if (!toWoundNeeded.CanSucceed) return 0;

        // Its Wounds "have the Ignores Armour Saves special rule"; a curse is no attack to parry or dodge, nor magical.
        var targetRules = target.EffectiveSpecialRules;
        int save = InvulnerableSave.Combine(targetRules.MagicalWard ?? 7, targetRules.Regeneration ?? 7);

        int wounds = 0;
        for (int i = 0; i < hits; i++)
        {
            if (!toWoundNeeded.Roll(rng).Success) continue;
            if (save <= 6 && rng.Next(1, 7) >= save) continue;
            wounds++;
        }

        return wounds;
    }

    // ─── Stomps ────────────────────────────────────────────────────

    /// <summary>
    /// Stomps: one by each fighting-rank model with the Stomp special rule, the hits its rule's
    /// brackets give (a roll made for each model), against a unit whose Line of Sight is 1 or
    /// less — 3 or less when the stomper is a Monster — at the Strength of the model's body, a
    /// ridden monster's rather than its rider's. None from a unit with no models left.
    /// </summary>
    private int ResolveStomp(UnitConfiguration stomper, UnitConfiguration target,
        CombatContext context, Random rng, int targetBaseArmour = -1)
    {
        int stompers = stomper.ModelsInFrontRank;
        if (stompers <= 0) return 0;

        var stomperRules = stomper.EffectiveSpecialRules;
        if (!stomperRules.Stomp.HasValue && stomperRules.StompRoll == null) return 0;

        int reach = stomper.TroopType.BaseType == BaseTroopType.Monster ? 3 : 1;
        if (target.LineOfSight > reach) return 0;

        var targetRules = target.EffectiveSpecialRules;

        // STOMP: "A model with this special rule can make a Stomp".
        int stompHits = 0;
        for (int m = 0; m < stompers; m++)
            stompHits += stomperRules.Stomp ?? DiceRoller.Roll(stomperRules.StompRoll!, rng);

        // The Stomp is the monster's, which its troop type grants: Imrik stomps at his Star Dragon's S7.
        int strength = stomper.BodyStrength;
        // The body's own rules arm it, not a rider's: Azhag's Mighty Blow is not his Skullmuncha's.
        var bodyRules = stomper.BodyRules;
        if (context.CombatRound == 1 && bodyRules.MightyBlow.HasValue)
            strength += bodyRules.MightyBlow.Value;

        var toWoundNeeded = _repo.GetToWoundRequirement(strength, target.BestT);
        int strengthMod = _repo.GetArmourSaveModifier(strength);

        if (!toWoundNeeded.CanSucceed) return 0;

        // FLAMING ATTACKS: "special attacks are unaffected", and a STOMP takes none of the model's attack rules.
        int ward = AttackResolver.SpecialAttackSave(targetRules, flaming: false, afterTheTargetStrikes: true);

        int baseArmour = targetBaseArmour >= 0 ? targetBaseArmour : _attackResolver.ComputeBaseArmour(target);

        int wounds = 0;
        for (int i = 0; i < stompHits; i++)
        {
            if (!toWoundNeeded.Roll(rng).Success) continue;

            int armourSave = target.EffectiveArmourSaveFast(baseArmour, 0, strengthMod);
            if (armourSave <= 6 && rng.Next(1, 7) >= armourSave) continue;

            if (ward <= 6 && rng.Next(1, 7) >= ward) continue;

            wounds++;
        }

        return wounds;
    }

    // ─── Combat Resolution ─────────────────────────────────────────

    private static MutableBreakdown ComputeCombatRes(
        UnitConfiguration unit, UnitConfiguration opponent,
        int woundsDealt, CombatContext context, bool isAttacker)
    {
        bool isCharging = context.IsCharging(isAttacker);

        // A unit with no models left scores only the wounds it dealt.
        if (unit.ModelCount <= 0)
            return new MutableBreakdown { Wounds = woundsDealt };

        var unitRules = unit.EffectiveSpecialRules;
        var opponentRules = opponent.EffectiveSpecialRules;

        int unitUS = unit.ModelCount * unit.UnitStrengthPerModel;
        int oppUS = opponent.ModelCount * opponent.UnitStrengthPerModel;

        double fearBonus = 0;
        bool causesFear = unitRules.Fear || unitRules.Terror || CausesFearByFlames(unit, opponent, opponentRules);

        if (!causesFear && opponentRules.FearElves)
        {
            string? unitFaction = isAttacker ? context.AttackerFactionKey : context.DefenderFactionKey;
            if (FactionRaces.IsElf(unitFaction))
                causesFear = true;
        }

        if (causesFear)
        {
            // "If the majority of the models in a unit cause Fear, they also gain the
            // Immunity (Fear) special rule, and thus the Combat Resolution bonus of their
            // Fear-causing enemies is ignored for that unit." HasFearImmunity covers every
            // route to that: the rule stated on the entry, causing Fear, and Immunity (Psychology).
            if (!opponentRules.HasFearImmunity)
                fearBonus = unitUS >= 2 * oppUS ? 2 : 1;
        }

        return new MutableBreakdown
        {
            Wounds = woundsDealt,
            RankBonus = unit.RankBonusFor(isCharging),
            StandardBearer = unit.HasStandardBearer ? 1 : 0,
            ChargeBonus = isCharging ? 1 : 0,
            FearBonus = fearBonus,
            // OUTNUMBER: "+1 combat result for having more Unit Strength than your enemy", never claimed against the Virtue of Discipline.
            OutnumberBonus = unitUS > oppUS && !opponentRules.VirtueOfDiscipline ? 1 : 0
        };
    }

    // FLAMING ATTACKS: they "cause Fear in War Beasts, Cavalry, Chariots and Flammable creatures".
    private static bool CausesFearByFlames(UnitConfiguration unit, UnitConfiguration opponent, ParsedSpecialRules opponentRules) =>
        (opponentRules.Flammable
            || opponent.TroopType.BaseType is BaseTroopType.WarBeasts or BaseTroopType.Cavalry or BaseTroopType.Chariot)
        && !opponentRules.ImmunityFlamingAttacks
        && unit.FightsWithFlamingAttacks;

    // ─── Types ─────────────────────────────────────────────────────

    /// <summary>
    /// The attack groups for the charge round and for every round after it.
    /// </summary>
    public sealed record RoundGroupSets(List<AttackGroup> Opening, List<AttackGroup> Later)
    {
        /// <summary>The groups to resolve <paramref name="round"/> with.</summary>
        public List<AttackGroup> For(int round) => round <= 1 ? Opening : Later;
    }

    public class AttackGroup
    {
        public UnitConfiguration Unit { get; init; } = null!;
        public UnitConfiguration Opponent { get; init; } = null!;
        public Weapon? Weapon { get; init; }
        public bool IsMountAttack { get; init; }
        public bool IsAttackerSide { get; init; }
        public int Initiative { get; init; }
        public bool HasASF { get; init; }
        public bool HasASL { get; init; }
        public ParsedWeaponRules? CachedWeaponRules { get; init; }
        public int CachedDefenderParry { get; init; }
        public int CachedDefenderBaseArmour { get; init; }
        public int CachedEffectiveDefenderI { get; init; }

        public int Priority => StrikePriority(Initiative, HasASF, HasASL);
    }
}
