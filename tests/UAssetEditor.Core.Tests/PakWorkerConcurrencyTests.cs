using System.Text;
using UAssetAPI;
using UAssetEditor.Core.AssetSources.PakWorker;

namespace UAssetEditor.Core.Tests;

/// <summary>Several callers on one worker at once (the MCP server runs tool calls concurrently), and sessions that outlive a worker restart.</summary>
[Collection("Pak")]
public sealed class PakWorkerConcurrencyTests : IClassFixture<CleanWorkerFolder>, IDisposable
{
    private const int EntrySize = 96 * 1024;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private readonly PakWorkerProcess _worker;
    private readonly List<string> _files = [];

    public PakWorkerConcurrencyTests(CleanWorkerFolder folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        _worker = new PakWorkerProcess(folder.WorkerExecutable);
    }

    public void Dispose()
    {
        _worker.Dispose();
        foreach (var file in _files) TempPak.DeleteQuietly(file);
    }

    /// <summary>An entry whose every byte is the given value, so a payload mixed up with another entry's shows.</summary>
    private static byte[] Filled(byte value) => Enumerable.Repeat(value, EntrySize).ToArray();

    private string PakWith(params (string Entry, byte[] Bytes)[] entries)
    {
        var path = TestPaks.CreatePak(entries.ToDictionary(e => e.Entry, e => e.Bytes));
        _files.Add(path);
        return path;
    }

    private async Task CrashAsync()
    {
        var crash = new PakWorkerRequest { Opcode = PakWorkerOpcode.ReadEntry, EntryPath = "__TEST_CRASH__" };
        await Assert.ThrowsAsync<PakWorkerCrashedException>(() => new PakWorkerClient(_worker).SendPooledAsync(crash, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ParallelReadsAndAWrite_OnOneWorker_EachGetTheirOwnBytes()
    {
        var pakA = PakWith(("A0.uasset", Filled(0xA0)), ("A1.uasset", Filled(0xA1)));
        var pakB = PakWith(("B0.uasset", Filled(0xB0)), ("B1.uasset", Filled(0xB1)));
        var written = Path.Combine(Path.GetTempPath(), "UAssetEditorTest_Concurrent_" + Guid.NewGuid().ToString("N") + ".pak");
        _files.Add(written);

        var readers = new List<(PakReaderHandle Reader, string Entry, byte Value)>();
        foreach (var (pak, entry, value) in new[] { (pakA, "A0.uasset", (byte)0xA0), (pakA, "A1.uasset", (byte)0xA1), (pakB, "B0.uasset", (byte)0xB0), (pakB, "B1.uasset", (byte)0xB1) })
        {
            var reader = new PakReaderHandle(_worker, pak, null);
            await reader.OpenAsync(TestContext.Current.CancellationToken);
            readers.Add((reader, entry, value));
        }

        using var writer = new PakWriterHandle(_worker);
        await writer.OpenAsync(written, "../../../Game/", PakVersion.V11, null, null, cancellationToken: TestContext.Current.CancellationToken);

        try
        {
            var tasks = readers.Select(r => Task.Run(async () =>
            {
                for (var i = 0; i < 25; i++)
                {
                    using var bytes = await r.Reader.ReadEntryAsync(r.Entry, TestContext.Current.CancellationToken);
                    Assert.Equal(EntrySize, bytes.Length);
                    Assert.True(bytes.Span.IndexOfAnyExcept(r.Value) < 0, $"{r.Entry} came back with another entry's bytes");
                }
            }, TestContext.Current.CancellationToken)).ToList();
            tasks.Add(Task.Run(async () =>
            {
                for (var i = 0; i < 25; i++)
                    await writer.WriteFileAsync($"W{i}.uasset", Filled((byte)i), TestContext.Current.CancellationToken);
                await writer.WriteIndexAsync(TestContext.Current.CancellationToken);
            }, TestContext.Current.CancellationToken));

            await Task.WhenAll(tasks).WaitAsync(Timeout, TestContext.Current.CancellationToken); // interleaved frames can leave a caller waiting forever
        }
        finally
        {
            foreach (var (reader, _, _) in readers) reader.Dispose();
        }
    }

    [Fact]
    public async Task Sessions_AfterTheWorkerRestartedForSomeoneElse_NeverAddressAnotherHandlesSession()
    {
        var pakA = PakWith(("Foo.uasset", Encoding.UTF8.GetBytes("A-bytes")));
        var pakB = PakWith(("Foo.uasset", Encoding.UTF8.GetBytes("B-bytes")));
        using var first = new PakReaderHandle(_worker, pakA, null);
        await first.OpenAsync(TestContext.Current.CancellationToken);
        using var second = new PakReaderHandle(_worker, pakB, null);

        await CrashAsync();
        await second.OpenAsync(TestContext.Current.CancellationToken); // opens on the restarted worker; first never heard of the crash

        using (var bytes = await first.ReadEntryAsync("Foo.uasset", TestContext.Current.CancellationToken))
        {
            Assert.Equal("A-bytes", Encoding.UTF8.GetString(bytes.Span));
        }

        first.Dispose(); // must not close the second reader's session
        using var secondBytes = await second.ReadEntryAsync("Foo.uasset", TestContext.Current.CancellationToken);
        Assert.Equal("B-bytes", Encoding.UTF8.GetString(secondBytes.Span));
    }

    [Fact]
    public async Task Writer_AfterTheWorkerRestarted_FailsClearlyInsteadOfWritingToAnotherSession()
    {
        var pak = PakWith(("Foo.uasset", Encoding.UTF8.GetBytes("foo")));
        var written = Path.Combine(Path.GetTempPath(), "UAssetEditorTest_Lost_" + Guid.NewGuid().ToString("N") + ".pak");
        _files.Add(written);
        using var writer = new PakWriterHandle(_worker);
        await writer.OpenAsync(written, "../../../Game/", PakVersion.V11, null, null, cancellationToken: TestContext.Current.CancellationToken);
        await CrashAsync();
        using var reader = new PakReaderHandle(_worker, pak, null);
        await reader.OpenAsync(TestContext.Current.CancellationToken); // a session on the new worker, which the writer's old id must not reach

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => writer.WriteFileAsync("Bar.uasset", new byte[] { 1 }, TestContext.Current.CancellationToken));

        Assert.Equal("The pak worker restarted while this pak was being written, so the new pak is incomplete.", ex.Message);
    }

    [Fact]
    public async Task ParallelReadsOnOneHandle_WhileItMovesToAnotherWorker_AllSeeTheSameOutcome()
    {
        var dll = Path.Combine(Path.GetTempPath(), "UAssetEditorTest_NoOodle_" + Guid.NewGuid().ToString("N"), TestOodle.File(9));
        var pak = OodlePaks.CreateOodleMarked();
        _files.Add(pak);
        using var reader = new PakReaderHandle(_worker, pak, null, _ => new OodleLookup(dll));
        await reader.OpenAsync(TestContext.Current.CancellationToken);

        var reads = Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
        {
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ReadEntryAsync("Foo.uasset", TestContext.Current.CancellationToken));
            return ex.Message;
        }, TestContext.Current.CancellationToken)).ToList();

        var messages = await Task.WhenAll(reads).WaitAsync(Timeout, TestContext.Current.CancellationToken);

        Assert.All(messages, m => Assert.Equal($"Could not load {dll}. Use a 64-bit {TestOodle.Pattern}.", m));
    }

    [Fact]
    public async Task ForOodleLibrary_AndEnsure_AfterDispose_Throw()
    {
        var dll = Path.Combine(Path.GetTempPath(), TestOodle.File(9));
        _worker.Dispose();

        Assert.Throws<ObjectDisposedException>(() => _worker.ForOodleLibrary(dll));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => _worker.EnsureAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Dispose_DuringRequests_EndsThemAsDisposedNotAsACrash()
    {
        var ct = TestContext.Current.CancellationToken;
        await PakWorkerOodleTests.StateAsync(_worker); // connected, so the first request below takes the turn and goes onto the wire at once
        var hang = new PakWorkerRequest { Opcode = PakWorkerOpcode.ReadEntry, EntryPath = "__TEST_HANG__" };
        var inFlight = new PakWorkerClient(_worker).SendPooledAsync(hang, cancellationToken: ct);
        var queued = new PakWorkerClient(_worker).SendPooledAsync(hang, cancellationToken: ct); // waits for the first one's turn

        await Task.Run(_worker.Dispose, ct).WaitAsync(Timeout, ct);

        await Assert.ThrowsAsync<ObjectDisposedException>(() => inFlight.WaitAsync(Timeout, ct));
        var waited = await Assert.ThrowsAsync<ObjectDisposedException>(() => queued.WaitAsync(Timeout, ct));
        Assert.IsType<OperationCanceledException>(waited.InnerException, exactMatch: false);
    }
    [Fact]
    public async Task Send_WhenTheWorkerExitsBeforeConnecting_FailsPromptlyInsteadOfWaitingForever()
    {
        // whoami takes the pipe name as a bad argument, prints an error and exits without ever connecting.
        using var exiting = new PakWorkerProcess(OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "whoami.exe") : "/usr/bin/whoami");
        var request = new PakWorkerRequest { Opcode = PakWorkerOpcode.CloseReader };

        await Assert.ThrowsAsync<PakWorkerCrashedException>(
            () => new PakWorkerClient(exiting).SendAsync(request, cancellationToken: TestContext.Current.CancellationToken)
                .WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));

        Assert.True(exiting.IsDead);
    }

    [Fact]
    public async Task Dispose_WhileAnotherCallerHoldsTheWorker_DoesNotWaitForIt()
    {
        var pak = PakWith(("Foo.uasset", Encoding.UTF8.GetBytes("foo")));
        using var reader = new PakReaderHandle(_worker, pak, null); // disposed twice (a no-op the second time)
        await reader.OpenAsync(TestContext.Current.CancellationToken);

        var turn = await _worker.AcquireRequestAsync(TestContext.Current.CancellationToken); // someone else's long request
        try
        {
            await Task.Run(reader.Dispose, TestContext.Current.CancellationToken).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }
        finally
        {
            turn.Dispose();
        }

        using var another = new PakReaderHandle(_worker, pak, null);
        await another.OpenAsync(TestContext.Current.CancellationToken); // the closed session did not stay open and the worker still answers
        using var bytes = await another.ReadEntryAsync("Foo.uasset", TestContext.Current.CancellationToken);
        Assert.Equal("foo", Encoding.UTF8.GetString(bytes.Span));
        await Assert.ThrowsAsync<ObjectDisposedException>(() => reader.ReadEntryAsync("Foo.uasset", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Open_WithAPakPathRelativeToTheHostsFolder_ReachesTheFile()
    {
        var pak = PakWith(("Foo.uasset", Encoding.UTF8.GetBytes("foo")));
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, pak); // the worker runs in its own folder
        using var reader = new PakReaderHandle(_worker, relative, null);

        await reader.OpenAsync(TestContext.Current.CancellationToken);

        using var bytes = await reader.ReadEntryAsync("Foo.uasset", TestContext.Current.CancellationToken);
        Assert.Equal("foo", Encoding.UTF8.GetString(bytes.Span));
    }
}
