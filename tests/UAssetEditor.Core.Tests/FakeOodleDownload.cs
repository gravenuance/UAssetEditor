using System.Net;
using UAssetEditor.Core.AssetSources.PakWorker;

namespace UAssetEditor.Core.Tests;

/// <summary>An <see cref="OodleDownload"/> into a temp folder from a fake server, which serves a three-byte stand-in unless told otherwise.</summary>
internal sealed class FakeOodleDownload : IDisposable
{
    // SHA-256 of "abc", from FIPS 180-2's first example.
    public static readonly OodleRelease Release = new(
        new Uri("https://example.invalid/oo2core_9_win64.dll"), "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", 3);

    private readonly HttpClient _http;

    public FakeOodleDownload()
    {
        _http = new HttpClient(Server);
        Download = Create(Release);
    }

    public static byte[] Library => "abc"u8.ToArray();

    public FakeServer Server { get; } = new() { Answer = _ => Ok(Library) };

    public ManualTime Time { get; } = new();

    public OodleDownload Download { get; }

    public string ToolsFolder { get; } = Path.Combine(Path.GetTempPath(), "UAssetEditorTest_OodleDownload_" + Guid.NewGuid().ToString("N"));

    public string LibraryPath => Path.Combine(ToolsFolder, "oodle", "2.9.10", "oo2core_9_win64.dll");

    public OodleDownload Create(OodleRelease? release) => new(_http, release, ToolsFolder, Time, TimeSpan.Zero);

    public static HttpResponseMessage Ok(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };

    public void Dispose()
    {
        _http.Dispose();
        Server.Dispose();
        if (Directory.Exists(ToolsFolder)) Directory.Delete(ToolsFolder, recursive: true);
    }

    internal sealed class FakeServer : HttpMessageHandler
    {
        /// <summary>Answers the n-th request, counted from 1.</summary>
        public required Func<int, HttpResponseMessage> Answer { get; set; }

        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(Answer(Requests.Count));
        }
    }

    internal sealed class ManualTime : TimeProvider
    {
        private long _now;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _now;

        public void Advance(TimeSpan by) => _now += by.Ticks;
    }
}
