using System.Globalization;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Warhammer.Models.Domain;
using Warhammer.Models.Json;

namespace Warhammer.Services;

/// <summary>
/// Loads the active system's <c>core-rules.json</c>, in upstream's format, and computes its
/// charts from the formulas the file holds, as warhammer-armies-revamped's
/// <c>template.typ</c> does when it prints them.
/// </summary>
public partial class CoreRulesService
{
    private readonly HttpClient _http;
    private readonly GameSystemService _system;
    private CoreRulesData? _data;
    private bool _loaded;

    // Charts are read inside the simulation's innermost loops, so every cell is computed once
    // at load rather than on every lookup.
    private RollGrid? _toHit;
    private RollGrid? _toWound;
    private RollLine? _saveModifier;
    private RollLine? _save;

    /// <summary>A die score's carry: a 7 is a 6 and then a 2+.</summary>
    private const int Carry = 5;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public CoreRulesService(HttpClient http, GameSystemService system)
    {
        _http = http;
        _system = system;
    }

    public CoreRulesData Data => _data ?? throw new InvalidOperationException("Core rules not loaded. Call EnsureLoadedAsync first.");

    public async Task EnsureLoadedAsync()
    {
        if (_loaded) return;
        var data = await _http.GetFromJsonAsync<CoreRulesData>(_system.DataPath("core-rules.json"), JsonOptions)
            ?? throw new InvalidOperationException("Failed to load core-rules.json");
        Initialize(data);
    }

    /// <summary>
    /// Adopt an already-deserialized rules set, computing its charts. Separate from
    /// <see cref="EnsureLoadedAsync"/> so callers holding the JSON can skip the HTTP fetch.
    /// </summary>
    public void Initialize(CoreRulesData data)
    {
        var rolls = data.Rolls ?? throw Missing("rolls");
        // No to-hit chart uses a confirming second roll, and the resolver relies on that, so a
        // compound cell there is rejected rather than silently half-applied.
        _toHit = Grid(rolls.ToHitCombat, "to-hit-combat", "attacker", "target", allowCompound: false);
        _toWound = Grid(rolls.ToWound, "to-wound", "strength", "toughness", allowCompound: true);
        _saveModifier = Line(rolls.SaveModifier, "save-modifier", "strength");
        _save = Line(rolls.Save, "save", "modifier");
        _data = data;
        _loaded = true;
    }

    // ─── Lookups ─────────────────────────────────────────────────

    /// <summary>What a close combat attack must roll to hit. WS values clamped to the chart's range.</summary>
    public RollRequirement GetToHitRequirement(int attackerWS, int defenderWS) =>
        Loaded(_toHit, "to-hit-combat").At(attackerWS, defenderWS);

    /// <summary>What a hit must roll to wound. S and T values clamped to the chart's range.</summary>
    public RollRequirement GetToWoundRequirement(int strength, int toughness) =>
        Loaded(_toWound, "to-wound").At(strength, toughness);

    /// <summary>
    /// The armour save modifier for a given strength: 0 or negative (-1 for S4, -2 for S5 in WAR).
    /// Strength clamped to the chart's range.
    /// </summary>
    public int GetArmourSaveModifier(int strength) => Loaded(_saveModifier, "save-modifier").At(strength);

    /// <summary>
    /// The basic save an armour save modifier gives on its own: 6 for +1, 5 for +2, 4 for +3 in
    /// WAR. Modifier clamped to the chart's range.
    /// </summary>
    public int GetArmourSave(int modifier) => Loaded(_save, "save").At(modifier);

    private static T Loaded<T>(T? table, string label) where T : class =>
        table ?? throw new InvalidOperationException($"{label} not loaded. Call EnsureLoadedAsync first.");

    // ─── Charts from formulas ────────────────────────────────────

    /// <summary>A square chart over the table's print range, rows its first input.</summary>
    private sealed class RollGrid(int from, RollRequirement[][] cells)
    {
        public RollRequirement At(int row, int col)
        {
            int to = from + cells.Length - 1;
            return cells[Math.Clamp(row, from, to) - from][Math.Clamp(col, from, to) - from];
        }
    }

    /// <summary>A one-input chart over the table's print range.</summary>
    private sealed class RollLine(int from, int[] values)
    {
        public int At(int input) => values[Math.Clamp(input, from, from + values.Length - 1) - from];
    }

    private RollGrid Grid(RollTableData? table, string key, string rowInput, string colInput, bool allowCompound)
    {
        var t = table ?? throw Missing($"rolls.{key}");
        var (from, to) = PrintRange(t, key);
        string[] inputs = [rowInput, colInput];

        var cells = new RollRequirement[to - from + 1][];
        for (int row = from; row <= to; row++)
        {
            cells[row - from] = new RollRequirement[to - from + 1];
            for (int col = from; col <= to; col++)
            {
                var at = new Dictionary<string, int> { [rowInput] = row, [colInput] = col };
                int score = Clamp(t, Score(t, key, inputs, at));
                var requirement = Requirement(t, key, score, $"{rowInput} {row}, {colInput} {col}");

                if (!allowCompound && requirement.NeedsSecondRoll)
                    throw Bad($"rolls.{key} at {rowInput} {row}, {colInput} {col} is {requirement}, " +
                              "but the engine does not support a confirming second roll there");

                cells[row - from][col - from] = requirement;
            }
        }
        return new RollGrid(from, cells);
    }

    private RollLine Line(RollTableData? table, string key, string input)
    {
        var t = table ?? throw Missing($"rolls.{key}");
        var (from, to) = PrintRange(t, key);
        var values = new int[to - from + 1];
        for (int v = from; v <= to; v++)
            values[v - from] = Clamp(t, Score(t, key, [input], new Dictionary<string, int> { [input] = v }));
        return new RollLine(from, values);
    }

    private (int From, int To) PrintRange(RollTableData t, string key)
    {
        if (t.Print is not [var from, var to] || from > to)
            throw Bad($"rolls.{key}.print must be [from, to]");
        return (from, to);
    }

    /// <summary>
    /// A table's score for its inputs: the first step whose <c>when</c> is 0 or more, for
    /// to-hit-combat; the formula's value otherwise.
    /// </summary>
    private int Score(RollTableData t, string key, string[] inputs, Dictionary<string, int> at)
    {
        if (t.Steps is { Count: > 0 } steps)
        {
            foreach (var step in steps)
            {
                if (step.When is null || Value(step.When, key, inputs, at) >= 0)
                    return step.Score;
            }
            throw Bad($"rolls.{key}: no step holds, and the last should have no when");
        }

        var formula = t.Formula ?? throw Bad($"rolls.{key} has neither formula nor steps");
        return Value(formula, key, inputs, at);
    }

    /// <summary><c>base</c>, 0 if absent, plus each coefficient times its input.</summary>
    private int Value(Dictionary<string, int> formula, string key, string[] inputs, Dictionary<string, int> at)
    {
        int value = 0;
        foreach (var (name, coefficient) in formula)
        {
            if (name == "base")
                value += coefficient;
            else if (at.TryGetValue(name, out var input))
                value += coefficient * input;
            else
                throw Bad($"rolls.{key} names '{name}', which is not one of its inputs ({string.Join(", ", inputs)})");
        }
        return value;
    }

    private static int Clamp(RollTableData t, int score)
    {
        if (t.AtLeast is { } least) score = Math.Max(score, least);
        if (t.AtMost is { } most) score = Math.Min(score, most);
        return score;
    }

    /// <summary>
    /// A score as it is rolled: 2 to 6 plainly; above 6 a 6 and then the score less 5, up to
    /// <c>second-roll.to</c>, past which it counts as that or cannot succeed — or a plain 6
    /// without a <c>second-roll</c>; below 2 a 2, as a natural 1 always fails.
    /// </summary>
    private RollRequirement Requirement(RollTableData t, string key, int score, string where)
    {
        if (score is >= 2 and <= 6)
            return RollRequirement.Plain(score);

        if (score > 6)
        {
            if (t.SecondRoll is not { } second)
                return RollRequirement.Plain(6);
            if (score <= second.To)
                return RollRequirement.Compound(score - Carry);
            return second.Beyond switch
            {
                "as-last" => RollRequirement.Compound(second.To - Carry),
                "impossible" => RollRequirement.Impossible,
                _ => throw Bad($"rolls.{key}.second-roll.beyond is '{second.Beyond}', not as-last or impossible"),
            };
        }

        // A re-roll ladder would need a requirement RollRequirement cannot express.
        if (t.ReRoll is not null)
            throw Bad($"rolls.{key} at {where} scores {score}, a re-roll, which the engine does not support");
        return RollRequirement.Plain(2);
    }

    private InvalidOperationException Missing(string what) =>
        new($"core-rules.json for '{_system.CurrentSystem}' has no {what}.");

    private InvalidOperationException Bad(string what) =>
        new($"core-rules.json for '{_system.CurrentSystem}': {what}.");

    // ─── Text ────────────────────────────────────────────────────

    /// <summary>
    /// A list of text blocks as plain text, one block a line: a string as itself; runs joined;
    /// a head or note as its text; a list or whole-model list one item a line after "- "; a
    /// chart one row a line, its cells joined " | "; a diagram left out.
    /// </summary>
    public static string FlattenText(IEnumerable<JsonElement>? blocks)
    {
        if (blocks is null) return "";
        var lines = new List<string>();
        foreach (var block in blocks)
        {
            if (FlattenBlock(block) is { } text)
                lines.Add(text);
        }
        return string.Join("\n", lines);
    }

    private static string? FlattenBlock(JsonElement block)
    {
        switch (block.ValueKind)
        {
            case JsonValueKind.String:
                return block.GetString();
            case JsonValueKind.Array:
                return Runs(block);
            case JsonValueKind.Object:
                if (block.TryGetProperty("head", out var head)) return head.GetString();
                if (block.TryGetProperty("note", out var note)) return note.GetString();
                if (block.TryGetProperty("list", out var list)) return ListItems(list);
                if (block.TryGetProperty("whole-model", out var whole)) return ListItems(whole);
                if (block.TryGetProperty("chart", out var chart))
                    return string.Join("\n", chart.EnumerateArray()
                        .Select(row => string.Join(" | ", row.EnumerateArray().Select(c => c.GetString()))));
                return null;
            default:
                return null;
        }
    }

    private static string ListItems(JsonElement items) =>
        string.Join("\n", items.EnumerateArray().Select(item => "- " + FlattenBlock(item)));

    /// <summary>A paragraph of runs: strings, <c>{"emph": s}</c> and <c>{"strong": s}</c>, joined.</summary>
    private static string Runs(JsonElement runs)
    {
        var text = new StringBuilder();
        foreach (var run in runs.EnumerateArray())
        {
            if (run.ValueKind == JsonValueKind.String)
                text.Append(run.GetString());
            else if (run.ValueKind == JsonValueKind.Object)
                foreach (var part in run.EnumerateObject())
                    text.Append(part.Value.GetString());
        }
        return text.ToString();
    }

    // ─── Names and costs, as tools/war-data/war_layout/builder.py writes them ──

    /// <summary>Words a name keeps in lower case unless it opens on one.</summary>
    private static readonly HashSet<string> SmallWords =
        ["of", "the", "and", "on", "in", "to", "with", "from", "by", "over", "a", "an", "von", "van", "da", "de"];

    [GeneratedRegex(@"^X{0,3}(?:IX|IV|V?I{0,3})$")]
    private static partial Regex RomanNumeral();

    [GeneratedRegex(@"(\s+|/)")]
    private static partial Regex WordBreak();

    [GeneratedRegex(@"^[^\w']+|[^\w']+$")]
    private static partial Regex OuterPunctuation();

    [GeneratedRegex(@"(^[^\w]*|-)([^\W\d_])")]
    private static partial Regex WordStart();

    /// <summary>A printed name as the builder spells it: one in capitals by <see cref="TitleCase"/>, any other as printed.</summary>
    public static string ItemName(string name) => InCapitals(name) ? TitleCase(name) : name;

    /// <summary>Has an upper-case letter and no lower-case one.</summary>
    public static bool InCapitals(string name) => name.Any(char.IsUpper) && !name.Any(char.IsLower);

    /// <summary>
    /// A name in capitals by rule: each word capitalised, after a hyphen too, the small words
    /// lower bar the first, and a Roman numeral left as it is.
    /// </summary>
    public static string TitleCase(string name)
    {
        var parts = WordBreak().Split(name);
        for (int i = 0; i < parts.Length; i += 2)
        {
            var word = parts[i];
            if (word.Length == 0 || IsRoman(word))
                continue;

            // A small word is known past any punctuation round it, bar an apostrophe.
            if (i > 0 && SmallWords.Contains(OuterPunctuation().Replace(word, "").ToLowerInvariant()))
            {
                parts[i] = word.ToLowerInvariant();
                continue;
            }

            parts[i] = WordStart().Replace(word.ToLowerInvariant(),
                m => m.Groups[1].Value + m.Groups[2].Value.ToUpperInvariant());
        }
        return string.Concat(parts);
    }

    private static bool IsRoman(string word)
    {
        var letters = new string(word.Where(char.IsAsciiLetter).ToArray());
        return letters.Length > 0 && RomanNumeral().IsMatch(letters);
    }

    /// <summary>
    /// A cost as the builder's string: 45 as "45", none as "0", tiers joined with "/"
    /// ("5/35/55"), and who-and-price pairs one a line.
    /// </summary>
    public static string CostText(JsonElement cost) => cost.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null => "0",
        JsonValueKind.Number => cost.TryGetInt64(out var whole)
            ? whole.ToString(CultureInfo.InvariantCulture)
            : cost.GetDouble().ToString(CultureInfo.InvariantCulture),
        JsonValueKind.Array when cost.EnumerateArray().All(c => c.ValueKind == JsonValueKind.Number) =>
            string.Join("/", cost.EnumerateArray().Select(CostText)),
        JsonValueKind.Array => string.Join("\n", cost.EnumerateArray()
            .Select(pair => string.Join(" ", pair.EnumerateArray().Select(PlainText)))),
        _ => cost.ToString(),
    };

    private static string PlainText(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : CostText(value);
}
