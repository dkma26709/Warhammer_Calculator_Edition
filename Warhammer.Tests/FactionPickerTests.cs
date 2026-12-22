using Warhammer.Models.Domain;
using Warhammer.Models.Enums;
using Warhammer.Services;

namespace Warhammer.Tests;

public class FactionPickerTests
{
    private readonly HeldHttpHandler _handler = new(Path.Combine(TestHelpers.FindProjectRoot(), "wwwroot"));
    private readonly GameDataRepository _repo;
    private readonly FactionPicker _picker;

    public FactionPickerTests()
    {
        HttpClient http = new(_handler) { BaseAddress = new Uri("http://localhost/") };
        GameSystemService system = new();
        system.Initialize(GameSystems.War);
        _repo = new GameDataRepository(new CoreRulesService(http, system), new FactionDataService(http, system), system);
        _picker = new FactionPicker(_repo);
    }

    [Fact]
    public async Task Load_FactionDownloads_ReturnsItsUnitsAndExtras()
    {
        FactionLoad load = await _picker.LoadAsync(FactionKey.Dwarfs);

        FactionLoaded loaded = Assert.IsType<FactionLoaded>(load);
        Assert.Contains(loaded.Units, unit => unit.Name == "Warriors");
        Assert.NotEmpty(loaded.Extras.MagicItems);
        Assert.Null(_picker.Loading);
    }

    [Fact]
    public async Task Load_WhileDownloading_SaysWhichFactionIsLoading()
    {
        TaskCompletionSource dwarfs = _handler.Hold("dwarfs.json");

        Task<FactionLoad> load = _picker.LoadAsync(FactionKey.Dwarfs);

        Assert.Equal(FactionKey.Dwarfs, _picker.Loading);
        dwarfs.SetResult();
        await load;
        Assert.Null(_picker.Loading);
    }

    [Theory]
    [InlineData("dwarfs.json")]
    [InlineData("dwarfs-extras.json")]
    public async Task Load_DownloadFails_NamesTheFactionAndCanBeRetried(string file)
    {
        TaskCompletionSource download = _handler.Hold(file);
        download.SetException(new HttpRequestException("no connection"));

        FactionLoad first = await _picker.LoadAsync(FactionKey.Dwarfs);
        _handler.Release(file);
        FactionLoad second = await _picker.LoadAsync(FactionKey.Dwarfs);

        Assert.Equal("Dwarfs could not be loaded: no connection", Assert.IsType<FactionLoadFailed>(first).Reason);
        Assert.IsType<FactionLoaded>(second);
        Assert.Null(_picker.Loading);
    }

    [Fact]
    public async Task Load_DownloadTimesOut_IsAFailure()
    {
        TaskCompletionSource download = _handler.Hold("dwarfs.json");
        download.SetException(new TaskCanceledException("HttpClient.Timeout"));

        FactionLoad load = await _picker.LoadAsync(FactionKey.Dwarfs);

        Assert.Equal("Dwarfs could not be loaded: the download timed out", Assert.IsType<FactionLoadFailed>(load).Reason);
        Assert.Null(_picker.Loading);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Load_AnotherPickedMeanwhile_OnlyTheLaterCounts(bool earlierFails)
    {
        TaskCompletionSource dwarfs = _handler.Hold("dwarfs.json");
        Task<FactionLoad> earlier = _picker.LoadAsync(FactionKey.Dwarfs);
        TaskCompletionSource beastmen = _handler.Hold("beastmen.json");
        Task<FactionLoad> later = _picker.LoadAsync(FactionKey.Beastmen);

        Finish(dwarfs, earlierFails);
        FactionLoad earlierLoad = await earlier;

        Assert.IsType<FactionLoadSuperseded>(earlierLoad);
        Assert.Equal(FactionKey.Beastmen, _picker.Loading);
        beastmen.SetResult();
        Assert.IsType<FactionLoaded>(await later);
    }

    /// <summary>Dwarfs, Beastmen, Dwarfs again: the first Dwarfs download failing must not end the second.</summary>
    [Fact]
    public async Task Load_SameFactionPickedAgain_FirstFailureDoesNotEndTheSecond()
    {
        TaskCompletionSource firstDownload = _handler.Hold("dwarfs.json");
        Task<FactionLoad> first = _picker.LoadAsync(FactionKey.Dwarfs);
        await _picker.LoadAsync(FactionKey.Beastmen);
        TaskCompletionSource secondDownload = _handler.Hold("dwarfs.json");
        Task<FactionLoad> second = _picker.LoadAsync(FactionKey.Dwarfs);

        firstDownload.SetException(new HttpRequestException("no connection"));
        FactionLoad firstLoad = await first;

        Assert.IsType<FactionLoadSuperseded>(firstLoad);
        Assert.Equal(FactionKey.Dwarfs, _picker.Loading);
        secondDownload.SetResult();
        Assert.IsType<FactionLoaded>(await second);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancel_WhileDownloading_DropsTheLoad(bool downloadFails)
    {
        TaskCompletionSource dwarfs = _handler.Hold("dwarfs.json");
        Task<FactionLoad> load = _picker.LoadAsync(FactionKey.Dwarfs);

        _picker.Cancel();

        Assert.Null(_picker.Loading);
        Finish(dwarfs, downloadFails);
        Assert.IsType<FactionLoadSuperseded>(await load);
    }

    [Fact]
    public async Task Close_LaterLoads_AreDroppedToo()
    {
        _picker.Close();

        FactionLoad load = await _picker.LoadAsync(FactionKey.Dwarfs);

        Assert.IsType<FactionLoadSuperseded>(load);
        Assert.Null(_picker.Loading);
    }

    [Fact]
    public void DescribeFailure_MessageEndsInAFullStop_LeavesItToTheCaller()
    {
        Assert.Equal(
            "Dwarfs could not be loaded: 404 (Not Found)",
            FactionPicker.DescribeFailure(FactionKey.Dwarfs, new HttpRequestException("404 (Not Found).")));
    }

    [Fact]
    public async Task TryReadFaction_SavedList_NamesItsFaction()
    {
        await _repo.EnsureLoadedAsync();
        ArmyListSerializer serializer = CreateSerializer();
        string saved = serializer.Serialize(new ArmyList { Faction = FactionKey.Dwarfs, PointsTarget = 2000 });

        bool found = serializer.TryReadFaction(saved, out FactionKey faction);

        Assert.True(found);
        Assert.Equal(FactionKey.Dwarfs, faction);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("null")]
    [InlineData("""{"faction":"atlantis"}""")]
    [InlineData("""{"faction":null}""")]
    public async Task TryReadFaction_NoFactionToLoad_IsFalse(string json)
    {
        await _repo.EnsureLoadedAsync();

        Assert.False(CreateSerializer().TryReadFaction(json, out _));
    }

    private ArmyListSerializer CreateSerializer()
    {
        GameSystemService system = new();
        system.Initialize(GameSystems.War);
        return new ArmyListSerializer(_repo, system);
    }

    private static void Finish(TaskCompletionSource download, bool fails)
    {
        if (fails)
        {
            download.SetException(new HttpRequestException("no connection"));
            return;
        }

        download.SetResult();
    }

    /// <summary>Serves the real data files, but holds the ones asked for until the test lets them go.</summary>
    private sealed class HeldHttpHandler : DelegatingHandler
    {
        private readonly Dictionary<string, TaskCompletionSource> _held = new();

        public HeldHttpHandler(string wwwroot)
            : base(new FileBasedHttpHandler(wwwroot))
        {
        }

        public TaskCompletionSource Hold(string file)
        {
            TaskCompletionSource download = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _held[file] = download;
            return download;
        }

        public void Release(string file)
        {
            _held.Remove(file);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string file = Path.GetFileName(request.RequestUri!.AbsolutePath);
            if (_held.TryGetValue(file, out TaskCompletionSource? download))
            {
                await download.Task;
            }

            return await base.SendAsync(request, cancellationToken);
        }
    }
}
