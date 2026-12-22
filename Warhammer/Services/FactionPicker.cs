using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Models.Json;

namespace Warhammer.Services;

/// <summary>What came of loading a picked faction.</summary>
public abstract record FactionLoad;

/// <summary>The faction loaded and is still the one wanted.</summary>
public sealed record FactionLoaded : FactionLoad
{
    public required IReadOnlyList<Unit> Units { get; init; }

    public required FactionExtrasData Extras { get; init; }
}

/// <summary>The faction could not be loaded.</summary>
public sealed record FactionLoadFailed : FactionLoad
{
    /// <summary>The faction and what went wrong, without a closing full stop.</summary>
    public required string Reason { get; init; }
}

/// <summary>A later pick or a cancel took over while the faction loaded, so its outcome no longer matters.</summary>
public sealed record FactionLoadSuperseded : FactionLoad;

/// <summary>
/// Loads the faction chosen in one faction picker. Only the latest pick counts: an earlier one that
/// finishes or fails afterwards comes back as <see cref="FactionLoadSuperseded"/>. Each picker on a
/// page needs its own instance.
/// </summary>
public class FactionPicker
{
    private readonly IGameDataRepository _repo;
    private int _latestPick;
    private bool _closed;

    public FactionPicker(IGameDataRepository repo)
    {
        _repo = repo;
    }

    /// <summary>The faction being loaded; null when none is.</summary>
    public FactionKey? Loading { get; private set; }

    /// <summary>Loads a faction's units and extras, taking over from any load still under way.</summary>
    /// <param name="faction">The faction picked.</param>
    /// <returns>The faction's data, why it could not be loaded, or that a later pick took over.</returns>
    public async Task<FactionLoad> LoadAsync(FactionKey faction)
    {
        if (_closed)
        {
            return new FactionLoadSuperseded();
        }

        int pick = ++_latestPick;
        Loading = faction;

        FactionLoad load;
        try
        {
            IReadOnlyList<Unit> units = await _repo.GetUnitsAsync(faction);
            FactionExtrasData extras = await _repo.GetFactionExtrasAsync(faction);
            load = new FactionLoaded { Units = units, Extras = extras };
        }
        catch (Exception ex)
        {
            load = new FactionLoadFailed { Reason = DescribeFailure(faction, ex) };
        }

        if (pick != _latestPick)
        {
            return new FactionLoadSuperseded();
        }

        Loading = null;
        return load;
    }

    /// <summary>Drops a load still under way: whoever awaits it gets <see cref="FactionLoadSuperseded"/>.</summary>
    public void Cancel()
    {
        _latestPick++;
        Loading = null;
    }

    /// <summary>
    /// Drops the load under way and every later one. For a page being left: a handler of its that is
    /// still running may only now be about to load.
    /// </summary>
    public void Close()
    {
        Cancel();
        _closed = true;
    }

    /// <summary>Why a faction's data could not be loaded, in words for the player.</summary>
    /// <param name="faction">The faction that failed.</param>
    /// <param name="exception">What the load threw; a timed-out download throws a cancellation.</param>
    /// <returns>One line, without a closing full stop.</returns>
    public static string DescribeFailure(FactionKey faction, Exception exception)
    {
        string reason = exception is OperationCanceledException ? "the download timed out" : exception.Message.TrimEnd('.');
        return $"{faction.ToDisplayName()} could not be loaded: {reason}";
    }
}
