namespace Warhammer.Models.Domain;

/// <summary>How far a collection covers an army list, one line per list unit in list order.</summary>
public sealed record CollectionCheckResult
{
    public required IReadOnlyList<UnitCoverage> Units { get; init; }

    /// <summary>True when every unit in the list can be fielded from the collection.</summary>
    public bool IsBuildable => Units.All(unit => unit.IsCovered);
}

/// <summary>What one list unit received from the collection, and why it falls short if it does.</summary>
public sealed record UnitCoverage
{
    public required UnitConfiguration ListUnit { get; init; }

    public required int ModelsNeeded { get; init; }

    public required int ModelsSupplied { get; init; }

    /// <summary>The collection entries the models came from, in the order they were drawn.</summary>
    public required IReadOnlyList<CoverageDraw> Draws { get; init; }

    /// <summary>Why the unit is not covered, in words a player reads ("needs a musician").</summary>
    public required IReadOnlyList<string> Shortfalls { get; init; }

    public bool IsCovered => ModelsSupplied >= ModelsNeeded && Shortfalls.Count == 0;
}

public sealed record CoverageDraw(CollectionEntry Entry, int Models);
