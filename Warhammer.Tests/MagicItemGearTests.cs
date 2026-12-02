using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;

namespace Warhammer.Tests;

/// <summary>
/// What a magic weapon counts as and what a magic armour is worn as, read from the description's
/// leading type sentence (after any "… only." restrictions), with a name fallback for shields.
/// </summary>
public class MagicItemGearTests
{
    private static MagicItemEntry Weapon(string description, string name = "Test Blade") =>
        new() { Name = name, Points = "25", Category = MagicItemCategories.MagicWeapon, Description = description };

    private static MagicItemEntry Armour(string description, string name = "Test Armour") =>
        new() { Name = name, Points = "25", Category = MagicItemCategories.MagicArmour, Description = description };

    // ─── Weapons ─────────────────────────────────────────────────

    [Theory]
    [InlineData("Great weapon. All attacks made with this weapon have the Multiple Wounds (D3) special rule.", CloseCombatWeaponKey.GreatWeapon)]
    [InlineData("Model on foot only. Great Weapon. The wielder of the Draich of Dark Power gains +1 Attack.", CloseCombatWeaponKey.GreatWeapon)]
    [InlineData("Arch Lector only. Great weapon. The wielder of this weapon gains the Flaming Attacks special rule.", CloseCombatWeaponKey.GreatWeapon)]
    [InlineData("Heavy lance. The Lance of Artois gives the wielder the Killing Blow special rule.", CloseCombatWeaponKey.HeavyLance)]
    [InlineData("Heavy Lance. This lance gives the wielder the Mighty Blow (1) special rule.", CloseCombatWeaponKey.HeavyLance)]
    [InlineData("Wild Hunter only. Light lance. This item gives the wielder the Armour Piercing (1) special rule.", CloseCombatWeaponKey.LightLance)]
    [InlineData("Two hand weapons. The wielder of these weapons gain +1 To Hit in close combat.", CloseCombatWeaponKey.TwoAdditionalHandWeapons)]
    [InlineData("Infantry only. Additional hand weapon. If the wielder of this weapon joins a unit…", CloseCombatWeaponKey.TwoAdditionalHandWeapons)]
    [InlineData("Polearm. All attacks made with Cloudcleaver have the Ignores Armour Saves special rule.", CloseCombatWeaponKey.Polearm)]
    [InlineData("Spear. The Hunting Spear can be thrown following the rules for javelins.", CloseCombatWeaponKey.Spear)]
    public void WeaponOf_ReadsTheTypeSentenceAfterAnyRestriction(string description, CloseCombatWeaponKey expected)
    {
        Assert.Equal(expected, MagicItemGear.WeaponOf(Weapon(description)));
    }

    [Theory]
    [InlineData("The wielder gains +1 Strength.")]
    [InlineData("Hand weapon. The wielder gains +1 Attack.")]
    [InlineData("Bow. All shots from this item are resolved at Strength 4.")]
    [InlineData("Elven longbow. All shots from the Bow of Loren are resolved at Strength 4.")]
    [InlineData("Clan Moulder only. Whip. Any character hit by this weapon…")]
    [InlineData("Wizard only. This weapon gives the wielder +1 Strength and Toughness.")]
    [InlineData("One use only. The model can choose to use the Web of Shadows.")]
    [InlineData("")]
    public void WeaponOf_IsNull_ForAHandWeaponNoTypeOrAMissileWeapon(string description)
    {
        Assert.Null(MagicItemGear.WeaponOf(Weapon(description)));
    }

    [Fact]
    public void WeaponOf_ReadsNothingFromWarDescriptions_WhichCarryNoType()
    {
        Assert.Null(MagicItemGear.WeaponOf(Weapon("The wielder gains +1 Strength.", "SWORD OF MIGHT")));
        Assert.Null(MagicItemGear.WeaponOf(Weapon(
            "The Hunting Spear can be thrown following the rules for javelins.", "HUNTING SPEAR")));
    }

    /// <summary>A "Spear/light lance" is a spear on foot and a light lance mounted, whichever order the book writes.</summary>
    [Theory]
    [InlineData("Spear/light lance. This weapon gives +1 Strength for each enemy model in base contact.")]
    [InlineData("Light lance/spear. The Spear of Daith gives the wielder the Parry (5+) special rule.")]
    [InlineData("Light lance / spear. Spaced as a hand might write it.")]
    public void ASplitType_IsASpearOnFoot_AndALightLanceMounted(string description)
    {
        Assert.Equal(CloseCombatWeaponKey.Spear, MagicItemGear.WeaponOf(Weapon(description)));
        Assert.Equal(CloseCombatWeaponKey.LightLance, MagicItemGear.MountedWeaponOf(Weapon(description)));
    }

    [Theory]
    [InlineData("Great weapon. Smash.")]
    [InlineData("The wielder gains +1 Strength.")]
    [InlineData("Spear/polearm. No lance among them.")]
    [InlineData("Light lance/whip. A part that is no close combat weapon.")]
    public void MountedWeaponOf_IsNull_ForAnyTypeButASplitLance(string description)
    {
        Assert.Null(MagicItemGear.MountedWeaponOf(Weapon(description)));
    }

    [Theory]
    [InlineData("Spear/polearm. No lance among them.")]
    [InlineData("Light lance/whip. A part that is no close combat weapon.")]
    public void WeaponOf_IsNull_ForASplitTypeWithoutALanceOrWithAnUnknownPart(string description)
    {
        Assert.Null(MagicItemGear.WeaponOf(Weapon(description)));
    }

    [Fact]
    public void WeaponOf_ReadsOnlyMagicWeapons()
    {
        Assert.Null(MagicItemGear.WeaponOf(Armour("Great weapon. Not really a weapon.")));
    }

    // ─── Missile weapons ─────────────────────────────────────────

    [Theory]
    [InlineData("Asp Bow", "Bow. All shots from this item are resolved at Strength 4 with the Poisoned Attacks special rule.")]
    [InlineData("Headsplitter", "Clan Eshin only. Sling. Against models with Toughness 5+, Headsplitter wounds on a 2+.")]
    [InlineData("The Bow of Loren", "Elven longbow. All shots from the Bow of Loren are resolved at Strength 5.")]
    [InlineData("Lifetaker", "Deathrain crossbow. Lifetaker fires using the following profile: Range: Strength: Special Rules: 30\" 4")]
    [InlineData("Sky-Titan Scatter Pistols", "Brace of Ogre Pistols. These weapons have the following profile.")]
    [InlineData("Keening Bone", "Strigoi only. Throwing weapon. All shots with this weapon automatically Hit.")]
    [InlineData("Lash of Despair", "The Lash of Despair uses the following profile: Range: Strength: Special Rules: 12\" As user")]
    [InlineData("SWORD OF SORROW", "This weapon has the following profile: RANGE | STRENGTH | SPECIAL RULES 30\" | 5 | Multiple Wounds (2)")]
    [InlineData("SILVER MOON BOW", "The wielder may re-roll failed To Hit rolls.")]
    [InlineData("VON TRICKSCHOTTE'S WONDROUS ARQUEBUS", "This weapon has the following profile.")]
    public void IsMissileWeapon_ForATypeAWordOrAProfileThatShoots(string name, string description)
    {
        Assert.True(MagicItemGear.IsMissileWeapon(Weapon(description, name)));
    }

    [Theory]
    [InlineData("Sword of Might", "The wielder gains +1 Strength.")]
    [InlineData("Hunting Spear", "Spear. The Hunting Spear can be thrown following the rules for javelins with a range of 24\".")]
    [InlineData("HUNTING SPEAR", "The Hunting Spear can be thrown following the rules for javelins with a range of 24\".")]
    [InlineData("Spear of Daith", "Light lance/spear. The Spear of Daith gives the wielder the Parry (5+) special rule.")]
    [InlineData("Bow-Breaker Axe", "Great weapon. The wielder gains the Killing Blow special rule.")]
    [InlineData("Things-Bane", "This weapon gives the bearer the Multiple Wounds (2) special rule. WARPSTONE STARS* 15 points Range: Strength: Special Rules: 6/9\"")]
    [InlineData("Blade of Darting Steel", "The Blade of Darting Steel gives the wielder +1 To Hit.")]
    public void IsMissileWeapon_IsFalse_ForCloseCombatWeapons(string name, string description)
    {
        Assert.False(MagicItemGear.IsMissileWeapon(Weapon(description, name)));
    }

    [Fact]
    public void IsMissileWeapon_ReadsOnlyMagicWeapons()
    {
        Assert.False(MagicItemGear.IsMissileWeapon(Armour("Bow. A bow filed as armour.", "Asp Bow")));
    }

    /// <summary>The shipped items the rule must sort right, including WAR's typeless descriptions and text that bled in from the next item.</summary>
    [Theory]
    [InlineData(GameSystems.WapV3, "wood-elves", "The Bow Of Loren", true)]
    [InlineData(GameSystems.WapV3, "dark-elves", "Lifetaker", true)]
    [InlineData(GameSystems.WapV3, "daemons-of-chaos", "Lash Of Despair", true)]
    [InlineData(GameSystems.WapV3, "beastmen", "Hunting Spear", false)]
    [InlineData(GameSystems.WapV3, "skaven", "Things-Bane", false)]
    [InlineData(GameSystems.War, "grand-cathay", "SILVER MOON BOW", true)]
    [InlineData(GameSystems.War, "beastmen", "HUNTING SPEAR", false)]
    [InlineData(GameSystems.War, "dogs-of-war", "CATHAYAN DRAGONSWORD", false)]
    [InlineData(GameSystems.War, "chaos-dwarfs", "HASHUT'S BLADE OF GREED", false)]
    public async Task IsMissileWeapon_SortsTheShippedItems(string system, string faction, string name, bool expected)
    {
        Assert.True(FactionKeyExtensions.TryFromJsonKey(faction, out var key));
        var extras = await TestHelpers.RepoFor(system).GetFactionExtrasAsync(key);

        var entry = extras.MagicItems.Single(i => i.Name == name && i.Category == MagicItemCategories.MagicWeapon);

        Assert.Equal(expected, MagicItemGear.IsMissileWeapon(entry));
    }

    // ─── Armour ──────────────────────────────────────────────────

    [Theory]
    [InlineData("Heavy armour. The wearer gains the Magical Ward (4+) special rule.", MagicArmourKind.HeavyArmour)]
    [InlineData("Heavy Armour. The Wyrmscale Armour of the Deep gives the wearer the Aquatic special rule.", MagicArmourKind.HeavyArmour)]
    [InlineData("Medium armour. The wearer gains the Magical Ward (5+) special rule.", MagicArmourKind.MediumArmour)]
    [InlineData("Light armour. Enemy models suffer -1 To Hit the wearer in close combat.", MagicArmourKind.LightArmour)]
    [InlineData("Heavy armour and shield. The wearer of the Armour of Agilulf gains Weapon Skill 10.", MagicArmourKind.HeavyArmour)]
    [InlineData("Infantry or Cavalry only. Heavy armour. The wearer of this armour may re-roll failed Magical Ward saves.", MagicArmourKind.HeavyArmour)]
    [InlineData("Model on foot only. Light armour. The wearer gains the Strider special rule.", MagicArmourKind.LightArmour)]
    [InlineData("Shield. The bearer gains an additional +1 to their armour save against attacks to the front arc.", MagicArmourKind.Shield)]
    [InlineData("Shield. One use only. The first hit suffered by the bearer is ignored on a roll of 2+.", MagicArmourKind.Shield)]
    [InlineData("Grail Vow only. Shield. The wearer gains +1 to the Magical Ward save.", MagicArmourKind.Shield)]
    [InlineData("Shield. Infantry or Cavalry only. Enemies must re-roll all successful To Hit rolls.", MagicArmourKind.Shield)]
    public void ArmourOf_ReadsTheTypeSentenceAfterAnyRestriction(string description, MagicArmourKind expected)
    {
        Assert.Equal(expected, MagicItemGear.ArmourOf(Armour(description)));
    }

    [Theory]
    [InlineData("Dragonhelm", "The helmet gives the wearer a 6+ armour save and the Immunity (Flaming Attacks) special rule.")]
    [InlineData("Helm of the Skavenslayer", "6+ armour save. The wearer gains the Fear special rule.")]
    [InlineData("Daemon-Forged Barding", "Barding. The bearer's mount gains the Devastating Charge special rule.")]
    [InlineData("Test Buckler", "Buckler. The bearer gains the Parry (5+) special rule.")]
    [InlineData("Greatskull", "Gut-plate. Any Wizard that targets the bearer with a spell will miscast on any double.")]
    [InlineData("Cloak of Hag Graef", "Sea Dragon Cloak. Any missile attack on the wearer has its Strength halved.")]
    [InlineData("Shieldbearer's Gauntlets", "This item gives the bearer a 6+ armour save.")]
    [InlineData("Gauntlets", "")]
    public void ArmourOf_IsOther_ForHelmsBardingAndUnknownKinds(string name, string description)
    {
        Assert.Equal(MagicArmourKind.Other, MagicItemGear.ArmourOf(Armour(description, name)));
    }

    [Theory]
    [InlineData("ENCHANTED SHIELD", "The bearer gains an additional +1 to their armour save against attacks to the front arc.")]
    [InlineData("Levitating Shield", "The wielder may use this shield and a weapon that Requires Two Hands at the same time.")]
    public void ArmourOf_FallsBackToAShieldInTheName(string name, string description)
    {
        Assert.Equal(MagicArmourKind.Shield, MagicItemGear.ArmourOf(Armour(description, name)));
    }

    /// <summary>WAR's export drops the type, so its suits cannot be told apart: they add nothing but their modifier.</summary>
    [Theory]
    [InlineData("ARMOUR OF DESTINY", "The wearer gains the Magical Ward (4+) special rule.")]
    [InlineData("GLITTERING SCALES", "Enemy models suffer -1 To Hit the wearer in close combat.")]
    public void ArmourOf_IsOther_ForWarSuits(string name, string description)
    {
        Assert.Equal(MagicArmourKind.Other, MagicItemGear.ArmourOf(Armour(description, name)));
    }

    [Fact]
    public void ArmourOf_ReadsOnlyMagicArmour()
    {
        Assert.Equal(MagicArmourKind.Other, MagicItemGear.ArmourOf(Weapon("Heavy armour. Not armour at all.")));
    }

    /// <summary>Every common magic armour the book types as a suit or a shield parses to that kind.</summary>
    [Theory]
    [InlineData(GameSystems.WapV2)]
    [InlineData(GameSystems.WapV3)]
    public async Task ArmourOf_ParsesEveryTypedCommonMagicArmour(string system)
    {
        var items = await TestHelpers.RepoFor(system).GetCommonMagicItemsAsync();
        (string Lead, MagicArmourKind Kind)[] typed =
        [
            ("Light armour.", MagicArmourKind.LightArmour),
            ("Medium armour.", MagicArmourKind.MediumArmour),
            ("Heavy armour.", MagicArmourKind.HeavyArmour),
            ("Shield.", MagicArmourKind.Shield),
        ];

        var checkedCount = 0;
        foreach (var item in items.Where(i => i.Category == MagicItemCategories.MagicArmour))
        {
            var lead = typed.FirstOrDefault(t => item.Description.StartsWith(t.Lead, StringComparison.OrdinalIgnoreCase));
            if (lead.Lead is null) continue;
            Assert.True(lead.Kind == MagicItemGear.ArmourOf(item), $"{item.Name}: expected {lead.Kind}");
            checkedCount++;
        }

        Assert.True(checkedCount >= 8, $"Only {checkedCount} typed magic armours found in {system}");
    }

    // ─── Selecting ───────────────────────────────────────────────

    [Fact]
    public void Select_CarriesThePriceAndTheParsedGear()
    {
        var item = MagicItemGear.Select(Weapon("Great weapon. Smash.", "Headsmasher"), 30);

        Assert.Equal("Headsmasher", item.Name);
        Assert.Equal(MagicItemCategories.MagicWeapon, item.Category);
        Assert.Equal(30, item.PointsCost);
        Assert.Equal(CloseCombatWeaponKey.GreatWeapon, item.CountsAs);
        Assert.Equal(MagicArmourKind.Other, item.ArmourKind);

        Assert.Null(item.CountsAsMounted);
        Assert.False(item.IsMissile);
        Assert.True(MagicItemGear.Select(Weapon("Bow. Twang.", "Asp Bow"), 20).IsMissile);

        var spear = MagicItemGear.Select(Weapon("Light lance/spear. Twilight.", "Spear of Twilight"), 35);
        Assert.Equal(CloseCombatWeaponKey.Spear, spear.CountsAs);
        Assert.Equal(CloseCombatWeaponKey.LightLance, spear.CountsAsMounted);

        var armour = MagicItemGear.Select(Armour("Medium armour. Lucky.", "Armour of Fortune"), 35);
        Assert.Null(armour.CountsAs);
        Assert.Equal(MagicArmourKind.MediumArmour, armour.ArmourKind);
    }

    [Fact]
    public void WithGearFrom_MatchesNameAndCategoryIgnoringCase()
    {
        List<MagicItemEntry> pool = [Armour("Heavy armour. Fate.", "Armour of Destiny")];
        var saved = new SelectedMagicItem { Name = "ARMOUR OF DESTINY", Category = MagicItemCategories.MagicArmour, PointsCost = 60 };

        Assert.Equal(MagicArmourKind.HeavyArmour, MagicItemGear.WithGearFrom(saved, pool).ArmourKind);
        Assert.Equal(MagicArmourKind.Other,
            MagicItemGear.WithGearFrom(saved with { Category = MagicItemCategories.Talisman }, pool).ArmourKind);
        Assert.Same(saved, MagicItemGear.WithGearFrom(saved, []));
    }

    [Fact]
    public void WithGearFrom_CarriesTheMountedWeapon()
    {
        List<MagicItemEntry> pool = [Weapon("Spear/light lance. Dawn.", "Dawnspear")];
        var saved = new SelectedMagicItem { Name = "Dawnspear", Category = MagicItemCategories.MagicWeapon, PointsCost = 30 };

        var restored = MagicItemGear.WithGearFrom(saved, pool);

        Assert.Equal(CloseCombatWeaponKey.Spear, restored.CountsAs);
        Assert.Equal(CloseCombatWeaponKey.LightLance, restored.CountsAsMounted);
    }

    [Fact]
    public void WithGearFrom_CarriesTheMissileFlag()
    {
        List<MagicItemEntry> pool = [Weapon("Elven longbow. Far.", "Bow of Tor Alessi")];
        var saved = new SelectedMagicItem { Name = "Bow of Tor Alessi", Category = MagicItemCategories.MagicWeapon, PointsCost = 30 };

        Assert.True(MagicItemGear.WithGearFrom(saved, pool).IsMissile);
    }
}
