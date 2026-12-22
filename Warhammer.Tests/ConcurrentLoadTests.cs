using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Services;

namespace Warhammer.Tests;

public class ConcurrentLoadTests
{
    /// <summary>
    /// The faction caches must take first loads from several threads at once: test classes run in
    /// parallel and may share a repository.
    /// </summary>
    [Fact]
    public async Task FirstLoads_FromManyThreads_AllGetEveryFaction()
    {
        const int Rounds = 20;
        for (int round = 0; round < Rounds; round++)
        {
            GameDataRepository repo = TestHelpers.CreateRepository();
            List<FactionKey> loads = repo.AllFactions.Concat(repo.AllFactions).ToList();

            await Parallel.ForEachAsync(loads, async (faction, _) =>
            {
                await repo.GetUnitsAsync(faction);
                await repo.GetFactionExtrasAsync(faction);
            });

            foreach (FactionKey faction in repo.AllFactions)
            {
                IReadOnlyList<Unit> units = await repo.GetUnitsAsync(faction);
                Assert.NotEmpty(units);
                Assert.Same(units, await repo.GetUnitsAsync(faction));
            }
        }
    }
}
