using System.Text.Json;
using System.Text.Json.Serialization;
using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;

namespace Warhammer.Services;

public sealed record CollectionImportResult(
    Collection? Collection,
    List<string> Warnings,
    List<string> Errors)
{
    public bool Success => Collection is not null && Errors.Count == 0;
}

/// <summary>
/// The army data a collection is read against could not be fetched, so nothing is known about the
/// collection itself: it is neither readable nor unreadable, and must not be treated as either.
/// </summary>
public sealed class CollectionDataUnavailableException : Exception
{
    public CollectionDataUnavailableException(Exception inner)
        : base($"The army data could not be loaded: {inner.Message}", inner)
    {
    }
}

/// <summary>
/// Collection ↔ JSON. Each entry's unit goes through <see cref="ArmyListSerializer"/>'s own unit
/// mapping, so a unit reads back from a collection exactly as it does from a list.
/// </summary>
public class CollectionSerializer
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly IGameDataRepository _repo;
    private readonly GameSystemService _system;
    private readonly ArmyListSerializer _listSerializer;

    public CollectionSerializer(
        IGameDataRepository repo,
        GameSystemService system,
        ArmyListSerializer listSerializer)
    {
        _repo = repo;
        _system = system;
        _listSerializer = listSerializer;
    }

    /// <summary>Writes the collection as indented JSON.</summary>
    /// <param name="collection">The collection to write.</param>
    /// <returns>The JSON text.</returns>
    public string Serialize(Collection collection)
    {
        CollectionDto collectionDto = ToDto(collection);
        return JsonSerializer.Serialize(collectionDto, JsonOptions);
    }

    /// <summary>Maps the collection to its wire form.</summary>
    /// <param name="collection">The collection to map.</param>
    /// <returns>The DTO, entries in collection order.</returns>
    public CollectionDto ToDto(Collection collection)
    {
        return new CollectionDto
        {
            Schema = CollectionDto.CurrentSchema,
            System = collection.System,
            Name = collection.Name,
            Entries = collection.Entries.Select(EntryToDto).ToList(),
        };
    }

    /// <summary>
    /// Reads a collection back against the current system's data. An entry whose faction or unit
    /// the system no longer has is skipped with a warning rather than failing the whole file.
    /// </summary>
    /// <param name="json">The saved JSON.</param>
    /// <returns>The collection with any warnings, or errors when the file cannot be read at all.</returns>
    public async Task<CollectionImportResult> DeserializeAsync(string json)
    {
        // A collection arrives from other people's files as well as our own save, so anything
        // the file does that the mapping did not foresee is an unreadable file, never a crash.
        // Army data that cannot be fetched says nothing about the file, so that passes through.
        try
        {
            return await ReadAsync(json);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not CollectionDataUnavailableException)
        {
            return new CollectionImportResult(null, [], [$"The collection could not be read: {ex.Message}"]);
        }
    }

    private async Task<CollectionImportResult> ReadAsync(string json)
    {
        List<string> warnings = new();

        CollectionFileDto? collectionDto;
        try
        {
            collectionDto = JsonSerializer.Deserialize<CollectionFileDto>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            return new CollectionImportResult(null, warnings, [$"Invalid JSON: {ex.Message}"]);
        }

        if (collectionDto is null)
        {
            return new CollectionImportResult(null, warnings, ["Empty or null payload."]);
        }

        // Another kind of file, an army list above all, would read as a collection with no entries.
        if (!collectionDto.Schema.StartsWith(CollectionDto.SchemaFamily, StringComparison.Ordinal))
        {
            return new CollectionImportResult(null, warnings, [$"This is not a collection file (its schema is '{collectionDto.Schema}')."]);
        }

        if (collectionDto.Schema != CollectionDto.CurrentSchema)
        {
            warnings.Add($"Schema '{collectionDto.Schema}' does not match current '{CollectionDto.CurrentSchema}' — attempting anyway.");
        }

        // Option picks are indices into one system's data, so a collection from another system
        // would load with the wrong choices rather than none. Refuse it outright.
        if (!string.Equals(collectionDto.System, _system.CurrentSystem, StringComparison.OrdinalIgnoreCase))
        {
            return new CollectionImportResult(null, warnings,
                [$"Collection was saved for system '{collectionDto.System}' but the current system is '{_system.CurrentSystem}'."]);
        }

        await FetchDataAsync(() => _repo.EnsureLoadedAsync());

        Collection collection = new()
        {
            Name = string.IsNullOrWhiteSpace(collectionDto.Name) ? CollectionDto.DefaultName : collectionDto.Name,
            System = _system.CurrentSystem,
        };
        Dictionary<FactionKey, ArmyListSerializer.FactionImportContext> contextsByFaction = new();
        HashSet<Guid> idsSeen = new();

        foreach (JsonElement entryJson in collectionDto.Entries ?? [])
        {
            CollectionEntryDto? entryDto;
            try
            {
                entryDto = entryJson.Deserialize<CollectionEntryDto>(JsonOptions);
            }
            catch (JsonException ex)
            {
                warnings.Add($"An entry could not be read and was skipped ({ex.Message}).");
                continue;
            }

            if (entryDto?.Unit is null)
            {
                warnings.Add("An entry with no unit was skipped.");
                continue;
            }

            if (!FactionKeyExtensions.TryFromJsonKey(entryDto.Faction ?? "", out FactionKey faction)
                || !_repo.AllFactions.Contains(faction))
            {
                warnings.Add($"Faction '{entryDto.Faction}' is not in the current system — '{entryDto.Unit.UnitName}' skipped.");
                continue;
            }

            if (!contextsByFaction.TryGetValue(faction, out ArmyListSerializer.FactionImportContext? context))
            {
                context = await FetchDataAsync(() => _listSerializer.LoadFactionContextAsync(faction));
                contextsByFaction[faction] = context;
            }

            // One entry the mapping cannot read costs that entry, not the whole collection.
            CollectionEntry? entry;
            try
            {
                entry = ReadEntry(entryDto, faction, context, idsSeen, warnings);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                warnings.Add($"'{entryDto.Unit.UnitName}' could not be read and was skipped ({ex.Message}).");
                continue;
            }

            if (entry is not null)
            {
                idsSeen.Add(entry.Id);
                collection.Entries.Add(entry);
            }
        }

        return new CollectionImportResult(collection, warnings, []);
    }

    /// <summary>
    /// A separate copy of an entry, with a new id: the same setup, pins, note and Battle Standard
    /// flag. Goes through the unit's saved form, so the copy carries exactly what a save would and
    /// shares no state.
    /// </summary>
    /// <param name="entry">The entry to copy.</param>
    /// <returns>The copy, or null when the entry's unit no longer resolves.</returns>
    public async Task<CollectionEntry?> CopyEntryAsync(CollectionEntry entry)
    {
        ArmyListSerializer.FactionImportContext context = await _listSerializer.LoadFactionContextAsync(entry.Faction);
        CollectionEntryDto entryDto = EntryToDto(entry) with { Id = Guid.NewGuid() };
        List<string> warnings = new();
        UnitConfiguration? configuration = ArmyListSerializer.UnitFromDto(context, entryDto.Unit, warnings);
        if (configuration is null)
        {
            return null;
        }

        return EntryFromDto(entryDto, entry.Faction, configuration, warnings);
    }

    private static CollectionEntry? ReadEntry(
        CollectionEntryDto entryDto,
        FactionKey faction,
        ArmyListSerializer.FactionImportContext context,
        HashSet<Guid> idsSeen,
        List<string> warnings)
    {
        UnitConfiguration? configuration = ArmyListSerializer.UnitFromDto(context, entryDto.Unit, warnings);
        if (configuration is null)
        {
            return null;
        }

        // Two entries with one id (an entry pasted twice by hand) cannot be told apart, so a
        // repeat is read as having none and gets a new one.
        CollectionEntryDto entryDtoWithFreshId = idsSeen.Contains(entryDto.Id) ? entryDto with { Id = Guid.Empty } : entryDto;
        return EntryFromDto(entryDtoWithFreshId, faction, configuration, warnings);
    }

    /// <summary>Runs a fetch of army data, reporting any failure as <see cref="CollectionDataUnavailableException"/>.</summary>
    private static async Task<T> FetchDataAsync<T>(Func<Task<T>> fetch)
    {
        try
        {
            return await fetch();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new CollectionDataUnavailableException(ex);
        }
    }

    private static async Task FetchDataAsync(Func<Task> fetch)
    {
        await FetchDataAsync(async () =>
        {
            await fetch();
            return true;
        });
    }

    private static CollectionEntryDto EntryToDto(CollectionEntry entry)
    {
        return new CollectionEntryDto
        {
            Id = entry.Id,
            Faction = entry.Faction.ToJsonKey(),
            Unit = ArmyListSerializer.UnitToDto(entry.Configuration),
            OptionsFingerprint = OptionFingerprint.Of(entry.Configuration.ResolvedUnit.Options),
            Pins = new CollectionPinsDto
            {
                Options = entry.Pins.OptionIndices.Order().ToList(),
                Champion = entry.Pins.Champion,
                Musician = entry.Pins.Musician,
                StandardBearer = entry.Pins.StandardBearer,
                CommandUpgrades = entry.Pins.CommandUpgrades,
            },
            Note = string.IsNullOrWhiteSpace(entry.Note) ? null : entry.Note,
        };
    }

    private static CollectionEntry EntryFromDto(
        CollectionEntryDto entryDto,
        FactionKey faction,
        UnitConfiguration configuration,
        List<string> warnings)
    {
        CollectionEntry entry = new()
        {
            // A file written by hand may carry no id; every entry needs one to be told apart.
            Id = entryDto.Id == Guid.Empty ? Guid.NewGuid() : entryDto.Id,
            Faction = faction,
            Configuration = configuration,
            Note = entryDto.Note ?? "",
        };

        IReadOnlyList<UnitOption> options = configuration.ResolvedUnit.Options;

        // Picks and pins are positions in the option list; if the data has moved them since the
        // save, they may now name other choices. Kept as they are, with a warning to check.
        bool optionsChanged = entryDto.OptionsFingerprint is not null
            && entryDto.OptionsFingerprint != OptionFingerprint.Of(options);
        if (optionsChanged)
        {
            warnings.Add($"'{configuration.DisplayName}': its options have changed in the army data since this collection was saved. Check its choices and pins.");
        }

        CollectionPinsDto pinsDto = entryDto.Pins ?? new CollectionPinsDto();
        foreach (int optionIndex in pinsDto.Options ?? [])
        {
            bool pinnable = optionIndex >= 0
                && optionIndex < options.Count
                && OptionLayout.IsPinnable(options[optionIndex]);
            if (!pinnable)
            {
                warnings.Add($"'{configuration.DisplayName}': a pin that no longer matches one of its options was dropped.");
                continue;
            }

            entry.Pins.OptionIndices.Add(optionIndex);
        }

        entry.Pins.Champion = pinsDto.Champion;
        entry.Pins.Musician = pinsDto.Musician;
        entry.Pins.StandardBearer = pinsDto.StandardBearer;
        entry.Pins.CommandUpgrades = pinsDto.CommandUpgrades;
        return entry;
    }
}
