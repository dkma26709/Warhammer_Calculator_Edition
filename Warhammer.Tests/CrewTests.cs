using Warhammer.Calculator;
using Warhammer.Calculator.Models;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;

namespace Warhammer.Tests;

/// <summary>
/// A crewed body whose A is "–" makes no attacks of its own: its crew fights in its place, with
/// the unit's weapon, the unit's rules and those the book scopes to the crew
/// (<see cref="UnitConfiguration.CrewFightsAsRider"/>), while the body keeps its impact hits.
/// </summary>
public class CrewTests
{
    private const int Iterations = 2_000;

    private static async Task<UnitConfiguration> Config(FactionKey faction, string name)
    {
        var units = await TestHelpers.Repo.GetUnitsAsync(faction);
        return new UnitConfiguration(units.Single(u => u.Name == name)) { ModelCount = 1, Frontage = 1 };
    }

    // ─── Tiranoc Chariot ─────────────────────────────────────────

    [Fact]
    public async Task ATiranocChariot_FightsWithItsCharioteer()
    {
        // Tiranoc Chariot T4 W4 S5 A "–"; Charioteer S3 I5 A1 Ld8.
        var chariot = await Config(FactionKey.HighElves, "Tiranoc Chariot");

        Assert.Null(chariot.PrimaryProfile.A);
        Assert.True(chariot.CrewFightsAsRider);
        Assert.Equal("Charioteer", chariot.FighterProfile.Name);
        Assert.Equal(8, chariot.Leadership);
    }

    // CHARACTERISTIC TESTS take the highest value: the Charioteer's I5 with an Initiative bonus, as it strikes with it.
    [Fact]
    public async Task ATiranocChariot_TestsInitiativeOnItsCharioteerWithTheBonus()
    {
        var chariot = await Config(FactionKey.HighElves, "Tiranoc Chariot");
        chariot.Modifiers.Add(new UnitModifier { Label = "Spell", Source = "Spell", InitiativeBonus = 1 });

        Assert.Equal(6, chariot.InitiativeForTests);
    }

    [Fact]
    public async Task ATiranocChariot_MakesItsCharioteersAttacksOnly()
    {
        var chariot = await Config(FactionKey.HighElves, "Tiranoc Chariot");
        chariot.ModelCount = 3;
        chariot.Frontage = 3;

        // One per front-rank model: the Charioteer's A1, not the body's phantom attack beside it.
        Assert.Equal(3, chariot.TotalAttacks(isCharging: false, combatRound: 1));
        Assert.Equal(0, chariot.MountAttacks());
    }

    [Fact]
    public async Task ATiranocChariot_StrikesAtItsCharioteersStrength_WithMartialProwess()
    {
        var chariot = await Config(FactionKey.HighElves, "Tiranoc Chariot");
        var lance = chariot.GetSelectedResolvedWeapon();

        Assert.True(chariot.FighterRules.MartialProwess);
        // Guard the premise: the chariot fights with its light lance, Mighty Blow (1) on the charge.
        Assert.Equal(CloseCombatWeaponKey.LightLance, lance!.Key);
        Assert.Equal(1, lance.Rules.MightyBlow);
        Assert.Equal(3, chariot.EffectiveStrength(lance, isCharging: false, combatRound: 2));
        Assert.Equal(4, chariot.EffectiveStrength(lance, isCharging: true, combatRound: 1, weaponMightyBlow: 1));
    }

    [Fact]
    public async Task ATiranocChariot_FieldsOneAttackGroup_AtItsCharioteersInitiative()
    {
        var chariot = await Config(FactionKey.HighElves, "Tiranoc Chariot");
        var target = new UnitConfiguration(TestHelpers.MakeUnit(i: 1, unitSize: "20"))
            { ModelCount = 20, Frontage = 5 };
        var context = new CombatContext { Charge = ChargeState.Neither, CombatRound = 2 };

        var groups = new CombatResolver(TestHelpers.Repo).PrepareAttackGroups(chariot, target, context);
        var own = groups.Where(g => g.Unit == chariot).ToList();

        Assert.Single(own);
        Assert.False(own[0].IsMountAttack);
        Assert.Equal(5, own[0].Initiative);
    }

    // ─── Dwarfs Bolt Thrower ─────────────────────────────────────

    [Fact]
    public async Task ABoltThrower_FightsWithItsCrew_NotTheMachine()
    {
        // Bolt Thrower S "–" T7 W3 A "–"; Crew S3 T4 W1 A1 Ld9.
        var boltThrower = await Config(FactionKey.Dwarfs, "Bolt Thrower");
        var weapon = CombatResolver.ResolveWeapon(boltThrower, TestHelpers.Repo);

        Assert.True(boltThrower.CrewFightsAsRider);
        Assert.Equal("Crew", boltThrower.FighterProfile.Name);
        Assert.Equal(3, boltThrower.EffectiveStrength(weapon, isCharging: false, combatRound: 2));
        Assert.Equal(1, boltThrower.TotalAttacks(isCharging: false, combatRound: 2));
        Assert.Equal(0, boltThrower.MountAttacks());
        Assert.Equal(9, boltThrower.Leadership);
    }

    // ─── Crew-scoped rules ───────────────────────────────────────

    [Fact]
    public async Task ABoarChariot_ArmsItsOrcWithMightyBlow_ButImpactsWithout()
    {
        var chariot = await Config(FactionKey.OrcsAndGoblins, "Boar Chariot");
        var weapon = CombatResolver.ResolveWeapon(chariot, TestHelpers.Repo);

        // "Mighty Blow (1) (Orc only)" is the Orc's, who fights in the body's place: S3 + 1 in round one.
        Assert.True(chariot.CrewFightsAsRider);
        Assert.Equal(1, chariot.FighterRules.MightyBlow);
        Assert.Null(chariot.EffectiveSpecialRules.MightyBlow);
        Assert.Equal(4, chariot.EffectiveStrength(weapon, isCharging: false, combatRound: 1));

        // The body's D6 impact hits (3.5 on average) at its S5 vs T6 wound a third, 1.17; at S6 half, 1.75.
        Assert.Equal(5, chariot.BodyProfile.S);
        TestHelpers.AssertRate(ImpactWoundsAgainstT6(chariot), 1.02, 1.32, "Boar Chariot impact wounds");
    }

    [Fact]
    public async Task ABloodChariot_ArmsItsBloodletterWithKillingBlow()
    {
        var chariot = await Config(FactionKey.DaemonsOfChaos, "Blood Chariot");

        Assert.True(chariot.CrewFightsAsRider);
        Assert.True(chariot.FighterRules.KillingBlow);
        Assert.False(chariot.EffectiveSpecialRules.KillingBlow);
    }

    // ─── Bodies that keep their place ────────────────────────────

    [Fact]
    public async Task ABloodThrone_FightsWithItsOwnAttacks_AndItsCrewBeside()
    {
        // Blood Throne A3, its Bloodletter crew A1 as the second attack.
        var throne = await Config(FactionKey.DaemonsOfChaos, "Blood Throne");

        Assert.False(throne.CrewFightsAsRider);
        Assert.Equal("Blood Throne", throne.FighterProfile.Name);
        Assert.Equal(3, throne.TotalAttacks(isCharging: false, combatRound: 2));
        Assert.Equal(1, throne.MountAttacks());
    }

    [Fact]
    public async Task AStegadon_FightsWithItsOwnAttacks_AndItsSkinksBeside()
    {
        // A crewed monster with attacks of its own: Stegadon A4, Skink Crew A1.
        var stegadon = await Config(FactionKey.Lizardmen, "Stegadon");

        Assert.False(stegadon.CrewFightsAsRider);
        Assert.Equal("Stegadon", stegadon.FighterProfile.Name);
        Assert.Equal(4, stegadon.TotalAttacks(isCharging: false, combatRound: 2));
        Assert.Equal(1, stegadon.MountAttacks());
        Assert.Equal(6, stegadon.Leadership);
    }

    [Fact]
    public async Task ABeerCart_WithNoCrewNamed_FightsOnlyWithItsPony()
    {
        // No crew named: the Draft Pony that draws it fights as the second attack; the cart, A "–", makes none.
        var cart = await Config(FactionKey.Dwarfs, "Beer Cart");

        Assert.False(cart.CrewFightsAsRider);
        Assert.Equal(MountRole.Crew, cart.MountRole);
        Assert.Equal(0, cart.TotalAttacks(isCharging: false, combatRound: 2));
        Assert.Equal(1, cart.MountAttacks());
    }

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
}
