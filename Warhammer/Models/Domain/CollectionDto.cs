using System.Text.Json;

namespace Warhammer.Models.Domain;

/// <summary>
/// Wire format for collection export, import and autosave. Each entry's setup is written in the
/// army list's own unit form, so the two files read units the same way.
/// </summary>
public sealed record CollectionDto
{
    /// <summary>What every version of the collection schema starts with.</summary>
    public const string SchemaFamily = "wap-collection/";

    public const string CurrentSchema = SchemaFamily + "v1";

    public const string DefaultName = "My collection";

    public string Schema { get; init; } = CurrentSchema;
    public string System { get; init; } = "";
    public string Name { get; init; } = DefaultName;
    public List<CollectionEntryDto> Entries { get; init; } = new();
}

/// <summary>
/// <see cref="CollectionDto"/> as it is read: the entries stay raw JSON, so each is read on its own
/// and one malformed value costs its entry, not the file. A file without a schema is taken as current.
/// </summary>
public sealed record CollectionFileDto
{
    public string Schema { get; init; } = CollectionDto.CurrentSchema;
    public string? System { get; init; }
    public string? Name { get; init; }
    public List<JsonElement>? Entries { get; init; }
}

public sealed record CollectionEntryDto
{
    public Guid Id { get; init; }
    public string Faction { get; init; } = "";
    public ArmyListUnitDto Unit { get; init; } = new();
    public CollectionPinsDto Pins { get; init; } = new();

    // Additive field: OptionFingerprint.Of the unit's options when saved; null when the file carries none.
    public string? OptionsFingerprint { get; init; }

    // Omitted from the written JSON when empty.
    public string? Note { get; init; }
}

public sealed record CollectionPinsDto
{
    public List<int> Options { get; init; } = new();
    public bool Champion { get; init; }
    public bool Musician { get; init; }
    public bool StandardBearer { get; init; }
    public bool CommandUpgrades { get; init; }
}

/// <summary>Wire format for one shelved collection; the shelf is a JSON array of these.</summary>
public sealed record ShelvedCollectionDto
{
    public Guid Id { get; init; }
    public string Reason { get; init; } = "";
    public DateTimeOffset ShelvedAt { get; init; }
    public string Json { get; init; } = "";
}
