using Warhammer.Calculator;
using Warhammer.Calculator.Models;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;
using Warhammer.Services;

namespace Warhammer.Tests;

/// <summary>
/// What a custom modifier of the Matchup page does, by the WAR rule each test names. Requirements are read off
/// <see cref="EffectiveStatsCalculator"/>, which shares the engine's helpers; a roll the engine makes is scripted.
/// </summary>
public class CustomModifierRulesTests
{
    private static readonly EffectiveStatsCalculator Calculator = new(TestHelpers.Repo);

    // Serves the scripted dice in order, then the fallback for every later roll.
    private sealed class ScriptedDice(int fallback, params int[] rolls) : Random
    {
        private int _next;
        public override int Next(int minValue, int maxValue) => _next < rolls.Length ? rolls[_next++] : fallback;
    }

    private static UnitConfiguration Unit(string? rules = null, int ws = 4, int s = 3, int t = 3, int i = 3, int a = 1,
        int models = 10, string troopType = "Infantry", UnitModifier? custom = null)
    {
        var unit = new UnitConfiguration(TestHelpers.MakeUnit(troopType: troopType, ws: ws, s: s, t: t, i: i, a: a, specialRules: rules))
            { ModelCount = models, Frontage = Math.Min(models, 5) };
        if (custom != null) unit.Modifiers.Add(custom);
        return unit;
    }

    // A WS3 S3 T3 W3 I3 rider on a T6 W6 dragon, its WS5 S5 I4 A4.
    private static UnitConfiguration DragonRider(string? rules = null) =>
        new(TestHelpers.MakeUnit(name: "Lord", troopType: "Monster (Character)", ws: 3, s: 3, t: 4, w: 3, i: 3, a: 1, unitSize: "1",
            specialRules: rules, mount: "Dragon",
            mountProfile: new ProfileEntry { Name = "Dragon", M = 6, WS = 5, S = 5, T = 6, W = 6, I = 4, A = 4 })) { ModelCount = 1, Frontage = 1 };

    private static UnitModifier Grants(ParsedSpecialRules rules) => new() { Label = "Custom", Source = "Manual", RuleOverrides = rules };

    private static UnitConfiguration With(UnitConfiguration unit, UnitModifier custom)
    {
        unit.Modifiers.Add(custom);
        return unit;
    }

    private static UnitConfiguration Bearing(UnitConfiguration unit, string category, UnitModifier effect)
    {
        unit.SelectedMagicItems.Add(new SelectedMagicItem { Name = "Item", Category = category, PointsCost = 10, Modifier = effect });
        return unit;
    }

    private static EffectiveStats Band(UnitConfiguration unit, UnitConfiguration opponent,
        ChargeState charge = ChargeState.Neither, string? opponentFaction = null) =>
        Calculator.Compute(unit, opponent, charge, isAttackerSide: true, opponentFaction);

    private static AttackResult Strike(UnitConfiguration attacker, UnitConfiguration defender, Random dice,
        int round = 1, bool mount = false, string? defenderFaction = null)
    {
        var resolver = new AttackResolver(TestHelpers.Repo);
        var (weapon, rules) = (TestHelpers.Repo.GetWeapon(attacker.SelectedWeapon) ?? TestHelpers.Repo.GetHandWeapon(),
            CombatResolver.ResolveWeapon(attacker, TestHelpers.Repo).Rules);
        return resolver.ResolveAttacks(attacker, defender, weapon,
            new CombatContext { CombatRound = round, DefenderFactionKey = defenderFaction }, mount, isAttackerSide: true,
            rules, 7, dice, resolver.ComputeBaseArmour(defender));
    }

    private static RoundResult Round(UnitConfiguration attacker, UnitConfiguration defender, Random dice,
        ChargeState charge = ChargeState.Neither)
    {
        var resolver = new CombatResolver(TestHelpers.Repo);
        var context = new CombatContext { Charge = charge, CombatRound = 1 };
        return resolver.ResolveRound(attacker, defender, context, resolver.PrepareAttackGroups(attacker, defender, context), dice);
    }

    // ─── 1–4: the attack rolls ───────────────────────────────────

    // 1. TO HIT: the attacker's Weapon Skill, its bonus included: WS5 against WS4 hits on 3+.
    [Theory]
    [InlineData(null, 4)]
    [InlineData(1, 3)]
    [InlineData(-2, 4)]   // WS2 against WS4 is still a 4+
    [InlineData(-3, 5)]
    public void AWeaponSkillBonus_CountsInItsOwnToHitRoll(int? bonus, int needed)
    {
        var unit = Unit(custom: new UnitModifier { WeaponSkillBonus = bonus });
        var opponent = Unit(t: 3);

        Assert.Equal(needed, Band(unit, opponent).ToHitNeeded);
        // The engine agrees: ten attacks all rolling what is needed hit, all rolling one less miss.
        Assert.Equal(10, Strike(unit, opponent, new ScriptedDice(needed)).TotalHits);
        Assert.Equal(0, Strike(unit, opponent, new ScriptedDice(needed - 1)).TotalHits);
    }

    // 2. MODIFYING DICE ROLLS: "+1 modifier means that where the roll might normally require 4+, you now only need 3+".
    [Fact]
    public void ARollModifier_IsStatedInWarsSign_AndSavedAsBefore()
    {
        var modifier = new UnitModifier { ToHitModifier = -1, ToWoundModifier = 2 };

        Assert.Equal((1, -2), (modifier.ToHitBonus, modifier.ToWoundBonus));
        Assert.Equal("+1 to hit · −2 to wound", Armoury.EffectText(modifier));
        Assert.Equal(3, Band(Unit(custom: new UnitModifier { ToHitModifier = -1 }), Unit()).ToHitNeeded);
        Assert.Null(new UnitModifier().ToHitBonus);
    }

    // 3. MODIFYING DICE ROLLS: a -1 and a +1 cancel out, also where the roll is at the end of its scale.
    [Fact]
    public void RollModifiers_AreNettedBeforeTheRollIsClamped()
    {
        // WS1 against WS5 is a 6+; "-1 To Hit" on the target and +1 on the attacker leave it there.
        var shrouded = Unit(ws: 5, custom: Grants(new ParsedSpecialRules { Minus1ToBeHit = true }));
        Assert.Equal(6, Band(Unit(ws: 1, custom: new UnitModifier { ToHitModifier = -1 }), shrouded).ToHitNeeded);

        // S6 against T3 is a 2+; Poisoned Attacks' +1 To Wound and a -1 leave it there.
        var poisoned = Unit("Poisoned Attacks", s: 6, custom: new UnitModifier { ToWoundModifier = 1 });
        Assert.Equal("2+", Band(poisoned, Unit()).ToWoundNeeded.ToString());
    }

    // 4. RE-ROLL: a granted re-roll and one of successful rolls "cancel each other out and no re-rolls are made".
    [Fact]
    public void AGrantedAndAForcedReroll_CancelOut_ToHit()
    {
        UnitConfiguration Slow(bool reroll) => Unit("Always Strikes Last", i: 1, models: 1, custom: new UnitModifier { RerollFailedToHit = reroll });
        var quick = Unit(i: 5);

        Assert.Equal(RerollKind.Successes, Band(Slow(false), quick).ToHitReroll);
        Assert.Equal(RerollKind.None, Band(Slow(true), quick).ToHitReroll);
        // The miss stands, and so does the hit.
        Assert.Equal(0, Strike(Slow(true), quick, new ScriptedDice(1, 3, 6)).TotalHits);
        Assert.Equal(1, Strike(Slow(true), quick, new ScriptedDice(1, 4, 1)).TotalHits);
    }

    // RE-ROLL, on the wound roll: against a target whose foes re-roll successful To Wound rolls.
    [Theory]
    [InlineData(false, new[] { 6, 4, 1 }, 0)]  // the forced re-roll loses the wound
    [InlineData(true, new[] { 6, 4, 1 }, 1)]   // cancelled: the wound stands
    [InlineData(true, new[] { 6, 3, 6 }, 0)]   // cancelled: the failure stands
    public void AGrantedAndAForcedReroll_CancelOut_ToWound(bool reroll, int[] dice, int wounds)
    {
        var unit = Unit(models: 1, custom: new UnitModifier { RerollFailedToWound = reroll });
        var target = Unit(custom: Grants(new ParsedSpecialRules { RerollSuccessfulWoundsAgainst = true }));

        Assert.Equal(reroll ? RerollKind.None : RerollKind.Successes, Band(unit, target).ToWoundReroll);
        Assert.Equal(wounds, Strike(unit, target, new ScriptedDice(1, dice)).TotalWoundsInflicted);
    }

    // ─── 5–9: a rule from a second source ────────────────────────

    // 5. FRENZY from two or more sources "gains an additional +1 Attack", one more however many: A1 fights with 3.
    [Theory]
    [InlineData(null, 0, 1)]
    [InlineData("Frenzy", 0, 2)]
    [InlineData(null, 1, 2)]
    [InlineData("Frenzy", 1, 3)]
    [InlineData("Frenzy", 2, 3)]
    [InlineData(null, 2, 3)]
    public void Frenzy_FromASecondSource_AddsOneMoreAttack(string? rules, int modifiers, int attacks)
    {
        var unit = Unit(rules, models: 1);
        for (int n = 0; n < modifiers; n++) unit.Modifiers.Add(Grants(new ParsedSpecialRules { Frenzy = true }));

        Assert.Equal(attacks, unit.TotalAttacks(isCharging: false, combatRound: 1));
    }

    // FRENZY: Primal Fury's temporary one is one more source, so on two others it adds nothing.
    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 3)]
    [InlineData(2, 3)]
    public void PrimalFurysFrenzy_NeverMakesAThirdAttack(int others, int attacks)
    {
        var gor = Unit("Primal Fury", models: 1);
        for (int n = 0; n < others; n++) gor.Modifiers.Add(Grants(new ParsedSpecialRules { Frenzy = true }));

        // A double 3 passes on Ld 7 for Frenzy, and every attack then hits on a 6.
        Assert.Equal(attacks, Strike(gor, Unit(models: 30), new ScriptedDice(6, 3, 3), round: 2).TotalHits);
    }

    // 6. HATRED from two sources "may re-roll failed To Hit rolls in every turn against that foe, not just the first".
    [Theory]
    [InlineData(false, 1, 1)]
    [InlineData(false, 2, 0)]
    [InlineData(true, 1, 1)]
    [InlineData(true, 2, 1)]
    public void Hatred_FromASecondSource_RerollsInEveryRound(bool custom, int round, int hits)
    {
        var unit = Unit("Hatred", models: 1);
        if (custom) unit.Modifiers.Add(Grants(new ParsedSpecialRules { Hatred = true }));

        Assert.Equal(hits, Strike(unit, Unit(), new ScriptedDice(1, 1, 6), round).TotalHits);
    }

    // 7. POISONED ATTACKS from two sources "may also re-roll failed To Wound rolls", but not against Immunity (Poisoned Attacks).
    [Theory]
    [InlineData(false, null, RerollKind.None)]
    [InlineData(true, null, RerollKind.Failures)]
    [InlineData(true, "Immunity (Poisoned Attacks)", RerollKind.None)]
    public void PoisonedAttacks_FromASecondSource_RerollFailuresToWound(bool custom, string? targetRules, RerollKind reroll)
    {
        var unit = Unit("Poisoned Attacks", models: 1);
        if (custom) unit.Modifiers.Add(Grants(new ParsedSpecialRules { PoisonedAttacks = true }));
        var target = Unit(targetRules);

        Assert.Equal(reroll, Band(unit, target).ToWoundReroll);
        Assert.Equal(targetRules is null, Band(unit, target).HasPoison);
        // S3 against T3 wounds on 3+ with poison: a 2 fails, and its re-roll wounds on a 6.
        Assert.Equal(reroll == RerollKind.Failures ? 1 : 0, Strike(unit, target, new ScriptedDice(1, 6, 2, 6)).TotalWoundsInflicted);
    }

    // 8. KILLING BLOW from two sources takes effect "on the To Wound roll of a 5+ rather than a 6"; it and Heroic Killing Blow are two rules.
    [Theory]
    [InlineData("Killing Blow", null, 5, 3, 0)]
    [InlineData("Killing Blow", "Killing Blow", 5, 3, 1)]
    [InlineData("Killing Blow", "Killing Blow", 4, 3, 0)]
    [InlineData("Heroic Killing Blow", "Heroic Killing Blow", 5, 3, 1)]
    [InlineData("Killing Blow", "Heroic Killing Blow", 5, 3, 0)]
    [InlineData("Killing Blow", "Killing Blow", 5, 5, 0)]  // S3 against T5 wounds on a 6: a 5 wounds nothing to begin with
    public void KillingBlow_FromASecondSource_TakesEffectOnAFive(string rules, string? custom, int woundRoll, int toughness, int killingBlows)
    {
        var unit = Unit(rules, models: 1);
        if (custom != null) unit.Modifiers.Add(Grants(ParsedSpecialRules.Parse(custom)));

        Assert.Equal(killingBlows, Strike(unit, Unit(t: toughness), new ScriptedDice(1, 6, woundRoll)).KillingBlowWounds);
    }

    // 9. HATRED: each source hates its own foe, so Hatred (Dwarfs) and a custom Hatred are two against Dwarfs, one against the Empire.
    [Theory]
    [InlineData("the-empire", 1, 1)]
    [InlineData("the-empire", 2, 0)]
    [InlineData("dwarfs", 1, 1)]
    [InlineData("dwarfs", 2, 1)]
    public void HatredSources_KeepTheirOwnTargets(string opponent, int round, int hits)
    {
        var unit = Unit("Hatred (Dwarfs)", models: 1, custom: Grants(new ParsedSpecialRules { Hatred = true }));

        Assert.Equal(hits, Strike(unit, Unit(), new ScriptedDice(1, 1, 6), round, defenderFaction: opponent).TotalHits);
        Assert.Equal(opponent == "dwarfs" ? 2 : 1, FactionRaces.HatredSources(unit.EffectiveSpecialRules, opponent));
    }

    // "From two or more different sources": a list that repeats a rule is one source; the units whose differently named rules make two are these
    // (Ku'gath and N'Kari with a second Hatred, of another foe; by foe, and with the mounts, in WarFactionRulesTests).
    [Fact]
    public async Task OneListOfRules_IsOneSource()
    {
        static bool HasASecondSource(ParsedSpecialRules rules) => rules.SecondFrenzy || rules.SecondPoisonedAttacks
            || rules.SecondKillingBlow || rules.SecondHeroicKillingBlow || rules.OtherHatredTargets.Count > 0;

        Assert.False(HasASecondSource(ParsedSpecialRules.Parse("Frenzy, Hatred, Hatred (Dwarfs), Killing Blow, Killing Blow")));

        var doubled = new List<string>();
        foreach (var faction in TestHelpers.Repo.AllFactions)
            foreach (var unit in await TestHelpers.Repo.GetUnitsAsync(faction))
            {
                var picked = new UnitConfiguration(unit);
                if (HasASecondSource(picked.EffectiveSpecialRules) || HasASecondSource(picked.FighterRules)) doubled.Add(unit.Name);
            }
        Assert.Equal(
            ["Black Guard of Naggarond", "Karanak", "Kouran Darkhand", "Ku'gath Plaguefather", "Longbeards", "Malekith", "Malus Darkblade",
                "N'Kari", "Rot Fly of Nurgle", "Skarbrand"],
            doubled.Order(StringComparer.Ordinal));
    }

    // ─── 10–13: rules that clash ─────────────────────────────────

    // 10. MULTIPLE WOUNDS: "use only the highest possible set before rolling".
    [Theory]
    [InlineData("D3", "6", 6, null)]
    [InlineData("6", "D3", 6, null)]
    [InlineData("D3", "2", null, "D3")]
    [InlineData("2", "D3", null, "D3")]
    [InlineData("D3", "D6", null, "D6")]
    [InlineData("D3", "3", 3, null)]
    [InlineData("2", "3", 3, null)]
    [InlineData("D3", null, null, "D3")]
    public void MultipleWounds_KeepTheHighestSet(string rule, string? custom, int? expected, string? expectedRoll)
    {
        var unit = Unit($"Multiple Wounds ({rule})");
        if (custom != null) unit.Modifiers.Add(Grants(ParsedSpecialRules.Parse($"Multiple Wounds ({custom})")));

        Assert.Equal((expected, expectedRoll), (unit.EffectiveSpecialRules.MultipleWounds, unit.EffectiveSpecialRules.MultipleWoundsRoll));
    }

    // 11. IGNORES ARMOUR SAVES "ignore all armour saves regardless of value", Natural Armour against Lightning Attacks included.
    [Theory]
    [InlineData("Lightning Attacks", false, 4)]
    [InlineData("Lightning Attacks", true, 7)]
    [InlineData("Lightning Attacks, Armour Piercing (1)", false, 5)]  // ARMOUR PIERCING worsens any armour save
    public void IgnoresArmourSaves_BeatsLightningAttacksExceptionForNaturalArmour(string rules, bool custom, int save)
    {
        var scaly = Unit("Natural Armour (4+)");
        var lightning = Unit(rules, custom: Grants(new ParsedSpecialRules { IgnoresArmourSaves = custom }));

        Assert.Equal(save, Band(scaly, lightning).ArmourSave);
        // One hit and one wound, then the save on a die of 6.
        lightning.ModelCount = lightning.Frontage = 1;
        Assert.Equal(custom ? 1 : 0, Strike(lightning, scaly, new ScriptedDice(6)).UnsavedWounds);
    }

    // 12. FEAR: a unit immune to Fear gives no bonus, and FRENZY, UNBREAKABLE and so UNSTABLE carry Immunity (Psychology).
    [Theory]
    [InlineData("Frenzy")]
    [InlineData("Unbreakable")]
    [InlineData("Unstable")]
    [InlineData("Fear")]
    [InlineData("Terror")]
    [InlineData("Immunity (Psychology)")]
    public void AFearsomeFoe_ScoresNothingAgainstAUnitImmuneToFear(string rules)
    {
        var dice = new ScriptedDice(1);
        double Bonus(UnitConfiguration opponent) => Round(Unit("Fear", a: 0), opponent, dice).AttackerBreakdown.FearBonus;

        Assert.Equal(1, Bonus(Unit(a: 0)));
        Assert.Equal(0, Bonus(Unit(rules, a: 0)));
        // Granted by a custom modifier, by its rule alone as ModifierEditor sets it.
        var parsed = ParsedSpecialRules.Parse(rules);
        var granted = new ParsedSpecialRules { Frenzy = parsed.Frenzy, Fear = parsed.Fear, Terror = parsed.Terror,
            Unbreakable = parsed.Unbreakable, Unstable = parsed.Unstable, ImmunityFear = rules.StartsWith("Immunity") };
        Assert.Equal(0, Bonus(Unit(a: 0, custom: Grants(granted))));
    }

    // 13. FLAMING ATTACKS: they "cause Fear in War Beasts, Cavalry, Chariots and Flammable creatures".
    [Theory]
    [InlineData("War Beasts", null, 1)]
    [InlineData("Cavalry", null, 1)]
    [InlineData("Chariot", null, 1)]
    [InlineData("Infantry", "Flammable", 1)]
    [InlineData("Infantry", null, 0)]
    [InlineData("Monstrous Cavalry", null, 0)]
    [InlineData("Cavalry", "Immunity (Flaming Attacks)", 0)]
    [InlineData("Cavalry", "Frenzy", 0)]
    public void FlamingAttacks_CauseFearInTheTroopTypesNamed(string troopType, string? rules, int bonus)
    {
        var torches = Unit(a: 0, models: 5, custom: Grants(new ParsedSpecialRules { FlamingAttacks = true }));
        var target = Unit(rules, a: 0, models: 5, troopType: troopType);

        Assert.Equal(bonus, Round(torches, target, new ScriptedDice(1)).AttackerBreakdown.FearBonus);
    }

    // FLAMING ATTACKS on a mount cause Fear where the mount fights.
    [Theory]
    [InlineData(1, 1)]
    [InlineData(0, 0)]
    public void AMountsFlamingAttacks_CauseFearOnlyIfItFights(int mountAttacks, int bonus)
    {
        var riders = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Cavalry", a: 0, specialRules: "Flaming Attacks (Nightmare only)",
            mountProfile: new ProfileEntry { Name = "Nightmare", M = 8, WS = 3, S = 3, T = 3, W = 1, I = 3, A = mountAttacks }))
            { ModelCount = 5, Frontage = 5 };

        // Unit Strength 10 against 6, short of the double that makes the bonus 2.
        Assert.Equal(bonus, Round(riders, Unit(a: 0, models: 6, troopType: "War Beasts"), new ScriptedDice(1)).AttackerBreakdown.FearBonus);
    }

    // ─── 14–16: whose modifiers ──────────────────────────────────

    // 14. CAVALRY: an effect on characteristics or dice rolls affects "both the rider and mount", magic items "only apply to the rider".
    [Fact]
    public void AMount_FightsWithCustomModifiers_NotItsRidersMagicItems()
    {
        var target = Unit(ws: 5, t: 6, models: 30);
        // The dragon's WS5 S5 A4 hits WS5 on 4+ and wounds T6 on 5+; with +1 WS, S and A: 3+, 4+ and five attacks.
        var bonus = new UnitModifier { WeaponSkillBonus = 1, StrengthBonus = 1, AttacksBonus = 1, InitiativeBonus = 1 };
        var custom = With(DragonRider(), bonus);
        var item = Bearing(DragonRider(), MagicItemCategories.EnchantedItem, bonus);

        Assert.Equal((5, 4), (custom.MountAttacks(), item.MountAttacks()));
        Assert.Equal((5, 4), (CombatResolver.MountInitiative(custom, isCharging: false), CombatResolver.MountInitiative(item, isCharging: false)));
        Assert.Equal(5, Strike(custom, target, new ScriptedDice(3), mount: true).TotalHits);
        Assert.Equal(0, Strike(item, target, new ScriptedDice(3), mount: true).TotalHits);
        Assert.Equal(5, Strike(custom, target, new ScriptedDice(4), mount: true).TotalWoundsInflicted);
        Assert.Equal(0, Strike(item, target, new ScriptedDice(4), mount: true).TotalWoundsInflicted);
    }

    // CAVALRY: "their dice rolls affect both the rider and mount", but special rules "only apply to the rider".
    [Fact]
    public void AMount_RollsWithCustomRollModifiers_NotWithGrantedRules()
    {
        var target = Unit(ws: 5, t: 5, models: 30);
        AttackResult Dragon(UnitModifier custom, Random dice) => Strike(With(DragonRider(), custom), target, dice, mount: true);

        Assert.Equal(4, Dragon(new UnitModifier { ToHitModifier = -1 }, new ScriptedDice(3)).TotalHits);
        Assert.Equal(4, Dragon(new UnitModifier { FixedToHit = 2, FixedToWound = 2 }, new ScriptedDice(2)).TotalWoundsInflicted);
        Assert.Equal(4, Dragon(new UnitModifier { FixedToHit = 2, ToWoundModifier = -1 }, new ScriptedDice(3)).TotalWoundsInflicted);
        // Four misses and their re-rolls: 1 6 1 6 1 6 1 6.
        Assert.Equal(4, Dragon(new UnitModifier { RerollFailedToHit = true }, new ScriptedDice(1, 1, 6, 1, 6, 1, 6, 1, 6)).TotalHits);
        Assert.Equal(0, Dragon(Grants(new ParsedSpecialRules { KillingBlow = true }), new ScriptedDice(6)).KillingBlowWounds);
    }

    // CAVALRY: a mount whose A is "–" makes no attacks, whatever the bonus.
    [Fact]
    public void AMountWithoutAnAttacksValue_GainsNone()
    {
        var chariot = new UnitConfiguration(TestHelpers.MakeUnit(troopType: "Cavalry",
            mountProfile: new ProfileEntry { Name = "Steed", M = 8, WS = 3, S = 3, T = 3, W = 1, I = 3, A = null })) { ModelCount = 5, Frontage = 5 };

        Assert.Equal(0, With(chariot, new UnitModifier { AttacksBonus = 2 }).MountAttacks());
    }

    // 15. SPLIT PROFILE: "always use the highest Weapon Skill, Toughness and Wounds value from either the rider or the mount", each with its own bonuses.
    [Theory]
    [InlineData(false, 5, 6)]  // the rider's WS4 and T5 with an item, below the dragon's 5 and 6
    [InlineData(true, 6, 7)]   // a custom modifier is the dragon's too
    public void WeaponSkillAndToughnessInDefence_AreTheHigherOfRiderAndMount(bool custom, int weaponSkill, int toughness)
    {
        var bonus = new UnitModifier { WeaponSkillBonus = 1, ToughnessBonus = 1 };
        var rider = custom ? With(DragonRider(), bonus) : Bearing(DragonRider(), MagicItemCategories.Talisman, bonus);

        Assert.Equal((weaponSkill, toughness), (rider.BestWS, rider.BestT));
    }

    // 16. SPLIT PROFILE, on Wounds: the rider's W3 and the dragon's W6.
    [Theory]
    [InlineData(false, 1, 6)]
    [InlineData(true, 1, 7)]
    [InlineData(false, 4, 7)]  // the rider's W7 is the higher
    [InlineData(true, -9, 1)]  // never a model already slain
    public void Wounds_AreTheHigherOfRiderAndMount(bool custom, int wounds, int expected)
    {
        var bonus = new UnitModifier { WoundsBonus = wounds };
        var rider = custom ? With(DragonRider(), bonus) : Bearing(DragonRider(), MagicItemCategories.Talisman, bonus);

        Assert.Equal(expected, rider.BestW);
    }

    // CHARACTERISTIC TESTS take the highest value: the rider's I3 or the dragon's I4, each with its own bonuses.
    [Theory]
    [InlineData(false, 4)]
    [InlineData(true, 5)]
    public void InitiativeForTests_TakesTheMountsWithTheWholeModelsBonus(bool custom, int expected)
    {
        var bonus = new UnitModifier { InitiativeBonus = 1 };
        var rider = custom ? With(DragonRider(), bonus) : Bearing(DragonRider(), MagicItemCategories.Talisman, bonus);

        Assert.Equal(expected, rider.InitiativeForTests);
    }

    // ─── 17–18: Strength beyond the weapon ───────────────────────

    // 17. IMPACT HITS and STOMP strike at "the Strength of the model": S3 wounds T4 on 5+, S4 on 4+. A magic weapon's bonus is its attacks' alone.
    [Theory]
    [InlineData("Impact Hits (1)", "custom", 5)]
    [InlineData("Impact Hits (1)", MagicItemCategories.Talisman, 5)]
    [InlineData("Impact Hits (1)", MagicItemCategories.MagicWeapon, 0)]
    [InlineData("Impact Hits (1)", null, 0)]
    [InlineData("Stomp (1)", "custom", 5)]
    [InlineData("Stomp (1)", MagicItemCategories.MagicWeapon, 0)]
    [InlineData("Stomp (1)", null, 0)]
    public void ImpactHitsAndStomps_StrikeAtTheModelsRaisedStrength(string rule, string? source, int wounds)
    {
        var bonus = new UnitModifier { StrengthBonus = 1 };
        var unit = Unit(rule, a: 0, troopType: "Monstrous Infantry", models: 5);
        if (source == "custom") unit.Modifiers.Add(bonus);
        else if (source != null) Bearing(unit, source, bonus);

        // Every die a 4: one automatic hit for each of the five models.
        Assert.Equal(wounds, Round(unit, Unit(a: 0, t: 4), new ScriptedDice(4), ChargeState.AttackerCharged).AttackerWoundsDealt);
    }

    // IMPACT HITS, STOMP: where the mount is the body, its Strength takes the whole model's bonus, not the rider's items'.
    [Fact]
    public void TheBodysStrength_IsTheMounts_WithTheWholeModelsBonus()
    {
        var bonus = new UnitModifier { StrengthBonus = 1 };

        Assert.Equal(5, DragonRider().BodyStrength);
        Assert.Equal(6, With(DragonRider(), bonus).BodyStrength);
        Assert.Equal(5, Bearing(DragonRider(), MagicItemCategories.Talisman, bonus).BodyStrength);
    }

    // IMPACT HITS: "any special rules or bonuses that apply to the model's normal attacks do not apply", such as a modifier to its rolls.
    [Fact]
    public void ImpactHits_TakeNoRollModifiers()
    {
        var unit = Unit("Impact Hits (1)", a: 0, models: 5, custom: new UnitModifier { ToWoundModifier = -1, RerollFailedToWound = true });

        Assert.Equal(0, Round(unit, Unit(a: 0), new ScriptedDice(3), ChargeState.AttackerCharged).AttackerWoundsDealt);
    }

    // 18. PARRY fails against +3 Strength "over the model's own Strength value", which a bonus raises but a magic weapon does not.
    [Theory]
    [InlineData(null, 7)]
    [InlineData("custom", 5)]
    [InlineData(MagicItemCategories.Talisman, 5)]
    [InlineData(MagicItemCategories.MagicWeapon, 7)]
    public void Parry_ComparesWithTheModelsRaisedStrength(string? source, int save)
    {
        var bonus = new UnitModifier { StrengthBonus = 1 };
        var parrying = Unit("Parry (5+)", s: 3);
        if (source == "custom") parrying.Modifiers.Add(bonus);
        else if (source != null) Bearing(parrying, source, bonus);

        Assert.Equal(save, Band(parrying, Unit(s: 6)).WardSave);
    }

    // DEATHBLOW: "a single Attack back", which hits and wounds as the model's attacks do: WS4 S4 against WS5 T4 needs 4+ and 4+.
    [Theory]
    [InlineData(null, null, null, 4, true)]
    [InlineData(null, null, null, 3, false)]
    [InlineData(null, 2, 1, 3, true)]                 // WS6 and S5: 3+ and 3+
    [InlineData("Poisoned Attacks", 2, null, 3, true)]
    [InlineData("Poisoned Attacks", null, null, 3, false)]
    public void Deathblow_StrikesWithTheModelsModifiers(string? rules, int? weaponSkill, int? strength, int die, bool wounds)
    {
        var slayers = Unit($"Deathblow, {rules}".TrimEnd(',', ' '), s: 4, a: 0, i: 1,
            custom: new UnitModifier { WeaponSkillBonus = weaponSkill, StrengthBonus = strength });

        Assert.Equal(wounds, DeathblowWounds(slayers, die) > 0);
    }

    [Fact]
    public void Deathblow_TakesTheModelsRollModifiers_AndItsTargetsVampiric()
    {
        Assert.True(DeathblowWounds(Unit("Deathblow", s: 4, a: 0, i: 1, custom: new UnitModifier { ToHitModifier = -1, ToWoundModifier = -1 }), die: 3) > 0);
        Assert.Equal(0, DeathblowWounds(Unit("Deathblow", s: 4, a: 0, i: 1), die: 4, targetRules: "Vampiric"));
    }

    // DEATHBLOW re-rolls as an attack does: a hit on 4+ and a wound on 4+, 1/4 of the slain, become 3/4 of 3/4, or 2.25 times as many.
    [Fact]
    public void Deathblow_Rerolls()
    {
        long Wounds(bool reroll) => TestHelpers.RunRoundTrials(2_000, rng =>
            Round(Killers(null), Unit("Deathblow", s: 4, a: 0, i: 1, models: 30,
                custom: new UnitModifier { RerollFailedToHit = reroll, RerollFailedToWound = reroll }), rng)).TotalDefenderWounds;

        TestHelpers.AssertRate((double)Wounds(true) / Wounds(false), 2.1, 2.4, "Deathblow wounds with both re-rolls");
    }

    // Enough WS5 T4 models that hit and wound on 2+ to slay slayers, but not all of them.
    private static UnitConfiguration Killers(string? rules) =>
        Unit(rules, ws: 5, t: 4, i: 10, a: 1, models: 30, custom: new UnitModifier { FixedToHit = 2, FixedToWound = 2 });

    private static int DeathblowWounds(UnitConfiguration slayers, int die, string? targetRules = null) =>
        Round(Killers(targetRules), slayers, new ScriptedDice(die)).DefenderWoundsDealt;

    // ─── 19: characteristics run 0–10 ────────────────────────────

    // 19. MODEL PROFILES: characteristics "cannot go below 0 or rise above 10, unless specified".
    [Theory]
    [InlineData(4, null, 4)]
    [InlineData(4, 2, 6)]
    [InlineData(9, 3, 10)]
    [InlineData(2, -5, 0)]
    [InlineData(12, 0, 12)]
    [InlineData(12, 1, 12)]  // printed above 10, "unless specified"
    [InlineData(12, -1, 11)]
    public void AModifiedCharacteristic_StaysBetween0And10(int printed, int? bonus, int expected)
    {
        Assert.Equal(expected, UnitModifier.Modified(printed, bonus));
    }

    [Fact]
    public void EveryCharacteristic_StaysBetween0And10()
    {
        var all = new UnitModifier { WeaponSkillBonus = 9, StrengthBonus = 9, ToughnessBonus = 9, WoundsBonus = 12, InitiativeBonus = 9, AttacksBonus = 12 };
        var none = new UnitModifier { WeaponSkillBonus = -9, StrengthBonus = -9, ToughnessBonus = -9, InitiativeBonus = -9, AttacksBonus = -9 };
        var (high, low) = (Unit(models: 1, custom: all), Unit(models: 1, custom: none));
        var weapon = CombatResolver.ResolveWeapon(high, TestHelpers.Repo).Rules;

        Assert.Equal((10, 10, 10), (high.BestWS, high.BestT, high.BestW));
        Assert.Equal((10, 10), (high.EffectiveStrength(null, false, 2), high.TotalAttacks(false, 2)));
        Assert.Equal(10, CombatResolver.RiderInitiative(high, weapon, false, false, 2));

        Assert.Equal((0, 0), (low.BestWS, low.BestT));
        Assert.Equal((0, 0), (low.EffectiveStrength(null, false, 2), low.TotalAttacks(false, 2)));
        Assert.Equal(0, CombatResolver.RiderInitiative(low, weapon, false, false, 2));
    }

    // MODEL PROFILES limit the characteristic; what the weapon adds goes on top of it.
    [Fact]
    public void AWeaponsStrengthAndAttacks_GoOnTopOfTheLimit()
    {
        var greatWeapon = TestHelpers.Repo.GetWeapon(CloseCombatWeaponKey.GreatWeapon)!;
        int bonus = greatWeapon.Strength.Resolve(5) - 5;

        Assert.True(bonus > 0, "a great weapon should add Strength");
        Assert.Equal(10 + bonus, Unit(custom: new UnitModifier { StrengthBonus = 9 }).EffectiveStrength(greatWeapon, false, 2));
        Assert.Equal(1, Unit(models: 1, custom: new UnitModifier { AttacksBonus = -3 }).TotalAttacks(false, 2, weaponExtraAttacks: 1));
    }

    // MODEL PROFILES: a great weapon's -2 takes no model below I1, nor lifts one a modifier took to 0.
    [Theory]
    [InlineData(null, 1)]
    [InlineData(-9, 0)]
    public void AWeapon_LeavesAnInitiativeOf0(int? bonus, int initiative)
    {
        var unit = new UnitConfiguration(TestHelpers.MakeUnit(i: 2, equipment: "Great weapon"))
            { ModelCount = 10, Frontage = 5, SelectedWeaponKey = "greatWeapon" };
        unit.Modifiers.Add(new UnitModifier { InitiativeBonus = bonus });

        Assert.Equal(initiative, CombatResolver.RiderInitiative(unit, CombatResolver.ResolveWeapon(unit, TestHelpers.Repo).Rules, false, false, 1));
    }

    // ─── 20: the band and the chips ──────────────────────────────

    // 20. The band states the rolls as the engine makes them, with each roll's re-roll in brackets.
    [Theory]
    [InlineData(null, "hits on 4+ · wounds on 4+")]
    [InlineData("Hatred", "hits on 4+ (re-roll misses) · wounds on 4+")]
    [InlineData("Martial Prowess", "hits on 4+ (re-roll 1s) · wounds on 4+")]
    [InlineData("Always Strikes Last", "hits on 4+ (re-roll hits) · wounds on 4+")]
    [InlineData("Murderous Prowess", "hits on 4+ · wounds on 4+ (re-roll 1s)")]
    [InlineData("Poisoned Attacks", "hits on 4+ · wounds on 3+ (poison)")]
    public void TheBand_StatesWhatARuleDoesToTheRolls(string? rules, string rolls)
    {
        var opponent = Unit(i: 5);
        Assert.Contains($" · {rolls} · ", Band(Unit(rules), opponent).FightSummary(null));
    }

    [Fact]
    public void TheBand_StatesWhatAModifierDoesToTheRolls()
    {
        var custom = new UnitModifier { WeaponSkillBonus = 1, ToWoundModifier = 1, RerollFailedToHit = true, RerollFailedToWound = true };
        Assert.Contains(" · hits on 3+ (re-roll misses) · wounds on 4+ (poison, re-roll failures) · ",
            Band(Unit("Poisoned Attacks", custom: custom), Unit()).FightSummary(null));
        // The opponent's side of it: harder to hit, and its successes to wound re-rolled.
        Assert.Contains(" · hits on 5+ · wounds on 4+ (re-roll successes) · ",
            Band(Unit(), Unit(custom: Grants(new ParsedSpecialRules { Minus1ToBeHit = true, RerollSuccessfulWoundsAgainst = true }))).FightSummary(null));
    }

    // HATRED of one foe is stated against that foe alone.
    [Theory]
    [InlineData("dwarfs", RerollKind.Failures)]
    [InlineData("the-empire", RerollKind.None)]
    public void TheBand_StatesHatredOnlyAgainstItsFoe(string opponentFaction, RerollKind reroll)
    {
        Assert.Equal(reroll, Band(Unit("Hatred (Dwarfs)"), Unit(), opponentFaction: opponentFaction).ToHitReroll);
    }

    // IGNORES ARMOUR SAVES: the band states no save against it, armour or Natural Armour.
    [Fact]
    public void TheBand_StatesNoArmourSave_AgainstIgnoresArmourSaves()
    {
        var armoured = Unit("Natural Armour (3+)");

        Assert.Equal(3, Band(armoured, Unit()).ArmourSave);
        Assert.Equal(7, Band(armoured, Unit(custom: Grants(new ParsedSpecialRules { IgnoresArmourSaves = true }))).ArmourSave);
    }

    // The rules a modifier grants, as WAR names them, for the badges: every rule ModifierEditor sets, repeats included.
    [Fact]
    public void GrantedRuleNames_NameWhatTheModifiersGrant()
    {
        var unit = Unit("Killing Blow", custom: Grants(new ParsedSpecialRules
        {
            WardSave = 5, Regeneration = 4, ArmourPiercing = 1, MultipleWoundsRoll = "D3", KillingBlow = true, Hatred = true, Frenzy = true,
        }));
        unit.SelectedShadowDance = ShadowDance.WhirlingDeath;

        // Whirling Death's two, then the custom modifier's.
        Assert.Equal(["Armour Piercing (1)", "Killing Blow", "Magical Ward (5+)", "Regeneration (4+)", "Armour Piercing (1)",
            "Multiple Wounds (D3)", "Killing Blow", "Hatred", "Frenzy"], unit.GrantedRuleNames);
        Assert.Equal(["Killing Blow"], unit.EffectiveSpecialRules.AllRuleNames);
    }

    // An item that lists its rules by name is named by AllRuleNames, so not a second time.
    [Fact]
    public void GrantedRuleNames_LeaveOutAModifierThatNamesItsRules()
    {
        var bearer = Bearing(Unit(), MagicItemCategories.Talisman, Grants(ParsedSpecialRules.Parse("Magical Ward (5+)")));

        Assert.Empty(bearer.GrantedRuleNames);
        Assert.Equal(["Magical Ward (5+)"], bearer.EffectiveSpecialRules.AllRuleNames);
    }
}
