using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Warhammer.Calculator;
using Warhammer.Models.Enums;

namespace Warhammer.Models.Domain;

public record ParsedSpecialRules
{
    public bool AlwaysStrikesFirst { get; init; }
    public bool AlwaysStrikesLast { get; init; }
    public int? ArmourPiercing { get; init; }
    public bool DevastatingCharge { get; init; }
    public bool Ethereal { get; init; }
    public int? FightInExtraRanks { get; init; }
    public bool FlamingAttacks { get; init; }
    public bool Flammable { get; init; }
    public bool Frenzy { get; init; }
    public bool Hatred { get; init; }
    public string? HatredTarget { get; init; }
    public bool IceAttacks { get; init; }
    public bool IgnoresArmourSaves { get; init; }
    public int? ImpactHits { get; init; }
    public string? ImpactHitsRoll { get; init; }
    public bool KillingBlow { get; init; }
    public bool HeroicKillingBlow { get; init; }
    public bool LightningAttacks { get; init; }
    public bool MagicalAttacks { get; init; }
    public int? MightyBlow { get; init; }
    public int? MultipleWounds { get; init; }
    public string? MultipleWoundsRoll { get; init; }
    public int? NaturalArmour { get; init; }
    public int? Parry { get; init; }
    public bool PoisonedAttacks { get; init; }
    public bool ChaosArmour { get; init; }
    public int? Regeneration { get; init; }
    public int? WardSave { get; init; }
    public int? Stomp { get; init; }
    public string? StompRoll { get; init; }
    public bool Stubborn { get; init; }
    public bool Unbreakable { get; init; }
    public bool Unstable { get; init; }

    /// <summary>
    /// Tomb Kings' Indomitable (wap-v3 only): one fewer wound from <see cref="Unstable"/>.
    /// </summary>
    public bool Indomitable { get; init; }
    public bool Fear { get; init; }
    public bool Terror { get; init; }
    public int? RandomAttacks { get; init; }
    public string? RandomAttacksRoll { get; init; }
    public bool ColdBlooded { get; init; }
    public bool PredatoryFighter { get; init; }
    public bool MurderousProwess { get; init; }
    public bool MartialProwess { get; init; }
    public bool PrimalFury { get; init; }
    public bool FearElves { get; init; }
    public int? Dodge { get; init; }
    public bool ElvenGrace { get; init; }
    public bool Deathblow { get; init; }
    public bool Swordmaster { get; init; }
    public bool OgreCharge { get; init; }

    /// <summary>Mighty Blow (2) in any turn the model charges.</summary>
    public bool ThunderousCharge { get; init; }

    /// <summary>
    /// Mighty Blow (1) in any turn the model charges. wap-v3's Tusker Charge, which replaced the
    /// boar's "Mighty Blow (2) (War Boars only)" on Boar Boyz and Razorgor.
    /// </summary>
    public bool TuskerCharge { get; init; }
    public bool GromrilArmour { get; init; }
    public bool ForestSpirit { get; init; }
    public bool Vampiric { get; init; }
    public bool LanceFormation { get; init; }
    public bool MartialMemories { get; init; }
    public bool ShadowDancesOfLoec { get; init; }
    public bool TreeWhack { get; init; }
    public bool TreeAspects { get; init; }
    public bool Swiftstride { get; init; }
    public bool ImmunityKillingBlow { get; init; }
    public bool ImmunityPoisonedAttacks { get; init; }
    public bool ImmunityFlamingAttacks { get; init; }

    /// <summary>
    /// The unit ignores a Fear-causing enemy's Combat Resolution bonus, whether from
    /// Immunity (Fear), (Terror) or (Psychology), or from causing Fear or Terror itself —
    /// the books grant fear-causers the immunity for free.
    /// </summary>
    public bool ImmunityFear { get; init; }
    public bool Minus1ToBeHit { get; init; }

    /// <summary>Daemon of Nurgle: "Enemy models in base contact suffer -1 to their Weapon Skill", striking and struck.</summary>
    public bool Minus1WSToAttackers { get; init; }
    public bool RerollSuccessfulWoundsAgainst { get; init; }
    public bool Impale { get; init; }
    public bool BlessingOfTheLady { get; init; }

    /// <summary>Bretonnia's Grail Vow: Magical Attacks, Immunity (Psychology) and, by the Blessing of the Lady, a Magical Ward (5+).</summary>
    public bool GrailVow { get; init; }

    // Computed, so a modifier that sets only Ethereal gets its effects too; kept out of saved lists.

    /// <summary>MAGICAL ATTACKS, stated or from ETHEREAL.</summary>
    [JsonIgnore]
    public bool HasMagicalAttacks => MagicalAttacks || Ethereal;

    /// <summary>UNSTABLE, stated or from ETHEREAL.</summary>
    [JsonIgnore]
    public bool IsUnstable => Unstable || Ethereal;

    /// <summary>
    /// The model's Magical Ward (in WAR every <see cref="WardSave"/> is one): that, ETHEREAL's Magical Ward (3+),
    /// Forest Spirit's Magical Ward (5+) and the Blessing of the Lady's 6+, which the Grail Vow raises to 5+
    /// ("Models with the Grail Vow always have a Magical Ward (5+)"), combined (see <see cref="CombineSaves"/>); null if none.
    /// </summary>
    [JsonIgnore]
    public int? MagicalWard => CombineSaves(CombineSaves(CombineSaves(WardSave, Ethereal ? 3 : null),
        ForestSpirit ? 5 : null), GrailVow ? 5 : BlessingOfTheLady ? 6 : null);

    /// <summary>
    /// The model ignores a Fear-causing enemy's Combat Resolution bonus: from <see cref="ImmunityFear"/>, from causing
    /// Fear or Terror itself, or from the Immunity (Psychology) that Frenzy and Unbreakable give ("Unstable units are Unbreakable").
    /// </summary>
    [JsonIgnore]
    public bool HasFearImmunity => ImmunityFear || Fear || Terror || Frenzy || Unbreakable || IsUnstable;

    /// <summary>
    /// The rules a rider defends with, <paramref name="mountsWard"/> counted, the Magical Ward its mount alone has. CAVALRY:
    /// "If the rider and the mount both have armour saves or invulnerable saves these may be combined as normal", so it saves
    /// nobody by itself, nor beside a Parry, which a mounted model cannot use.
    /// </summary>
    public ParsedSpecialRules WithMountsWard(int? mountsWard) =>
        mountsWard is not null && (MagicalWard ?? Regeneration ?? Dodge) is not null
            ? this with { WardSave = CombineSaves(WardSave, mountsWard) }
            : this;

    // The faction rules below are kept out of saved lists: no modifier grants one.

    /// <summary>DAEMONIC, stated or from an <see cref="Alignment"/>. What it gives beside Magical Attacks and a Magical Ward (5+) differs by army.</summary>
    [JsonIgnore]
    public bool Daemonic { get; init; }

    /// <summary>The Chaos God whose Daemon the model is.</summary>
    [JsonIgnore]
    public DaemonAlignment Alignment { get; init; }

    /// <summary>DAEMONIC INSTABILITY: a failed Break test costs a Wound for every point it is failed by, never flight.</summary>
    [JsonIgnore]
    public bool DaemonicInstability { get; init; }

    /// <summary>Daemon of Slaanesh: "For every close combat Attack that causes an unsaved Wound, the model may make an additional Attack."</summary>
    [JsonIgnore]
    public bool AttackPerUnsavedWound { get; init; }

    /// <summary>ANIMATED CONSTRUCT, which UNDEAD includes; <see cref="RedThirst"/> gains nothing from one.</summary>
    [JsonIgnore]
    public bool AnimatedConstruct { get; init; }

    /// <summary>THE RED THIRST: a Vampire that slew a model may recover a Wound at the end of the phase.</summary>
    [JsonIgnore]
    public bool RedThirst { get; init; }

    /// <summary>CURSE OF THE NECROPOLIS: a model removed from play strikes back with hits.</summary>
    [JsonIgnore]
    public bool CurseOfTheNecropolis { get; init; }

    /// <summary>Mark of Slaanesh: the unit "may re-roll the lowest dice" of its pursuit distance.</summary>
    [JsonIgnore]
    public bool MarkOfSlaanesh { get; init; }

    /// <summary>ENSORCELLED WEAPONS: Armour Piercing (1) and Magical Attacks "when using hand weapons" (<see cref="UnitConfiguration.FighterRules"/>).</summary>
    [JsonIgnore]
    public bool EnsorcelledWeapons { get; init; }

    /// <summary>MIXED UNIT: its Leadership tests "are taken using the unit's highest Leadership value", its handlers' included.</summary>
    [JsonIgnore]
    public bool MixedUnit { get; init; }

    /// <summary>VIRTUE OF DISCIPLINE: "Enemies can never claim the Outnumber bonus" against the unit.</summary>
    [JsonIgnore]
    public bool VirtueOfDiscipline { get; init; }

    // "From two or more different sources": what a second source of a rule adds, which Merge records, for two rules of one list too. Kept out of saved lists.

    /// <summary>FRENZY from a second source: "it gains an additional +1 Attack".</summary>
    [JsonIgnore]
    public bool SecondFrenzy { get; init; }

    /// <summary>POISONED ATTACKS from a second source: "it may also re-roll failed To Wound rolls".</summary>
    [JsonIgnore]
    public bool SecondPoisonedAttacks { get; init; }

    /// <summary>KILLING BLOW from a second source: it takes effect "on the To Wound roll of a 5+ rather than a 6".</summary>
    [JsonIgnore]
    public bool SecondKillingBlow { get; init; }

    /// <summary>Heroic Killing Blow from a second source, as <see cref="SecondKillingBlow"/>.</summary>
    [JsonIgnore]
    public bool SecondHeroicKillingBlow { get; init; }

    /// <summary>
    /// HATRED: the target of each source after the first (<see cref="HatredTarget"/>), null for everyone. Two or more
    /// against one foe re-roll "in every turn against that foe, not just the first".
    /// </summary>
    [JsonIgnore]
    public IReadOnlyList<string?> OtherHatredTargets { get; init; } = [];

    /// <summary>The Attacks FRENZY adds: +1, and another from a second source.</summary>
    [JsonIgnore]
    public int FrenzyAttacks => !Frenzy ? 0 : SecondFrenzy ? 2 : 1;

    public List<string> AllRuleNames { get; init; } = [];

    /// <summary>
    /// Merge another set of special rules into this one, as a different source of its rules: Frenzy, Hatred,
    /// Poisoned Attacks and Killing Blow in both sets have a second source.
    /// Booleans OR, invulnerable saves combine (capped at 4+ by combining), Natural Armour takes best (lowest), bonus-type values take best (highest),
    /// strings prefer non-null (this wins ties), AllRuleNames concatenate with each name once.
    /// </summary>
    public ParsedSpecialRules Merge(ParsedSpecialRules other)
    {
        var (multipleWounds, multipleWoundsRoll) = HighestMultipleWounds(this, other);
        return this with
        {
            // Booleans: OR
            AlwaysStrikesFirst = AlwaysStrikesFirst || other.AlwaysStrikesFirst,
            AlwaysStrikesLast = AlwaysStrikesLast || other.AlwaysStrikesLast,
            DevastatingCharge = DevastatingCharge || other.DevastatingCharge,
            Ethereal = Ethereal || other.Ethereal,
            FlamingAttacks = FlamingAttacks || other.FlamingAttacks,
            Flammable = Flammable || other.Flammable,
            Frenzy = Frenzy || other.Frenzy,
            Hatred = Hatred || other.Hatred,
            IceAttacks = IceAttacks || other.IceAttacks,
            IgnoresArmourSaves = IgnoresArmourSaves || other.IgnoresArmourSaves,
            KillingBlow = KillingBlow || other.KillingBlow,
            HeroicKillingBlow = HeroicKillingBlow || other.HeroicKillingBlow,
            LightningAttacks = LightningAttacks || other.LightningAttacks,
            MagicalAttacks = MagicalAttacks || other.MagicalAttacks,
            PoisonedAttacks = PoisonedAttacks || other.PoisonedAttacks,
            ChaosArmour = ChaosArmour || other.ChaosArmour,
            Stubborn = Stubborn || other.Stubborn,
            Unbreakable = Unbreakable || other.Unbreakable,
            Unstable = Unstable || other.Unstable,
            Indomitable = Indomitable || other.Indomitable,
            Fear = Fear || other.Fear,
            Terror = Terror || other.Terror,
            ColdBlooded = ColdBlooded || other.ColdBlooded,
            PredatoryFighter = PredatoryFighter || other.PredatoryFighter,
            MurderousProwess = MurderousProwess || other.MurderousProwess,
            MartialProwess = MartialProwess || other.MartialProwess,
            PrimalFury = PrimalFury || other.PrimalFury,
            FearElves = FearElves || other.FearElves,
            ElvenGrace = ElvenGrace || other.ElvenGrace,
            Deathblow = Deathblow || other.Deathblow,
            Swordmaster = Swordmaster || other.Swordmaster,
            OgreCharge = OgreCharge || other.OgreCharge,
            ThunderousCharge = ThunderousCharge || other.ThunderousCharge,
            TuskerCharge = TuskerCharge || other.TuskerCharge,
            GromrilArmour = GromrilArmour || other.GromrilArmour,
            ForestSpirit = ForestSpirit || other.ForestSpirit,
            Vampiric = Vampiric || other.Vampiric,
            LanceFormation = LanceFormation || other.LanceFormation,
            MartialMemories = MartialMemories || other.MartialMemories,
            ShadowDancesOfLoec = ShadowDancesOfLoec || other.ShadowDancesOfLoec,
            TreeWhack = TreeWhack || other.TreeWhack,
            TreeAspects = TreeAspects || other.TreeAspects,
            Swiftstride = Swiftstride || other.Swiftstride,
            ImmunityKillingBlow = ImmunityKillingBlow || other.ImmunityKillingBlow,
            ImmunityPoisonedAttacks = ImmunityPoisonedAttacks || other.ImmunityPoisonedAttacks,
            ImmunityFlamingAttacks = ImmunityFlamingAttacks || other.ImmunityFlamingAttacks,
            ImmunityFear = ImmunityFear || other.ImmunityFear,
            Minus1ToBeHit = Minus1ToBeHit || other.Minus1ToBeHit,
            Minus1WSToAttackers = Minus1WSToAttackers || other.Minus1WSToAttackers,
            RerollSuccessfulWoundsAgainst = RerollSuccessfulWoundsAgainst || other.RerollSuccessfulWoundsAgainst,
            Impale = Impale || other.Impale,
            BlessingOfTheLady = BlessingOfTheLady || other.BlessingOfTheLady,
            GrailVow = GrailVow || other.GrailVow,
            Daemonic = Daemonic || other.Daemonic,
            Alignment = Alignment == DaemonAlignment.None ? other.Alignment : Alignment,
            DaemonicInstability = DaemonicInstability || other.DaemonicInstability,
            AttackPerUnsavedWound = AttackPerUnsavedWound || other.AttackPerUnsavedWound,
            AnimatedConstruct = AnimatedConstruct || other.AnimatedConstruct,
            RedThirst = RedThirst || other.RedThirst,
            CurseOfTheNecropolis = CurseOfTheNecropolis || other.CurseOfTheNecropolis,
            MarkOfSlaanesh = MarkOfSlaanesh || other.MarkOfSlaanesh,
            VirtueOfDiscipline = VirtueOfDiscipline || other.VirtueOfDiscipline,
            EnsorcelledWeapons = EnsorcelledWeapons || other.EnsorcelledWeapons,
            MixedUnit = MixedUnit || other.MixedUnit,

            // A second source: the rule in both sets, or already from two in one
            SecondFrenzy = SecondFrenzy || other.SecondFrenzy || (Frenzy && other.Frenzy),
            SecondPoisonedAttacks = SecondPoisonedAttacks || other.SecondPoisonedAttacks || (PoisonedAttacks && other.PoisonedAttacks),
            SecondKillingBlow = SecondKillingBlow || other.SecondKillingBlow || (KillingBlow && other.KillingBlow),
            SecondHeroicKillingBlow = SecondHeroicKillingBlow || other.SecondHeroicKillingBlow || (HeroicKillingBlow && other.HeroicKillingBlow),

            // Hatred: each source keeps its own target, the first of them in HatredTarget
            HatredTarget = Hatred ? HatredTarget : other.Hatred ? other.HatredTarget : HatredTarget ?? other.HatredTarget,
            OtherHatredTargets = Hatred && other.Hatred
                ? [.. OtherHatredTargets, other.HatredTarget, .. other.OtherHatredTargets]
                : Hatred ? OtherHatredTargets : other.OtherHatredTargets,

            // Invulnerable saves: two sources of one kind combine (CombineSaves), as PARRY, DODGE and REGENERATION say: "This is cumulative with other sources of …".
            WardSave = CombineSaves(WardSave, other.WardSave),
            Regeneration = CombineSaves(Regeneration, other.Regeneration),
            Parry = CombineSaves(Parry, other.Parry),
            Dodge = CombineSaves(Dodge, other.Dodge),

            // Save-type: take best (lower is better)
            NaturalArmour = MinNullable(NaturalArmour, other.NaturalArmour),

            // Two bonus-type rules say outright that they add. Both books use the same sentence
            // for each — "This rule is cumulative with other sources of Mighty Blow" (2.32 p63,
            // 3.11 p64) and the same of Armour Piercing (2.32 p58, 3.11 p58) — so neither is a
            // v3 divergence, and a second source adds rather than masking the first.
            ArmourPiercing = SumNullable(ArmourPiercing, other.ArmourPiercing),
            MightyBlow = SumNullable(MightyBlow, other.MightyBlow),

            // MULTIPLE WOUNDS: of two sets "use only the highest possible set before rolling"
            MultipleWounds = multipleWounds,
            MultipleWoundsRoll = multipleWoundsRoll,

            // Bonus-type: take best (higher is better)
            FightInExtraRanks = MaxNullable(FightInExtraRanks, other.FightInExtraRanks),
            ImpactHits = MaxNullable(ImpactHits, other.ImpactHits),
            Stomp = MaxNullable(Stomp, other.Stomp),
            RandomAttacks = MaxNullable(RandomAttacks, other.RandomAttacks),

            // Strings: prefer non-null, this wins ties
            ImpactHitsRoll = ImpactHitsRoll ?? other.ImpactHitsRoll,
            StompRoll = StompRoll ?? other.StompRoll,
            RandomAttacksRoll = RandomAttacksRoll ?? other.RandomAttacksRoll,

            // Lists: concatenate, each name once — a troop type's rule its entry also lists, say
            AllRuleNames = DistinctNames(AllRuleNames, other.AllRuleNames),
        };
    }

    /// <summary>
    /// A unit's own rules, this set, with those its troop type grants every model merged in. As
    /// <see cref="Merge"/>, except that a granted rule this set already states under the same name
    /// (ignoring the bracketed value and case) is left out of <see cref="AllRuleNames"/>: a Rhinox
    /// Chariot's own Impact Hits (D3) replaces its Chariot type's Impact Hits (D6), and lists alone.
    /// The values need no such care: Merge lets this set's roll win, and a fixed count beats a roll.
    /// </summary>
    /// <remarks>
    /// Kept apart from Merge, whose name list must keep two rules that differ only in their
    /// value — a magic item's Immunity (Poisoned Attacks) beside the unit's Immunity (Fear).
    /// </remarks>
    public ParsedSpecialRules WithGranted(ParsedSpecialRules granted)
    {
        var stated = AllRuleNames.Select(StatedRuleName).OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var notStated = granted.AllRuleNames.Where(n => !stated.Contains(ExtractNameAndParam(n).Name)).ToList();
        return Merge(granted with { AllRuleNames = notStated });
    }

    /// <summary>
    /// A listed rule's name without its value, or null for a rule the book scopes to one model:
    /// "Terror (Rider only)" does not state the Terror its type grants every model.
    /// </summary>
    private static string? StatedRuleName(string displayName)
    {
        var (name, param) = ExtractNameAndParam(displayName);
        return param != null && IsScopeQualifier(param) ? null : name;
    }

    /// <summary>Both lists in order, a name already met (ignoring case) left out.</summary>
    private static List<string> DistinctNames(List<string> first, List<string> second)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return first.Concat(second).Where(seen.Add).ToList();
    }

    private static int? MinNullable(int? a, int? b) =>
        a.HasValue && b.HasValue ? Math.Min(a.Value, b.Value) :
        a ?? b;

    private static int? MaxNullable(int? a, int? b) =>
        a.HasValue && b.HasValue ? Math.Max(a.Value, b.Value) :
        a ?? b;

    // The set with the highest maximum, a fixed value over a roll that can do no better; the other is left null.
    private static (int? Fixed, string? Roll) HighestMultipleWounds(ParsedSpecialRules a, ParsedSpecialRules b)
    {
        var highest = MaxNullable(a.MultipleWounds, b.MultipleWounds);
        var roll = DiceRoller.Maximum(b.MultipleWoundsRoll) > DiceRoller.Maximum(a.MultipleWoundsRoll)
            ? b.MultipleWoundsRoll : a.MultipleWoundsRoll;
        return roll is null || highest >= DiceRoller.Maximum(roll) ? (highest, null) : (null, roll);
    }

    private static int? SumNullable(int? a, int? b) =>
        a.HasValue && b.HasValue ? a.Value + b.Value :
        a ?? b;

    /// <summary>
    /// Rules the army book scopes to one named model in a unit, keyed by the name it gives —
    /// the "War Boars" of "Mighty Blow (2) (War Boars only)". Which model that is depends on the
    /// unit's profiles, which the parser cannot see, so resolving the name is left to
    /// <c>GameDataRepository</c>.
    /// </summary>
    public readonly record struct ScopedRules(string Scope, ParsedSpecialRules Rules);

    /// <summary>
    /// A rule list split into the rules that apply to the whole unit and those the book scopes to
    /// one model. <see cref="AllRuleNames"/> on <paramref name="UnitWide"/> still lists every rule
    /// including the scoped ones, so nothing disappears from a rules display.
    /// </summary>
    public sealed record ScopedRuleSets(ParsedSpecialRules UnitWide, IReadOnlyList<ScopedRules> Scoped);

    /// <summary>
    /// Parse a rule list, keeping only the rules that apply to the whole unit. Rules the book
    /// scopes to one model are excluded — applying them unit-wide arms every model with a mount's
    /// or a champion's rule. Use <see cref="ParseScoped"/> to get those back.
    /// </summary>
    public static ParsedSpecialRules Parse(string? specialRulesText)
        => ParseScoped(specialRulesText).UnitWide;

    /// <summary>
    /// The rules a Daemon has by its alignment, without what DAEMONIC gives beside Magical Attacks and the Magical
    /// Ward (5+), which differs by army; <see cref="DaemonAlignment.None"/> is DAEMONIC alone.
    /// </summary>
    public static ParsedSpecialRules OfAlignment(DaemonAlignment alignment) =>
        WithDaemonicSave(AlignmentAlone(alignment));

    // "In addition to the rules above", so an alignment is Daemonic. Its Magic Resistance has no effect in combat.
    private static ParsedSpecialRules AlignmentAlone(DaemonAlignment alignment)
    {
        var rules = new ParsedSpecialRules { Daemonic = true, Alignment = alignment, Hatred = alignment != DaemonAlignment.None };
        return alignment switch
        {
            DaemonAlignment.Khorne => rules with { HatredTarget = "Daemons of Slaanesh", MightyBlow = 1 },
            DaemonAlignment.Nurgle => rules with { HatredTarget = "Daemons of Tzeentch", PoisonedAttacks = true, Minus1WSToAttackers = true },
            DaemonAlignment.Slaanesh => rules with { HatredTarget = "Daemons of Khorne", ArmourPiercing = 1, AttackPerUnsavedWound = true },
            DaemonAlignment.Tzeentch => rules with { HatredTarget = "Daemons of Nurgle", WardSave = 6 },
            _ => rules,
        };
    }

    // DAEMONIC: "Magical Attacks, Magical Ward (5+)", once however many of the rules make the model a Daemon.
    private static ParsedSpecialRules WithDaemonicSave(ParsedSpecialRules rules) => rules.Daemonic
        ? rules with { MagicalAttacks = true, WardSave = CombineSaves(rules.WardSave, 5) }
        : rules;

    /// <summary>
    /// The rules a differently named rule gives, which is a source of them beside the same rules stated by name; null
    /// for a rule that is none.
    /// </summary>
    private static ParsedSpecialRules? GivenBy(string name, string? param) => name.ToLowerInvariant() switch
    {
        "daemon of khorne" => AlignmentAlone(DaemonAlignment.Khorne),
        "daemon of nurgle" => AlignmentAlone(DaemonAlignment.Nurgle),
        "daemon of slaanesh" => AlignmentAlone(DaemonAlignment.Slaanesh),
        "daemon of tzeentch" => AlignmentAlone(DaemonAlignment.Tzeentch),
        "mark of khorne" => new ParsedSpecialRules { Frenzy = true },
        // ETERNAL HATRED: "the Hatred special rule in addition to Hatred (High Elves)".
        "eternal hatred" => new ParsedSpecialRules { Hatred = true, OtherHatredTargets = ["High Elves"] },
        "ancestral grudge" => new ParsedSpecialRules { Hatred = true, HatredTarget = param ?? "Orcs, Goblins, Skaven" },
        _ => null,
    };

    /// <summary>
    /// Parse a rule list into unit-wide rules plus the per-model scoped ones. A bracket that is one of
    /// <paramref name="profileNames"/>, the entry's own, names a model without the "only": "Daemonic (Daemonic Steed)".
    /// </summary>
    public static ScopedRuleSets ParseScoped(string? specialRulesText, IReadOnlyList<string?>? profileNames = null)
    {
        if (string.IsNullOrWhiteSpace(specialRulesText))
            return new ScopedRuleSets(new ParsedSpecialRules(), []);

        var text = Preprocess(specialRulesText);
        var result = new ParsedSpecialRules();
        var allNames = new List<string>();
        var scoped = new List<(string Model, string Rule)>();
        // What differently named rules give, each a source of its own; one written twice is still one source.
        var given = new ParsedSpecialRules();
        var givers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var parts = SplitIntoRuleParts(text);

        foreach (var part in parts)
        {
            var (name, rawParam) = ExtractNameAndParam(part.Trim());
            if (string.IsNullOrWhiteSpace(name)) continue;

            // "(see Warrior Priest)" is the book pointing at where the rule is written out, not a
            // value or a scope. It belongs in neither the badge nor the parse.
            var param = StripCrossReference(rawParam);

            var displayName = param != null ? $"{name} ({param})" : name;
            allNames.Add(displayName);

            // "<Rule> (<Model> only)" and "<Rule> (<value>) (<Model> only)" both scope the rule to
            // one model. Peel the scope off and parse what is left on its own, so the rule reaches
            // its arm — the two-parenthetical form used to reach no arm at all, while the
            // one-parenthetical form was applied to the whole unit.
            if (ScopeOf(name, param, profileNames) is { } scope)
            {
                scoped.Add(scope);
                continue;
            }

            if (GivenBy(name, param) is { } rules)
            {
                if (givers.Add(name)) given = given.Merge(rules);
                continue;
            }

            result = name.ToLowerInvariant() switch
            {
                "always strikes first" => result with { AlwaysStrikesFirst = true },
                "always strikes last" => result with { AlwaysStrikesLast = true },
                "armour piercing" => result with { ArmourPiercing = ParseIntParam(param) ?? 1 },
                "chaos armour" => result with { ChaosArmour = true },
                "devastating charge" => result with { DevastatingCharge = true },
                "ethereal" => result with { Ethereal = true },
                "fight in extra ranks" => result with { FightInExtraRanks = ParseIntParam(param) ?? 1 },
                "flaming attacks" => result with { FlamingAttacks = true },
                "flammable" => result with { Flammable = true },
                "frenzy" => result with { Frenzy = true },
                // Stated twice it is one source, against every foe either names.
                "hatred" => result with
                {
                    Hatred = true,
                    HatredTarget = !result.Hatred ? param
                        : param is null || result.HatredTarget is null ? null : $"{result.HatredTarget}, {param}"
                },
                "ice attacks" => result with { IceAttacks = true },
                "ignores armour saves" => result with { IgnoresArmourSaves = true },
                "impact hits" => result with { ImpactHits = ParseIntParam(param), ImpactHitsRoll = ParseDiceParam(param) },
                "killing blow" => result with { KillingBlow = true },
                "heroic killing blow" => result with { HeroicKillingBlow = true },
                "lightning attacks" => result with { LightningAttacks = true },
                "magical attacks" => result with { MagicalAttacks = true },
                // Not additive within one list, even though Mighty Blow is cumulative across
                // sources (see Merge). Every unit that lists it twice is a rider/mount split —
                // "Mighty Blow (1), Mighty Blow (2) (War Boars only)" — where the two numbers
                // belong to two different models, so adding them would arm the rider with the
                // mount's bonus.
                "mighty blow" => result with { MightyBlow = ParseIntParam(param) ?? 1 },
                "multiple wounds" => result with { MultipleWounds = ParseIntParam(param), MultipleWoundsRoll = ParseDiceParam(param) },
                "natural armour" => result with { NaturalArmour = ParseSaveParam(param) },
                "parry" => result with { Parry = CombineSaves(result.Parry, ParseSaveParam(param)) },
                "poisoned attacks" => result with { PoisonedAttacks = true },
                "regeneration" => result with { Regeneration = CombineSaves(result.Regeneration, ParseSaveParam(param) ?? 4) },
                // wap-v3 renamed Ward Save to Magical Ward: "Models with this rule gain an
                // invulnerable save as indicated in the brackets" (3.11 p63). The two saves are
                // the same rule renamed — 2.32 p38 "WARD SAVES" and 3.11 p38 "INVULNERABLE
                // SAVES" carry the same sentences, down to working like armour saves but never
                // being modified by the attack's Strength. No wap-v3 unit's rule list uses the
                // v2 spelling at all, so without this name every v3 ward save was dropped: the
                // data went from 0 units with a parseable ward save to 28.
                "ward save" or "magical ward" => result with { WardSave = CombineSaves(result.WardSave, ParseSaveParam(param)) },
                "stomp" => result with { Stomp = ParseIntParam(param), StompRoll = ParseDiceParam(param) },
                "stubborn" => result with { Stubborn = true },
                "unbreakable" => result with { Unbreakable = true },
                "unstable" => result with { Unstable = true },

                // Tomb Kings, wap-v3 only: "Models with this special rule suffer 1 Wound less
                // than they normally would due to the Unstable special rule" (Tomb Kings 3.1 p4).
                "indomitable" => result with { Indomitable = true },
                "fear" => result with { Fear = true },
                "terror" => result with { Terror = true },
                "random attacks" => result with { RandomAttacks = ParseIntParam(param), RandomAttacksRoll = ParseDiceParam(param) },
                "cold-blooded" or "cold blooded" => result with { ColdBlooded = true },
                "predatory fighter" => result with { PredatoryFighter = true },
                "murderous prowess" => result with { MurderousProwess = true },
                "martial prowess" => result with { MartialProwess = true },
                "martial memories" => result with { MartialMemories = true },
                "primal fury" => result with { PrimalFury = true },
                "valour of ages" => result,
                "fear elves" => result with { FearElves = true },
                "dodge" => result with { Dodge = CombineSaves(result.Dodge, ParseSaveParam(param) ?? 6) },
                "elven grace" => result with { ElvenGrace = true },
                "deathblow" => result with { Deathblow = true },
                "swiftstride" => result with { Swiftstride = true },
                "swordmaster" => result with { Swordmaster = true },
                "ogre charge" => result with { OgreCharge = true },
                "thunderous charge" => result with { ThunderousCharge = true },
                // "Models with this special rule have the Mighty Blow (1) special rule in any
                // turn that they charge" — wap-v3 Orcs & Goblins and Beastmen.
                "tusker charge" => result with { TuskerCharge = true },
                "gromril armour" => result with { GromrilArmour = true },
                "forest spirit" => result with { ForestSpirit = true, Fear = true, MagicalAttacks = true },
                "vampiric" => result with { Vampiric = true, Fear = true },
                "lance formation" => result with { LanceFormation = true },
                "shadow dances of loec" => result with { ShadowDancesOfLoec = true },
                "tree whack" => result with { TreeWhack = true },
                "tree aspects" => result with { TreeAspects = true },
                "jungle poisons" => result,
                "khainite" => result,
                "armed to da teef" => result,
                // ANIMATED CONSTRUCT: Unbreakable. UNDEAD: "the Animated Construct, Fear, and Unstable special rules".
                "animated construct" => result with { AnimatedConstruct = true, Unbreakable = true },
                "undead" => result with { AnimatedConstruct = true, Unbreakable = true, Fear = true, Unstable = true },
                "chill grasp" => result,
                "strength in numbers" => result,
                "bloodgreed" => result,
                "blood frenzy" => result,
                "resolute" => result,
                "scurry away" => result,
                "verminous valour" => result,

                // Its save and Magical Attacks are added below; UnitConfiguration.ScopeRules adds the army's part.
                "daemonic" => result with { Daemonic = true },
                // DAEMONIC INSTABILITY, as the Warriors of Chaos' Daemon Prince has it: Unbreakable, but with a test.
                "daemonic instability" => result with { DaemonicInstability = true, Unbreakable = true },
                // HELLBOUND: "the Fear, Magical Attacks and Magical Ward (6+) special rules".
                "hellbound" => result with { Fear = true, MagicalAttacks = true, WardSave = CombineSaves(result.WardSave, 6) },

                // Chaos marks
                // Its +1 Toughness is "included in profile".
                "mark of nurgle" => result,
                "mark of slaanesh" => ParseImmunity(result with { MarkOfSlaanesh = true }, "Psychology"),
                "mark of tzeentch" => result with { WardSave = CombineSaves(result.WardSave, 6) },

                // Faction-wide defensive rules
                "the red thirst" => result with { RedThirst = true },
                // Its Magical Ward (6+), 5+ with the Grail Vow, is counted in MagicalWard.
                "blessing of the lady" => result with { BlessingOfTheLady = true },
                // THE GRAIL VOW: "the Immunity (Psychology) and Magical Attacks special rules".
                "the grail vow" or "grail vow" => ParseImmunity(result with { GrailVow = true, MagicalAttacks = true }, "Psychology"),

                // Immunity variants
                "immunity" => ParseImmunity(result, param),

                // Tomb Kings
                "curse of the necropolis" => result with { CurseOfTheNecropolis = true },

                // Bretonnia / misc
                "impale" => result with { Impale = true },
                "virtue of discipline" => result with { VirtueOfDiscipline = true },
                "ensorcelled weapons" => result with { EnsorcelledWeapons = true },
                "mixed unit" => result with { MixedUnit = true },

                _ => result
            };
        }

        if (givers.Count > 0) result = result.Merge(given);

        // One model's rules are one list. The outer list names them already, scope included, so their own names are cleared.
        var perModel = scoped.GroupBy(s => s.Model, s => s.Rule, StringComparer.OrdinalIgnoreCase)
            .Select(g => new ScopedRules(g.Key, Parse(string.Join(", ", g)) with { AllRuleNames = [] }))
            .ToList();

        return new ScopedRuleSets(
            ApplyImplicitImmunities(WithDaemonicSave(result)) with { AllRuleNames = allNames },
            perModel);
    }

    /// <summary>
    /// Split a "(… only)" scope, or one of <paramref name="profileNames"/>, off a rule, if it has one. Returns the
    /// model the book names and the rule text without it, or null when the rule applies to the whole unit.
    /// </summary>
    private static (string Model, string Rule)? ScopeOf(string name, string? param, IReadOnlyList<string?>? profileNames)
    {
        // "Mighty Blow (2) (War Boars only)" arrives as name="Mighty Blow (2)", param="War Boars
        // only", because ExtractNameAndParam takes the last parenthetical as the parameter.
        if (param == null)
            return null;
        if (IsScopeQualifier(param))
            return (ScopeName(param), name.Trim());

        return profileNames?.Any(p => ModelScope.IsNameOf(param, p)) == true ? (param, name.Trim()) : null;
    }

    /// <summary>
    /// True for a parameter that names a model rather than carrying the rule's value — "War Boars
    /// only", "Slave Master only", "Johann van Hal only, see Witch Hunter Captain". The word can
    /// sit mid-parameter when a cross-reference follows it, and no value — "4+", "D3", "2",
    /// "Psychology" — ever contains it.
    /// </summary>
    private static bool IsScopeQualifier(string param) => OnlyQualifier.IsMatch(param);

    private static readonly Regex OnlyQualifier =
        new(@"\bonly\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>The model name inside a scope qualifier, with "only" and any aside removed.</summary>
    private static string ScopeName(string param)
    {
        var name = Regex.Replace(param, @"\bonly\b", "", RegexOptions.IgnoreCase);
        // "Johann van Hal only, see Witch Hunter Captain" — the cross-reference is not the model.
        int comma = name.IndexOf(',');
        if (comma >= 0)
            name = name[..comma];
        return name.Trim().Trim(',', '.', ' ');
    }

    private static string Preprocess(string text)
    {
        // Join lines where previous line ends with comma (wrapped text from PDF)
        text = Regex.Replace(text, @",\s*\n\s*", ", ");

        // Truncate at \n followed by an all-caps word (3+ chars) — the next unit's header. Bullets
        // are deliberately not a cutoff any more: they introduce rule definitions, which
        // SplitIntoRuleParts reduces to their names rather than discarding.
        var cutoff = Regex.Match(text, @"\n(?=[A-Z]{3,})");
        if (cutoff.Success)
            text = text[..cutoff.Index];

        // The PDF breaks a hyphenated word across lines and the extractor keeps the gap:
        // "Wall- crawler", "Arch- Lector". Two spellings of one rule otherwise reach the badges.
        text = HyphenBreak.Replace(text, "-");

        // The extractor runs the next page's banner onto the end of the last rule —
        // "Undead CHARACTERS", "Fly (9) MARKED SPECIAL UNITS". Left on, the banner rides into the
        // rule name and the rule reaches no arm: the wap-v3 Tomb Banshee stopped being Undead and
        // Scyla Anfingrimm stopped being Unbreakable. The books never set a rule name in caps, so
        // a trailing all-caps run is always the banner.
        var header = TrailingPageBanner.Match(text);
        if (header.Success && header.Index > 0)
            text = text[..header.Index];

        return text;
    }

    private static readonly Regex HyphenBreak =
        new(@"(?<=\p{L})-\s+(?=\p{L})", RegexOptions.Compiled);

    private static readonly Regex TrailingPageBanner =
        new(@"\s+[A-Z]{3,}(?:\s+\(?[A-Z]{2,}\)?)*\s*$", RegexOptions.Compiled);

    /// <summary>
    /// Split a rule list into the individual rules to parse.
    /// </summary>
    /// <remarks>
    /// A unit's rule list is normally "Fear, Stubborn, Ward Save (5+)" — comma separated names.
    /// But when a rule is unique to the unit the books write it out in full instead, as a bullet:
    /// "• Militia: Models with this special rule can use the Support Fire …". Comma-splitting that
    /// paragraph produced a badge holding the entire sentence plus a handful of prose fragments
    /// ("add 1 dice to your dispel pool"), so a bulleted definition is reduced to the name in front
    /// of its colon and is never comma-split — which also lets a rule name contain a comma, as
    /// Kurdoss Valentian's "If I Cannot Rule, None Shall Rule!" does.
    /// </remarks>
    private static List<string> SplitIntoRuleParts(string text)
    {
        var segments = text.Split('•');

        // Anything before the first bullet is an ordinary comma-separated list.
        var parts = SplitRules(segments[0]);

        foreach (var segment in segments.Skip(1))
        {
            int colon = segment.IndexOf(':');

            // No colon in a name-length prefix means this bullet is prose or an options line
            // rather than a rule definition, and it has no name to show.
            if (colon < 0 || colon > MaxRuleNameLength) continue;

            var name = segment[..colon].Trim();
            if (name.Length > 0) parts.Add(name);
        }

        return parts;
    }

    /// <summary>How far into a bullet a colon can sit and still be a rule name's.</summary>
    private const int MaxRuleNameLength = 60;

    /// <summary>
    /// Drop a "see …" cross-reference from a rule's parenthetical, leaving whatever else it holds.
    /// "(see Cairn Wraiths)" carries nothing else and becomes null; "(Johann van Hal only, see
    /// Witch Hunter Captain)" keeps the scope that resolves the rule to a model.
    /// </summary>
    private static string? StripCrossReference(string? param)
    {
        if (param == null) return null;

        var stripped = CrossReference.Replace(param, "").Trim().TrimEnd(',', ' ');
        return stripped.Length > 0 ? stripped : null;
    }

    private static readonly Regex CrossReference =
        new(@"(?:^|,\s*)see\b.*$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static List<string> SplitRules(string text)
    {
        var parts = new List<string>();
        int depth = 0;
        int start = 0;

        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '(') depth++;
            else if (text[i] == ')') depth--;
            else if (text[i] == ',' && depth == 0 && IsStartOfNewRule(text, i + 1))
            {
                parts.Add(text[start..i]);
                start = i + 1;
            }
        }

        if (start < text.Length)
            parts.Add(text[start..]);

        return parts;
    }

    /// <summary>
    /// Whether the text after a top-level comma begins a new rule rather than continuing the
    /// current one's name. The books capitalise every rule name, so a lowercase word after the
    /// comma is still inside the name it follows — Lokhir Fellheart's "At them, you Curs!" was
    /// otherwise served as the two badges "At them" and "you Curs!".
    /// </summary>
    private static bool IsStartOfNewRule(string text, int index)
    {
        while (index < text.Length && char.IsWhiteSpace(text[index]))
            index++;

        return index >= text.Length || !char.IsLower(text[index]);
    }

    private static (string Name, string? Param) ExtractNameAndParam(string rule)
    {
        // The books end the last rule of a list with a full stop and the extractor keeps it.
        // Strip it before matching, not after: left in place it either rides along inside the
        // name ("Stubborn.") or defeats the parenthetical match outright, because the pattern
        // below requires the string to end at ')' ("Natural Armour (3+)."). Either way the rule
        // reaches no arm in Parse and is silently dropped — which is how four Giants stopped
        // being Stubborn and the Star Dragon lost its 2+ Natural Armour.
        // The marker can lead as well as trail — wap-v2 and v3 both give Scyla Anfingrimm
        // "*Random Attacks (D6+2)", and the asterisk cost him the rule in both.
        var trimmed = rule.Trim().TrimStart('*', ' ').TrimEnd('.', '*', ' ');

        var match = Regex.Match(trimmed, @"^(.+?)\s*\(([^)]+)\)\s*\*?\s*$");
        if (match.Success)
            return (match.Groups[1].Value.Trim(), match.Groups[2].Value.Trim());

        return (trimmed, null);
    }

    private static int? ParseIntParam(string? param)
    {
        if (param == null) return null;
        var cleaned = param.TrimEnd('+');
        if (int.TryParse(cleaned, out var val)) return val;
        return null;
    }

    private static string? ParseDiceParam(string? param)
    {
        if (param != null && param.Contains('D', StringComparison.OrdinalIgnoreCase))
            return param;
        return null;
    }

    /// <summary>
    /// The die roll a save needs, from either spelling of it. The books write "6+", but the
    /// extractor produced "Natural Armour (+6)" for the wap-v2 Chaos Troll, and the transposed
    /// form matched nothing and left the troll with no natural armour at all.
    /// </summary>
    private static int? ParseSaveParam(string? param)
    {
        if (param == null) return null;
        var m = Regex.Match(param, @"(?:(\d)\+|\+(\d))");
        if (!m.Success) return null;
        return int.Parse(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value);
    }

    /// <summary>
    /// Combine two sources of one kind of invulnerable save — wards, Regeneration, Parry or Dodge — treating null
    /// as none, as INVULNERABLE SAVES combine (see <see cref="InvulnerableSave.Combine(int, int)"/>): never better
    /// than 4+ by combining, a single better save standing.
    /// </summary>
    private static int? CombineSaves(int? a, int? b)
    {
        if (a is null) return b;
        if (b is null) return a;

        return InvulnerableSave.Combine(a.Value, b.Value);
    }


    /// <summary>
    /// Parse Immunity(target) into the appropriate boolean flags.
    /// Target can be comma-separated, e.g. "Killing Blow, Poisoned Attacks".
    /// </summary>
    private static ParsedSpecialRules ParseImmunity(ParsedSpecialRules result, string? param)
    {
        if (string.IsNullOrWhiteSpace(param)) return result;

        // "Immunity (Fear/Terror)" uses a slash where the rest of the book uses commas.
        var targets = param.Split([',', '/'],
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        foreach (var target in targets)
        {
            result = target.ToLowerInvariant() switch
            {
                "killing blow" => result with { ImmunityKillingBlow = true },
                "poisoned attacks" => result with { ImmunityPoisonedAttacks = true },
                "flaming attacks" => result with { ImmunityFlamingAttacks = true },
                // Immunity (Psychology) covers Panic, Fear and Terror. Only the Fear/Terror
                // half is combat-relevant: it cancels a Fear-causing enemy's CR bonus.
                "fear" or "terror" or "psychology" => result with { ImmunityFear = true },
                _ => result
            };
        }

        return result;
    }

    /// <summary>
    /// Fold in the immunities the books grant implicitly, so a reader of
    /// <see cref="ImmunityFear"/> gets the right answer without having to know the rule.
    /// </summary>
    private static ParsedSpecialRules ApplyImplicitImmunities(ParsedSpecialRules rules) =>
        (rules.Fear || rules.Terror) && !rules.ImmunityFear
            ? rules with { ImmunityFear = true }
            : rules;
}
