using System.IO;
using Microsoft.Extensions.Logging.Abstractions;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;
using UAssetAPI.Unversioned;
using UAssetEditor.App.ViewModels;
using UAssetEditor.Core.AssetSources;
using UAssetEditor.Core.Games;
using UAssetEditor.Core.Search;
using UAssetEditor.Core.Versioning;

namespace UAssetEditor.App.Tests;

public sealed class OpenContentRefreshTests
{
    // Opens "good.uasset" as one export holding Count = 5; any other path fails to open, and listing the paths can fail too.
    private sealed class Source(bool listingFails = false, Action? onOpen = null) : IAssetSource
    {
        public IEnumerable<string> EnumerateAssetPaths() =>
            listingFails ? throw new IOException("the pak is gone") : ["good.uasset", "bad.uasset"];

        public int Opens { get; private set; }

        public UAsset OpenAsset(string assetPath, EngineVersion engineVersion, Usmap? mappings, Game game)
        {
            Opens++;
            onOpen?.Invoke();
            if (assetPath != "good.uasset") throw new InvalidDataException("not a package");
            var asset = new UAsset(engineVersion);
            asset.ClearNameIndexList();
            asset.Exports = [];
            asset.Imports = [];
            asset.Exports.Add(new NormalExport(asset, [])
            {
                ObjectName = new FName(asset, "Export"),
                Data = [new IntPropertyData(new FName(asset, "Count")) { Value = 5 }],
            });
            return asset;
        }

        public void SaveAsset(UAsset asset, string assetPath, bool createBackup, string? backupFolder) { }
    }

    private static AssetWorkspace Workspace(bool listingFails = false) => new(new Source(listingFails), new EngineVersionResolver());

    [Fact]
    public async Task AnOpenedEntryThatCannotBeOpenedAgain_IsNamedInTheNotice_AndTheOthersStillShow()
    {
        OpenedScope[] opened = [new("bad.uasset", 0, null), new("good.uasset", 0, null)];

        var content = await OpenContentRefresh.RunAsync(Workspace(), null, opened, NullLogger.Instance, cancellationToken: TestContext.Current.CancellationToken);

        var row = Assert.Single(content.Results);
        Assert.Equal(("good.uasset", "Count", "5"), (row.AssetPath, row.PropertyPath, row.MatchedText));
        Assert.Equal("bad.uasset could not be shown again: not a package", content.Notice);
    }

    [Fact]
    public async Task SeveralEntriesOfAnAssetThatCannotBeOpened_TryItOnce_AndNameItOnce()
    {
        var source = new Source();
        OpenedScope[] opened = [new("bad.uasset", 0, null), new("bad.uasset", 1, null), new("bad.uasset", 0, "Count")];

        var content = await OpenContentRefresh.RunAsync(new AssetWorkspace(source, new EngineVersionResolver()), null, opened, NullLogger.Instance, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(content.Results);
        Assert.Equal("bad.uasset could not be shown again: not a package", content.Notice);
        Assert.Equal(1, source.Opens);
    }

    [Fact]
    public async Task ASearchThatCannotRunAgain_EmptiesTheGrid_AndSaysWhy()
    {
        var search = new SearchQuery { PropertyNameTerms = ["Count"] };

        var content = await OpenContentRefresh.RunAsync(Workspace(listingFails: true), search, [], NullLogger.Instance, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(content.Results);
        Assert.Equal("The search could not be run again: the pak is gone", content.Notice);
    }

    [Fact]
    public async Task ASearchRunsAgain_WithItsOwnNotice()
    {
        var search = new SearchQuery { PropertyNameTerms = ["Count"] };

        var content = await OpenContentRefresh.RunAsync(Workspace(), search, [new("good.uasset", 0, null)], NullLogger.Instance, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("good.uasset", Assert.Single(content.Results).AssetPath);
        Assert.StartsWith("1 of 2 asset(s) could not be searched", content.Notice, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RefreshingOpenedEntries_ReportsEachAssetAsItIsDone()
    {
        var progress = new Recorder();
        OpenedScope[] opened = [new("bad.uasset", 0, null), new("good.uasset", 0, null), new("good.uasset", 0, "Count")];

        await OpenContentRefresh.RunAsync(Workspace(), null, opened, NullLogger.Instance, progress, TestContext.Current.CancellationToken);

        Assert.Equal([new(1, 2, "bad.uasset"), new SearchProgress(2, 2, "good.uasset")], progress.Reports);
    }

    [Fact]
    public async Task RefreshingASearch_ReportsUpToTheLastAsset()
    {
        var progress = new Recorder();
        var search = new SearchQuery { PropertyNameTerms = ["Count"] };

        await OpenContentRefresh.RunAsync(Workspace(), search, [], NullLogger.Instance, progress, TestContext.Current.CancellationToken);

        Assert.Equal((2, 2), (progress.Reports[^1].Completed, progress.Reports[^1].Total));
    }

    [Fact]
    public async Task CancelingARefreshOfOpenedEntries_StopsBeforeTheNextAsset_AndEmptiesTheGrid()
    {
        using var cancel = new CancellationTokenSource();
        var source = new Source(onOpen: cancel.Cancel);
        OpenedScope[] opened = [new("good.uasset", 0, null), new("bad.uasset", 0, null)];

        var content = await OpenContentRefresh.RunAsync(new AssetWorkspace(source, new EngineVersionResolver()), null, opened, NullLogger.Instance, cancellationToken: cancel.Token);

        Assert.Equal(1, source.Opens);
        Assert.Empty(content.Results);
        Assert.Equal("Refresh canceled; the results are cleared.", content.Notice);
    }

    [Fact]
    public async Task CancelingARefreshOfASearch_EmptiesTheGrid_AndSaysSo()
    {
        var search = new SearchQuery { PropertyNameTerms = ["Count"] };

        var content = await OpenContentRefresh.RunAsync(Workspace(), search, [], NullLogger.Instance, cancellationToken: new CancellationToken(canceled: true));

        Assert.Empty(content.Results);
        Assert.Equal("Refresh canceled; the results are cleared.", content.Notice);
    }

    // Records synchronously; Progress<T> would post to a thread-pool context and race the assertions.
    private sealed class Recorder : IProgress<SearchProgress>
    {
        private readonly Lock _gate = new();
        private readonly List<SearchProgress> _reports = [];

        public IReadOnlyList<SearchProgress> Reports
        {
            get { lock (_gate) return [.. _reports]; }
        }

        public void Report(SearchProgress value)
        {
            lock (_gate) _reports.Add(value);
        }
    }
}
