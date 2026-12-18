namespace Warhammer.Models.Domain;

/// <summary>How far a collection covers an army list, one line per list unit in list order.</summary>
public sealed record CollectionCheckResult
{
    /// <summary>The validation code of a collection shortfall, so the Builder can remove its earlier ones before adding new.</summary>
    public const string ShortIssueCode = "COLLECTION_SHORT";

    public required IReadOnlyList<UnitCoverage> Units { get; init; }

    /// <summary>True when every unit in the list can be fielded from the collection.</summary>
    public bool IsBuildable => Units.All(unit => unit.IsCovered);

    /// <summary>
    /// One warning per unit the collection cannot field, for the Builder's validation band.
    /// Warnings, not errors: a list you cannot build yet is still a legal list.
    /// </summary>
    /// <returns>The warnings, in list order; empty when the list is buildable.</returns>
    public List<ValidationIssue> ToValidationIssues()
    {
        IEnumerable<UnitCoverage> uncovered = Units.Where(unit => !unit.IsCovered);
        return uncovered
            .Select(unit => new ValidationIssue(
                ValidationSeverity.Warning,
                ShortIssueCode,
                $"Not in the collection: {unit.ListUnit.DisplayName} — {string.Join("; ", unit.ShortfallTexts)}.",
                unit.ListUnit))
            .ToList();
    }
}

/// <summary>What one list unit received from the collection, and why it falls short if it does.</summary>
public sealed record UnitCoverage
{
    public required UnitConfiguration ListUnit { get; init; }

    public required int ModelsNeeded { get; init; }

    public required int ModelsSupplied { get; init; }

    /// <summary>The collection entries the models came from, in the order they were drawn.</summary>
    public required IReadOnlyList<CoverageDraw> Draws { get; init; }

    /// <summary>Why the unit is not covered, as data; empty when it is.</summary>
    public required IReadOnlyList<CollectionShortfall> Shortfalls { get; init; }

    /// <summary>The <see cref="Shortfalls"/> in the words a player reads ("needs a musician").</summary>
    public IReadOnlyList<string> ShortfallTexts => Shortfalls.Select(ShortfallText.Describe).ToList();

    public bool IsCovered => ModelsSupplied >= ModelsNeeded && Shortfalls.Count == 0;
}

public sealed record CoverageDraw(CollectionEntry Entry, int Models);
