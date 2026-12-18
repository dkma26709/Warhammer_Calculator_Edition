using Warhammer.Calculator;
using Warhammer.Calculator.Models;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;

namespace Warhammer.Tests;

/// <summary>
/// Whether a unit's second profile fights, and as what (<see cref="UnitConfiguration.ResolveMountRole"/>),
/// on WAR's own entries, and what that decides: the mount's attacks, Unit Strength, impact-hit
/// and Stomp Strength, and Parry; and which profile is second (<see cref="UnitConfiguration.ResolveProfiles"/>).
/// </summary>
public class MountRoleTests
{
    private const int Iterations = 2_000;

    private static async Task<Unit> Entry(FactionKey faction, string name)
    {
        var units = await TestHelpers.Repo.GetUnitsAsync(faction);
        return units.Single(u => u.Name == name);
    }

    [Theory]
    [InlineData(FactionKey.HighElves, "Flamespyre Phoenix", MountRole.None)]
    [InlineData(FactionKey.DarkElves, "War Hydra", MountRole.None)]
    [InlineData(FactionKey.DarkElves, "Kharibdyss", MountRole.None)]
    [InlineData(FactionKey.ChaosDwarfs, "Hellcannon", MountRole.None)]
    [InlineData(FactionKey.WarriorsOfChaos, "Hellcannon", MountRole.None)]
    [InlineData(FactionKey.Lizardmen, "Stegadon", MountRole.Crew)]
    [InlineData(FactionKey.DarkElves, "Rakarth", MountRole.Mount)]
    [InlineData(FactionKey.OgreKingdoms, "Grimhorn Rhinox Riders", MountRole.Mount)]
    [InlineData(FactionKey.ChaosDwarfs, "Iron Daemon", MountRole.Crew)]
    [InlineData(FactionKey.DarkElves, "Cold One Chariot", MountRole.Crew)]
    [InlineData(FactionKey.DarkElves, "Dark Riders", MountRole.Mount)]
    [InlineData(FactionKey.HighElves, "Tiranoc Chariot", MountRole.Crew)]
    // Drawn by beasts, no crew named: a second profile with T or W is the chariot the priced model
    // rides; one without is the beasts that draw the priced body.
    [InlineData(FactionKey.TombKings, "Settra the Imperishable", MountRole.Mount)]
    [InlineData(FactionKey.Dwarfs, "Beer Cart", MountRole.Crew)]
    [InlineData(FactionKey.TombKings, "Skeleton Chariot", MountRole.Crew)]
    // No mount or crew named, but one profile has neither T nor W: one model in two profiles.
    [InlineData(FactionKey.DaemonsOfChaos, "Ku'gath Plaguefather", MountRole.Mount)]
    [InlineData(FactionKey.DaemonsOfChaos, "Syll'Esske", MountRole.Mount)]
    [InlineData(FactionKey.WarriorsOfChaos, "The Glottkin", MountRole.Mount)]
    public async Task TheSecondProfile_FightsInTheRoleTheEntryNames(FactionKey faction, string name, MountRole expected)
    {
        var unit = await Entry(faction, name);
        var config = new UnitConfiguration(unit);

        // Guard the premise: every one of these entries has a second profile.
        Assert.True(unit.RawEntry.Profiles.Count >= 2);
        Assert.Equal(expected, unit.MountRole);
        Assert.Equal(expected != MountRole.None, unit.Mount != null);
        Assert.Equal(expected != MountRole.None, config.HasMount);
        if (expected == MountRole.None)
            Assert.Equal(0, config.MountAttacks());
    }

    [Fact]
    public async Task Settra_RidesTheChariotOfTheGods()
    {
        // Settra (T5 W4 A5) rides the Chariot of the Gods (T5 W5 A "–"), drawn by Skeletal Steeds.
        var settra = new UnitConfiguration(await Entry(FactionKey.TombKings, "Settra the Imperishable"));

        Assert.Equal(MountRole.Mount, settra.MountRole);
        Assert.Equal("Chariot of the Gods", settra.BodyProfile.Name);
        Assert.Equal("Settra the Imperishable", settra.FighterProfile.Name);
    }

    [Fact]
    public async Task AnUnriddenPhoenix_CountsOnlyItsOwnWounds()
    {
        // MONSTERS: 2 per Wound, plus riders; the Frostheart profile is no rider. W5.
        var phoenix = new UnitConfiguration(await Entry(FactionKey.HighElves, "Flamespyre Phoenix"));

        Assert.Equal(10, phoenix.UnitStrengthPerModel);
    }

    [Fact]
    public async Task ACrewedStegadon_AddsItsCrewToUnitStrength()
    {
        // MONSTERS: 2 per Wound of the W5 Stegadon, plus its riders, the Skink crew.
        var stegadon = new UnitConfiguration(await Entry(FactionKey.Lizardmen, "Stegadon"));

        Assert.True(stegadon.HasMount);
        Assert.Equal(11, stegadon.UnitStrengthPerModel);
    }

    [Fact]
    public async Task KugathsPalanquin_FightsBesideHim()
    {
        // The Palanquin of Nurgle, T and W "–", A8 S2, is part of Ku'gath's model. MONSTERS:
        // 2 per Wound of his W7, plus the Palanquin as a rider.
        var kugath = new UnitConfiguration(await Entry(FactionKey.DaemonsOfChaos, "Ku'gath Plaguefather"));

        Assert.Equal(8, kugath.MountAttacks());
        Assert.Equal(7, kugath.BestT);
        Assert.Equal(15, kugath.UnitStrengthPerModel);
    }

    [Fact]
    public async Task SyllRidingEsske_TakesEsskesToughnessAndAttacks()
    {
        // Syll, the priced profile, has T and W "–": he rides Esske (T5 W5 S6 A5). Without
        // Esske the unit fell back to T3. MONSTROUS CREATURES: Unit Strength 4, plus riders;
        // Line of Sight 3, or 4 when ridden.
        var syllEsske = new UnitConfiguration(await Entry(FactionKey.DaemonsOfChaos, "Syll'Esske"));

        Assert.Equal(5, syllEsske.BestT);
        Assert.Equal(5, syllEsske.MountAttacks());
        Assert.Equal(5, syllEsske.UnitStrengthPerModel);
        Assert.Equal(4, syllEsske.LineOfSight);
    }

    // ─── The second profile ──────────────────────────────────────

    // Where the priced profile has neither T nor W, the second is the first profile that has
    // either: Ghurk past Ethrac (T and W "–"), the Palanquin (T5 W6) past Glutos's three attendants.
    [Theory]
    [InlineData(FactionKey.WarriorsOfChaos, "The Glottkin", "Ghurk Glott", 7)]
    [InlineData(FactionKey.WarriorsOfChaos, "Glutos Orscollion", "Palanquin", 5)]
    [InlineData(FactionKey.DaemonsOfChaos, "Syll'Esske", "Esske", 5)]
    public async Task ARiderWithNeitherTNorW_TakesTheFirstProfileThatHasThem(
        FactionKey faction, string name, string second, int bestT)
    {
        var config = new UnitConfiguration(await Entry(faction, name));

        Assert.Equal(second, config.SecondProfile!.Name);
        Assert.Equal(second, config.MountProfile!.Name);
        Assert.Equal(bestT, config.BestT);
    }

    // A "–" in A makes no attacks, though the profile fights: Glutos's Palanquin, the Anvil of
    // Doom under Thorek, Settra's Chariot of the Gods. It used to make one.
    [Theory]
    [InlineData(FactionKey.WarriorsOfChaos, "Glutos Orscollion")]
    [InlineData(FactionKey.Dwarfs, "Thorek Ironbrow")]
    [InlineData(FactionKey.TombKings, "Settra the Imperishable")]
    public async Task ASecondProfileWithNoAttacks_MakesNone(FactionKey faction, string name)
    {
        var config = new UnitConfiguration(await Entry(faction, name));

        Assert.True(config.HasMount);
        Assert.Null(config.MountProfile!.A);
        Assert.Equal(0, config.MountAttacks());
    }

    [Theory]
    [InlineData(FactionKey.HighElves, "Flamespyre Phoenix", "Frostheart Phoenix")]
    [InlineData(FactionKey.DarkElves, "War Hydra", "Beastmaster Apprentice")]
    public async Task ASecondProfileThatDoesNotFight_IsStillKept(FactionKey faction, string name, string second)
    {
        var config = new UnitConfiguration(await Entry(faction, name));

        Assert.Equal(second, config.SecondProfile!.Name);
        Assert.Null(config.MountProfile);
    }

    // ─── Stomp Strength ──────────────────────────────────────────

    // STOMP is "resolved at the model's Strength", and the Stomp is the monster's: a ridden
    // monster's body is its mount (Imrik's Star Dragon S7, the Drakemaster's Drake S5), a crewed
    // one's or Ku'gath's (his Palanquin has neither T nor W) the priced profile.
    [Theory]
    [InlineData(FactionKey.HighElves, "Imrik", 7)]
    [InlineData(FactionKey.HighElves, "Drakemaster", 5)]
    [InlineData(FactionKey.DaemonsOfChaos, "Ku'gath Plaguefather", 6)]
    [InlineData(FactionKey.Lizardmen, "Stegadon", 5)]
    public async Task AMonster_StompsAtItsBodysStrength(FactionKey faction, string name, int strength)
    {
        var config = new UnitConfiguration(await Entry(faction, name));

        // Guard the premise: each has the Stomp its troop type grants.
        Assert.NotNull(config.EffectiveSpecialRules.StompRoll);
        Assert.Equal(strength, config.BodyProfile.S);
    }

    [Fact]
    public async Task TheBodysRules_AreItsMountsOwn_ElseTheUnits()
    {
        // Azhag the Slaughterer's Mighty Blow (1) is his; his Skullmuncha has only its Poisoned Attacks.
        var azhag = new UnitConfiguration(await Entry(FactionKey.OrcsAndGoblins, "Azhag the Slaughterer"));
        Assert.Equal(1, azhag.EffectiveSpecialRules.MightyBlow);
        Assert.Same(azhag.MountSpecialRules, azhag.BodyRules);
        Assert.Null(azhag.BodyRules.MightyBlow);
        Assert.True(azhag.BodyRules.PoisonedAttacks);

        // A chariot's body and a model on foot are the priced model, armed by the unit's rules.
        var chariot = new UnitConfiguration(await Entry(FactionKey.OrcsAndGoblins, "Boar Chariot"));
        var grimgor = new UnitConfiguration(await Entry(FactionKey.OrcsAndGoblins, "Grimgor Ironhide"));
        Assert.Equal(chariot.EffectiveSpecialRules, chariot.BodyRules);
        Assert.Equal(grimgor.EffectiveSpecialRules, grimgor.BodyRules);
        Assert.Equal(1, grimgor.BodyRules.MightyBlow);
    }

    // ─── Impact-hit Strength ─────────────────────────────────────

    // Average wounds a charge's impact hits deal to a T6 target with no saves.
    private static double ImpactWoundsAgainstT6(UnitConfiguration charger)
    {
        var resolver = new AttackResolver(TestHelpers.Repo);
        var target = new UnitConfiguration(TestHelpers.MakeUnit(t: 6, unitSize: "20"))
            { ModelCount = 20, Frontage = 5 };
        int targetArmour = resolver.ComputeBaseArmour(target);
        var context = new CombatContext { Charge = ChargeState.AttackerCharged, CombatRound = 1 };

        long wounds = 0;
        for (int seed = 0; seed < Iterations; seed++)
            wounds += resolver.ResolveImpactHits(charger, target, context, new Random(seed), targetArmour);
        return (double)wounds / Iterations;
    }

    [Fact]
    public async Task AnIronDaemon_ImpactsAtItsOwnStrength_NotItsCrews()
    {
        // D6+1 hits (4.5 on average): at S6 vs T6 half wound, 2.25; at the crew's S3 (6, then 2+) 0.625.
        var ironDaemon = new UnitConfiguration(await Entry(FactionKey.ChaosDwarfs, "Iron Daemon"))
            { ModelCount = 1, Frontage = 1 };
        Assert.Equal((6, 3), (ironDaemon.PrimaryProfile.S, ironDaemon.MountProfile!.S));

        TestHelpers.AssertRate(ImpactWoundsAgainstT6(ironDaemon), 1.95, 2.55, "Iron Daemon impact wounds");
    }

    [Fact]
    public async Task AStegadon_ImpactsAtItsOwnStrength_NotItsCrews()
    {
        // D6+1 hits (4.5 on average): at S5 vs T6 a third wound, 1.5; at the crew's S3 (6, then 2+) 0.625.
        var stegadon = new UnitConfiguration(await Entry(FactionKey.Lizardmen, "Stegadon"))
            { ModelCount = 1, Frontage = 1 };
        Assert.Equal((5, 3), (stegadon.PrimaryProfile.S, stegadon.MountProfile!.S));

        TestHelpers.AssertRate(ImpactWoundsAgainstT6(stegadon), 1.25, 1.75, "Stegadon impact wounds");
    }

    [Fact]
    public async Task TheGlottkin_ImpactsAtGhurksStrength()
    {
        // Impact Hits (D3), 2 on average: at Ghurk's S6 vs T6 half wound, 1.0; at Otto's S5 0.67.
        var glottkin = new UnitConfiguration(await Entry(FactionKey.WarriorsOfChaos, "The Glottkin"))
            { ModelCount = 1, Frontage = 1 };
        Assert.Equal("D3", glottkin.EffectiveSpecialRules.ImpactHitsRoll);
        Assert.Equal(6, glottkin.BodyProfile.S);

        TestHelpers.AssertRate(ImpactWoundsAgainstT6(glottkin), 0.88, 1.12, "Glottkin impact wounds");
    }

    [Fact]
    public void ACavalryModel_ImpactsAtItsMountsStrength()
    {
        // One hit a charge: at the mount's S6 vs T6 half wound; at the rider's S3 (6, then 2+) 5 in 36.
        var beast = new ProfileEntry { Name = "Beast", M = 7, WS = 3, S = 6, T = 4, W = 3, I = 2, A = 2 };
        var rider = new UnitConfiguration(TestHelpers.MakeUnit(
            troopType: "Monstrous Cavalry", s: 3, specialRules: "Impact Hits (1)", unitSize: "1",
            mountProfile: beast, mount: "Beast"))
            { ModelCount = 1, Frontage = 1 };
        Assert.Equal(MountRole.Mount, rider.MountRole);

        TestHelpers.AssertRate(ImpactWoundsAgainstT6(rider), 0.42, 0.58, "Cavalry impact wounds");
    }

    [Fact]
    public void ImpactHits_AreArmedByTheBodysMightyBlow_NotTheRiders()
    {
        var beast = new ProfileEntry { Name = "Beast", M = 7, WS = 3, S = 6, T = 4, W = 3, I = 2, A = 2 };
        UnitConfiguration Rider(string rules) => new(TestHelpers.MakeUnit(
            troopType: "Monstrous Cavalry", s: 3, specialRules: rules, unitSize: "1",
            mountProfile: beast, mount: "Beast"))
            { ModelCount = 1, Frontage = 1 };

        // The rider's Mighty Blow leaves its mount's impact hits at the mount's S6.
        Assert.Equal(ImpactWoundsAgainstT6(Rider("Impact Hits (1)")),
            ImpactWoundsAgainstT6(Rider("Impact Hits (1), Mighty Blow (1)")));

        // A chariot's body is the priced model: its own Mighty Blow lifts its D6 (3.5) from S5 to S6, half wounding.
        var chariot = new UnitConfiguration(TestHelpers.MakeUnit(
            troopType: "Chariot (Armour Save 5+)", s: 5, t: 5, w: 4, specialRules: "Mighty Blow (1)", unitSize: "1"))
            { ModelCount = 1, Frontage = 1 };
        TestHelpers.AssertRate(ImpactWoundsAgainstT6(chariot), 1.6, 1.9, "Chariot impact wounds with its Mighty Blow");
    }

    // ─── Parry ───────────────────────────────────────────────────

    [Fact]
    public void Parry_IsKeptWithoutAFightingMount_AndLostWithOne()
    {
        var resolver = new AttackResolver(TestHelpers.Repo);
        var attacker = new UnitConfiguration(TestHelpers.MakeUnit(s: 3));
        var weapon = TestHelpers.Repo.GetHandWeapon();
        var handler = new ProfileEntry { Name = "Handler", M = 5, WS = 4, S = 3, T = 3, W = 1, I = 4, A = 1 };

        int ParryOf(string? mount)
        {
            var defender = new UnitConfiguration(TestHelpers.MakeUnit(
                troopType: "Monster", s: 5, specialRules: "Parry (5+)", unitSize: "1",
                mountProfile: handler, mount: mount));
            return resolver.ComputeDefenderParry(defender, attacker, weapon, weapon.Rules,
                new CombatContext { CombatRound = 1 }, isAttackerSide: true);
        }

        Assert.Equal(5, ParryOf(mount: null));
        Assert.Equal(7, ParryOf(mount: "Dragon"));
    }
}
