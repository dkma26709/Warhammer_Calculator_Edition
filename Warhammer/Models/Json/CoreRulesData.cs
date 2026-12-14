using System.Text.Json;
using System.Text.Json.Serialization;

namespace Warhammer.Models.Json;

/// <summary>
/// A system's <c>core-rules.json</c> in upstream's format: warhammer-armies-revamped's
/// <c>src/core-rules.json</c>, copied verbatim. <c>template.typ</c> there defines every field.
/// Only the five sections the app reads are mapped; <c>special-rules</c> and <c>spells</c> are
/// left unread.
/// </summary>
/// <remarks>
/// Text is a list of blocks — a string, an array of runs, or a head/note/list/chart/diagram
/// object — kept as <see cref="JsonElement"/> and flattened by
/// <see cref="Warhammer.Services.CoreRulesService.FlattenText"/>.
/// </remarks>
public record CoreRulesData
{
    [JsonPropertyName("magic-items")]
    public MagicItemsSection? MagicItems { get; init; }

    [JsonPropertyName("troop-types")]
    public TroopTypesSection? TroopTypes { get; init; }

    [JsonPropertyName("weapons")]
    public WeaponsSection? Weapons { get; init; }

    [JsonPropertyName("rolls")]
    public RollsSection? Rolls { get; init; }

    [JsonPropertyName("composition")]
    public CompositionSection? Composition { get; init; }
}

// ─── magic-items ─────────────────────────────────────────────────

public record MagicItemsSection
{
    [JsonPropertyName("sections")]
    public List<MagicItemSectionData> Sections { get; init; } = [];
}

public record MagicItemSectionData
{
    /// <summary>weapon, armour, talisman, arcane, enchanted or standard.</summary>
    [JsonPropertyName("category")]
    public string Category { get; init; } = "";

    [JsonPropertyName("intro")]
    public List<JsonElement>? Intro { get; init; }

    [JsonPropertyName("items")]
    public List<CoreMagicItemData> Items { get; init; } = [];
}

/// <summary>A common magic item. <c>type</c>, <c>bound</c>, <c>one-use</c> and <c>common</c> are not read.</summary>
public record CoreMagicItemData
{
    /// <summary>As printed, usually in capitals.</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    /// <summary>A number, null, or an array (tiers, or who-and-price pairs).</summary>
    [JsonPropertyName("cost")]
    public JsonElement Cost { get; init; }

    [JsonPropertyName("only")]
    public string? Only { get; init; }

    [JsonPropertyName("body")]
    public List<JsonElement> Body { get; init; } = [];
}

// ─── troop-types ─────────────────────────────────────────────────

public record TroopTypesSection
{
    [JsonPropertyName("types")]
    public List<TroopTypeData> Types { get; init; } = [];
}

public record TroopTypeData
{
    /// <summary>In capitals and plural, e.g. "MONSTROUS CAVALRY", "WAR MACHINES".</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    [JsonPropertyName("singular")]
    public string? Singular { get; init; }

    [JsonPropertyName("split-profile")]
    [JsonConverter(typeof(SplitProfileConverter))]
    public SplitProfileKind SplitProfile { get; init; }

    [JsonPropertyName("intro")]
    public List<JsonElement>? Intro { get; init; }

    /// <summary>Models wide for a complete rank; null where the type has no RANKS section.</summary>
    [JsonPropertyName("ranks")]
    public int? Ranks { get; init; }

    [JsonPropertyName("fighting-rank")]
    public int? FightingRank { get; init; }

    /// <summary>Null where the type has no SUPPORTING ATTACKS section.</summary>
    [JsonPropertyName("supporting-attacks")]
    [JsonConverter(typeof(SupportingAttacksConverter))]
    public SupportingAttacksData? SupportingAttacks { get; init; }

    /// <summary>The rules every model of the type has.</summary>
    [JsonPropertyName("special-rules")]
    public List<string> SpecialRules { get; init; } = [];

    [JsonPropertyName("body")]
    public List<JsonElement>? Body { get; init; }

    [JsonPropertyName("unit-strength")]
    [JsonConverter(typeof(UnitStrengthConverter))]
    public UnitStrengthData? UnitStrength { get; init; }

    /// <summary>What a Stomp can reach: models with a Line of Sight of 1 or less, 3 for a Monster.</summary>
    [JsonPropertyName("line-of-sight")]
    [JsonConverter(typeof(LineOfSightConverter))]
    public LineOfSightData? LineOfSight { get; init; }

    /// <summary>Blocks keyed by the section they belong to.</summary>
    [JsonPropertyName("notes")]
    public Dictionary<string, List<JsonElement>>? Notes { get; init; }
}

/// <summary><c>split-profile</c>: true, false or "ridden".</summary>
public enum SplitProfileKind
{
    No,
    Yes,
    Ridden,
}

/// <summary>
/// <c>supporting-attacks</c>: a bare number (<see cref="Value"/>) or
/// <c>{rider, mount, without-split-profile}</c>.
/// </summary>
public record SupportingAttacksData
{
    public int? Value { get; init; }
    public int? Rider { get; init; }
    public int? Mount { get; init; }
    public int? WithoutSplitProfile { get; init; }
}

/// <summary>
/// <c>unit-strength</c>: a bare number or <c>{value}</c> (<see cref="Value"/>), or
/// <c>{per-wound}</c> or <c>{per-crew}</c>, each with optional <c>plus-riders</c> and <c>plus-crew</c>.
/// </summary>
public record UnitStrengthData
{
    public int? Value { get; init; }
    public int? PerWound { get; init; }
    public int? PerCrew { get; init; }
    public bool PlusRiders { get; init; }
    public bool PlusCrew { get; init; }
}

/// <summary><c>line-of-sight</c>: a bare number, or <c>{value, ridden}</c>.</summary>
public record LineOfSightData
{
    public int Value { get; init; }
    public int? Ridden { get; init; }
}

// ─── weapons ─────────────────────────────────────────────────────

public record WeaponsSection
{
    [JsonPropertyName("close-combat")]
    public WeaponListData CloseCombat { get; init; } = new();

    [JsonPropertyName("missile")]
    public WeaponListData Missile { get; init; } = new();

    [JsonPropertyName("armour")]
    public ArmourListData Armour { get; init; } = new();
}

public record WeaponListData
{
    [JsonPropertyName("intro")]
    public List<JsonElement>? Intro { get; init; }

    [JsonPropertyName("items")]
    public List<WeaponItemData> Items { get; init; } = [];
}

/// <summary>A close combat or missile weapon. Items have names, in capitals, and no keys.</summary>
public record WeaponItemData
{
    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    [JsonPropertyName("strength")]
    [JsonConverter(typeof(WeaponStrengthDataConverter))]
    public WeaponStrengthData? Strength { get; init; }

    /// <summary>Missile weapons only.</summary>
    [JsonPropertyName("range")]
    public WeaponRangeData? Range { get; init; }

    [JsonPropertyName("special-rules")]
    public List<string> SpecialRules { get; init; } = [];

    /// <summary>Asterisks after a rule or value, by its name, which the notes explain.</summary>
    [JsonPropertyName("marks")]
    public Dictionary<string, int>? Marks { get; init; }

    [JsonPropertyName("notes")]
    public List<JsonElement>? Notes { get; init; }
}

/// <summary><c>strength</c>: a fixed number (<see cref="Value"/>), or <c>{"user": n}</c> for "As user +n".</summary>
public record WeaponStrengthData
{
    public int? Value { get; init; }
    public int? User { get; init; }
}

public record WeaponRangeData
{
    [JsonPropertyName("short")]
    public int Short { get; init; }

    [JsonPropertyName("long")]
    public int Long { get; init; }
}

public record ArmourListData
{
    [JsonPropertyName("intro")]
    public List<JsonElement>? Intro { get; init; }

    [JsonPropertyName("items")]
    public List<ArmourItemData> Items { get; init; } = [];
}

public record ArmourItemData
{
    [JsonPropertyName("name")]
    public string Name { get; init; } = "";

    /// <summary>The save modifier against close combat attacks; the basic save is the save table's.</summary>
    [JsonPropertyName("combat")]
    public int Combat { get; init; }

    [JsonPropertyName("missile")]
    public int Missile { get; init; }

    [JsonPropertyName("special-rules")]
    public List<string> SpecialRules { get; init; } = [];

    [JsonPropertyName("marks")]
    public Dictionary<string, int>? Marks { get; init; }

    [JsonPropertyName("notes")]
    public List<JsonElement>? Notes { get; init; }
}

// ─── rolls ───────────────────────────────────────────────────────

/// <summary>The to-hit, to-wound and save charts, each as the formula it follows, never its cells.</summary>
public record RollsSection
{
    [JsonPropertyName("to-hit-combat")]
    public RollTableData? ToHitCombat { get; init; }

    [JsonPropertyName("to-hit-shooting")]
    public RollTableData? ToHitShooting { get; init; }

    [JsonPropertyName("to-wound")]
    public RollTableData? ToWound { get; init; }

    [JsonPropertyName("save-modifier")]
    public RollTableData? SaveModifier { get; init; }

    [JsonPropertyName("save")]
    public RollTableData? Save { get; init; }
}

/// <summary>
/// One chart. A formula is <c>base</c> (0 if absent) plus a coefficient on each input it names;
/// to-hit-combat has <see cref="Steps"/> instead.
/// </summary>
public record RollTableData
{
    /// <summary>[from, to]: the range of each input the page prints, on both axes of a grid.</summary>
    [JsonPropertyName("print")]
    public int[]? Print { get; init; }

    [JsonPropertyName("formula")]
    public Dictionary<string, int>? Formula { get; init; }

    [JsonPropertyName("steps")]
    public List<RollStepData>? Steps { get; init; }

    [JsonPropertyName("re-roll")]
    public ReRollData? ReRoll { get; init; }

    [JsonPropertyName("second-roll")]
    public SecondRollData? SecondRoll { get; init; }

    [JsonPropertyName("at-least")]
    public int? AtLeast { get; init; }

    [JsonPropertyName("at-most")]
    public int? AtMost { get; init; }
}

/// <summary>A to-hit-combat step: its score holds where <see cref="When"/> is 0 or more; the last has none.</summary>
public record RollStepData
{
    [JsonPropertyName("score")]
    public int Score { get; init; }

    [JsonPropertyName("when")]
    public Dictionary<string, int>? When { get; init; }
}

public record ReRollData
{
    [JsonPropertyName("to")]
    public int To { get; init; }
}

public record SecondRollData
{
    [JsonPropertyName("to")]
    public int To { get; init; }

    /// <summary>"as-last" or "impossible".</summary>
    [JsonPropertyName("beyond")]
    public string Beyond { get; init; } = "";
}

// ─── composition ─────────────────────────────────────────────────

/// <summary>Whole percentages of the army's points, and the duplicates chart as formulas.</summary>
public record CompositionSection
{
    [JsonPropertyName("characters")]
    public CategoryLimitData? Characters { get; init; }

    [JsonPropertyName("core")]
    public CategoryLimitData? Core { get; init; }

    [JsonPropertyName("special")]
    public CategoryLimitData? Special { get; init; }

    [JsonPropertyName("rare")]
    public CategoryLimitData? Rare { get; init; }

    [JsonPropertyName("cost-limit")]
    public CategoryLimitData? CostLimit { get; init; }

    [JsonPropertyName("duplicates")]
    public DuplicatesData? Duplicates { get; init; }
}

public record CategoryLimitData
{
    [JsonPropertyName("min")]
    public int? Min { get; init; }

    [JsonPropertyName("max")]
    public int? Max { get; init; }
}

public record DuplicatesData
{
    /// <summary>The points in one row of the chart.</summary>
    [JsonPropertyName("band")]
    public int Band { get; init; }

    [JsonPropertyName("print")]
    public int[]? Print { get; init; }

    [JsonPropertyName("special")]
    public DuplicateColumnData? Special { get; init; }

    [JsonPropertyName("rare")]
    public DuplicateColumnData? Rare { get; init; }
}

/// <summary>A column: a formula on <c>bands</c>, the number of full bands, and an optional floor.</summary>
public record DuplicateColumnData
{
    [JsonPropertyName("formula")]
    public Dictionary<string, int>? Formula { get; init; }

    [JsonPropertyName("at-least")]
    public int? AtLeast { get; init; }
}

// ─── converters for the values written in more than one shape ──

/// <summary>Reads a value the file writes in more than one shape, through its <see cref="JsonElement"/>.</summary>
public abstract class ShapeConverter<T> : JsonConverter<T>
{
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var doc = JsonDocument.ParseValue(ref reader);
        return FromElement(doc.RootElement);
    }

    protected abstract T FromElement(JsonElement element);

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        throw new NotSupportedException("core-rules.json is read, never written.");

    protected static int? IntProperty(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : null;

    protected static bool BoolProperty(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    protected static JsonException Unexpected(JsonElement element, string what) =>
        new($"core-rules.json: {what} cannot be {element.GetRawText()}.");
}

public sealed class SplitProfileConverter : ShapeConverter<SplitProfileKind>
{
    protected override SplitProfileKind FromElement(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.True => SplitProfileKind.Yes,
        JsonValueKind.False => SplitProfileKind.No,
        JsonValueKind.String when e.GetString() == "ridden" => SplitProfileKind.Ridden,
        _ => throw Unexpected(e, "split-profile"),
    };
}

public sealed class SupportingAttacksConverter : ShapeConverter<SupportingAttacksData>
{
    protected override SupportingAttacksData FromElement(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Number => new SupportingAttacksData { Value = e.GetInt32() },
        JsonValueKind.Object => new SupportingAttacksData
        {
            Rider = IntProperty(e, "rider"),
            Mount = IntProperty(e, "mount"),
            WithoutSplitProfile = IntProperty(e, "without-split-profile"),
        },
        _ => throw Unexpected(e, "supporting-attacks"),
    };
}

public sealed class UnitStrengthConverter : ShapeConverter<UnitStrengthData>
{
    protected override UnitStrengthData FromElement(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Number => new UnitStrengthData { Value = e.GetInt32() },
        JsonValueKind.Object => new UnitStrengthData
        {
            Value = IntProperty(e, "value"),
            PerWound = IntProperty(e, "per-wound"),
            PerCrew = IntProperty(e, "per-crew"),
            PlusRiders = BoolProperty(e, "plus-riders"),
            PlusCrew = BoolProperty(e, "plus-crew"),
        },
        _ => throw Unexpected(e, "unit-strength"),
    };
}

public sealed class LineOfSightConverter : ShapeConverter<LineOfSightData>
{
    protected override LineOfSightData FromElement(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Number => new LineOfSightData { Value = e.GetInt32() },
        JsonValueKind.Object => new LineOfSightData
        {
            Value = IntProperty(e, "value") ?? 0,
            Ridden = IntProperty(e, "ridden"),
        },
        _ => throw Unexpected(e, "line-of-sight"),
    };
}

public sealed class WeaponStrengthDataConverter : ShapeConverter<WeaponStrengthData>
{
    protected override WeaponStrengthData FromElement(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Number => new WeaponStrengthData { Value = e.GetInt32() },
        JsonValueKind.Object => new WeaponStrengthData { User = IntProperty(e, "user") },
        _ => throw Unexpected(e, "strength"),
    };
}
