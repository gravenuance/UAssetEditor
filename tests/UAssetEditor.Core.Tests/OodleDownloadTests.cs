using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using UAssetEditor.Core.AssetSources.PakWorker;

namespace UAssetEditor.Core.Tests;

/// <summary>The download against a fake server: no test here reaches the network or a real Oodle library.</summary>
public sealed class OodleDownloadTests : IDisposable
{
    private readonly FakeOodleDownload _fake = new();

    public void Dispose() => _fake.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private Task<OodleLookup> GetAsync() => _fake.Download.GetAsync(Token);

    [Fact]
    public async Task Get_TheFirstTime_DownloadsTheLibraryAndLeavesNothingElseBehind()
    {
        var lookup = await GetAsync();

        Assert.Equal(new OodleLookup(_fake.LibraryPath), lookup);
        Assert.Equal(FakeOodleDownload.Library, await File.ReadAllBytesAsync(_fake.LibraryPath, Token));
        Assert.Equal([_fake.LibraryPath], Directory.GetFiles(_fake.ToolsFolder, "*", SearchOption.AllDirectories));
        Assert.Equal([FakeOodleDownload.Release.Url], _fake.Server.Requests);
    }

    [Fact]
    public async Task Get_WhenTheLibraryIsAlreadyThere_DoesNotAskTheServer()
    {
        await GetAsync();

        var lookup = await _fake.Create(FakeOodleDownload.Release).GetAsync(Token);

        Assert.Equal(_fake.LibraryPath, lookup.Path);
        Assert.Single(_fake.Server.Requests);
    }

    [Fact]
    public async Task Get_WhenTheFileOnDiskWasChanged_ReplacesIt()
    {
        await GetAsync();
        await File.WriteAllBytesAsync(_fake.LibraryPath, "abd"u8.ToArray(), Token);

        var lookup = await GetAsync();

        Assert.Equal(_fake.LibraryPath, lookup.Path);
        Assert.Equal(FakeOodleDownload.Library, await File.ReadAllBytesAsync(_fake.LibraryPath, Token));
    }

    [Theory]
    [InlineData("abd")] // right size, wrong content
    [InlineData("ab")]
    [InlineData("abcd")]
    public async Task Get_WhenTheServerSendsAnotherFile_RefusesItWithoutKeepingOrRetrying(string body)
    {
        _fake.Server.Answer = _ => FakeOodleDownload.Ok(Encoding.ASCII.GetBytes(body));

        var lookup = await GetAsync();

        Assert.Equal(new OodleLookup(null, DownloadFailure: "the downloaded file failed its checksum"), lookup);
        Assert.False(Directory.Exists(_fake.ToolsFolder));
        Assert.Single(_fake.Server.Requests);
    }

    [Fact]
    public async Task Get_WhenOffline_TriesThreeTimesAndSaysSo()
    {
        _fake.Server.Answer = _ => throw new HttpRequestException("no such host");

        var lookup = await GetAsync();

        Assert.Equal(new OodleLookup(null, DownloadFailure: "no connection to the download server"), lookup);
        Assert.Equal(3, _fake.Server.Requests.Count);
    }

    [Fact]
    public async Task Get_WhenTheServerNeverAnswers_ReportsATimeoutAndNotACancellation()
    {
        _fake.Server.Answer = _ => throw new TaskCanceledException(); // what a timed-out attempt looks like, with the caller's token untouched

        var lookup = await GetAsync();

        Assert.Equal(new OodleLookup(null, DownloadFailure: "the download timed out"), lookup);
        Assert.Equal(3, _fake.Server.Requests.Count);
    }

    [Fact]
    public async Task Get_WhenTheConnectionDropsMidBody_TriesAgain()
    {
        _fake.Server.Answer = attempt => attempt == 1
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new BrokenStream()) }
            : FakeOodleDownload.Ok(FakeOodleDownload.Library);

        Assert.Equal(_fake.LibraryPath, (await GetAsync()).Path);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, 3, "the server answered 503")]
    [InlineData(HttpStatusCode.NotFound, 1, "the server answered 404")]
    [InlineData(HttpStatusCode.TooManyRequests, 1, "the server answered 429")]
    [InlineData(HttpStatusCode.Redirect, 1, "the server answered 302")]
    public async Task Get_WhenTheServerRefuses_RetriesOnlyItsOwnFailures(HttpStatusCode status, int requests, string reason)
    {
        _fake.Server.Answer = _ => new HttpResponseMessage(status);

        var lookup = await GetAsync();

        Assert.Equal(reason, lookup.DownloadFailure);
        Assert.Equal(requests, _fake.Server.Requests.Count);
    }

    [Fact]
    public async Task Get_AfterAFailure_AsksTheServerAgainOnlyAfterAMinute()
    {
        _fake.Server.Answer = _ => new HttpResponseMessage(HttpStatusCode.NotFound);
        await GetAsync();
        _fake.Server.Answer = _ => FakeOodleDownload.Ok(FakeOodleDownload.Library);

        _fake.Time.Advance(TimeSpan.FromSeconds(59));
        Assert.Equal("the server answered 404", (await GetAsync()).DownloadFailure);
        Assert.Single(_fake.Server.Requests);

        _fake.Time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(_fake.LibraryPath, (await GetAsync()).Path);
    }

    [Fact]
    public async Task Get_WhenCancelled_ThrowsAndTheNextCallStartsAfresh()
    {
        using var cancel = new CancellationTokenSource();
        _fake.Server.Answer = _ =>
        {
            cancel.Cancel();
            throw new OperationCanceledException(cancel.Token);
        };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _fake.Download.GetAsync(cancel.Token));

        _fake.Server.Answer = _ => FakeOodleDownload.Ok(FakeOodleDownload.Library);
        Assert.Equal(_fake.LibraryPath, (await GetAsync()).Path);
    }

    [Fact]
    public async Task Get_ForSeveralCallersAtOnce_DownloadsOnce()
    {
        var lookups = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(GetAsync, Token)));

        Assert.All(lookups, lookup => Assert.Equal(_fake.LibraryPath, lookup.Path));
        Assert.Single(_fake.Server.Requests);
    }

    [Fact]
    public async Task Get_WhenTheCacheFolderCannotBeWritten_SaysSo()
    {
        await File.WriteAllBytesAsync(_fake.ToolsFolder, [], Token); // a file where the folder should be
        try
        {
            Assert.Equal("the cache folder could not be read or written", (await GetAsync()).DownloadFailure);
        }
        finally
        {
            File.Delete(_fake.ToolsFolder);
        }
    }

    [Fact]
    public async Task Get_OnAPlatformWithNoKnownLibrary_FindsNothingWithoutAsking()
    {
        Assert.Equal(OodleLibrary.NotFound, await _fake.Create(null).GetAsync(Token));
        Assert.Empty(_fake.Server.Requests);
    }

    [Fact]
    public void Release_NamesTheLibraryEachPlatformsWorkerCanLoad()
    {
        Assert.Equal("oo2core_9_win64.dll", OodleRelease.For(OSPlatform.Windows, Architecture.X64)?.FileName);
        Assert.Equal("liboo2corelinux64.so.9", OodleRelease.For(OSPlatform.Linux, Architecture.X64)?.FileName);
        Assert.Null(OodleRelease.For(OSPlatform.Linux, Architecture.Arm64));
        Assert.Null(OodleRelease.For(OSPlatform.OSX, Architecture.X64));
    }

    private sealed class BrokenStream : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            throw new IOException("connection reset");
    }
}
