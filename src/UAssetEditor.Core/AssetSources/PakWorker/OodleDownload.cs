using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using UAssetEditor.Core.Logging;

namespace UAssetEditor.Core.AssetSources.PakWorker;

/// <summary>One platform's Oodle library: where it comes from and exactly what it must be.</summary>
internal sealed record OodleRelease(Uri Url, string Sha256, int Size)
{
    public const string Version = "2.9.10";

    // A commit, not a branch: the files at this address cannot change.
    private const string BaseUrl = "https://raw.githubusercontent.com/WorkingRobot/OodleUE/1ec9083b81c57b4991fa76b3e593e8a2d960af67/Engine/Source/Programs/Shared/EpicGames.Oodle/Sdk/" + Version + "/";

    public string FileName => Path.GetFileName(Url.AbsolutePath);

    /// <summary>The library a pak worker on <paramref name="platform"/> can load, or null where none is known.</summary>
    public static OodleRelease? For(OSPlatform platform, Architecture architecture)
    {
        if (architecture != Architecture.X64) return null;
        if (platform == OSPlatform.Windows)
            return new OodleRelease(new Uri(BaseUrl + "win/redist/oo2core_9_win64.dll"), "6f5d41a7892ea6b2db420f2458dad2f84a63901c9a93ce9497337b16c195f457", 637_952);
        if (platform == OSPlatform.Linux)
            return new OodleRelease(new Uri(BaseUrl + "linux/lib/liboo2corelinux64.so.9"), "ed7e98f70be1254a80644efd3ae442ff61f854a2fe9debb0b978b95289884e9c", 685_360);
        return null;
    }

    public static OodleRelease? ForThisProcess() =>
        OperatingSystem.IsWindows() ? For(OSPlatform.Windows, RuntimeInformation.ProcessArchitecture)
        : OperatingSystem.IsLinux() ? For(OSPlatform.Linux, RuntimeInformation.ProcessArchitecture)
        : null;
}

/// <summary>
/// The last resort for a pak that needs Oodle when the user and the game have no copy: downloads the library once into
/// the cache folder. The file is checked against its known SHA-256 every time it is handed out, not only when it arrives.
/// </summary>
#pragma warning disable CA1001 // lives as long as the process, and its semaphore holds no OS handle (AvailableWaitHandle is never used)
internal sealed partial class OodleDownload
#pragma warning restore CA1001
{
    private const int MaxAttempts = 3;

    /// <summary>How long a failure is repeated without asking the network again: an unpack asks once per entry.</summary>
    private static readonly TimeSpan FailureLifetime = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(30);

    private static readonly HttpClient SharedHttp = new(new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(5), PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
    {
        Timeout = Timeout.InfiniteTimeSpan, // each attempt has its own
    };

    public static OodleDownload Shared { get; } = new(SharedHttp, OodleRelease.ForThisProcess(), AppPaths.Current.ToolsDirectory, TimeProvider.System, TimeSpan.FromSeconds(1));

    private readonly HttpClient _http;
    private readonly OodleRelease? _release;
    private readonly string _folder;
    private readonly TimeProvider _time;
    private readonly TimeSpan _retryDelay;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private (long At, OodleLookup Result)? _lastFailure;

    /// <param name="release">What to download; null finds nothing.</param>
    /// <param name="toolsDirectory">The cache folder for native tools; the library gets a folder per version in it.</param>
    internal OodleDownload(HttpClient http, OodleRelease? release, string toolsDirectory, TimeProvider time, TimeSpan retryDelay)
    {
        _http = http;
        _release = release;
        _folder = Path.Combine(toolsDirectory, "oodle", OodleRelease.Version);
        _time = time;
        _retryDelay = retryDelay;
    }

    /// <summary>The library's path, downloading it first when needed; a failure is described in the result, only cancellation throws.</summary>
    public async Task<OodleLookup> GetAsync(CancellationToken cancellationToken = default)
    {
        if (_release == null) return OodleLibrary.NotFound;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_lastFailure is { } failure && _time.GetElapsedTime(failure.At) < FailureLifetime) return failure.Result;

            _lastFailure = null;
            try
            {
                return new OodleLookup(await EnsureFileAsync(_release, cancellationToken).ConfigureAwait(false));
            }
            catch (Exception ex) when (Describe(ex) is { } reason)
            {
                LogFailed(AppLog.For<OodleDownload>(), _release.Url, ex);
                var result = new OodleLookup(null, DownloadFailure: reason);
                _lastFailure = (_time.GetTimestamp(), result);
                return result;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<string> EnsureFileAsync(OodleRelease release, CancellationToken cancellationToken)
    {
        var path = Path.Combine(_folder, release.FileName);
        if (await IsIntactAsync(path, release, cancellationToken).ConfigureAwait(false)) return path;

        var bytes = await FetchAsync(release, cancellationToken).ConfigureAwait(false);
        Directory.CreateDirectory(_folder);
        var staged = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(staged, bytes, cancellationToken).ConfigureAwait(false);
            File.Move(staged, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Another process may have put the same file there first, and may already have it loaded.
            if (!await IsIntactAsync(path, release, cancellationToken).ConfigureAwait(false)) throw;
        }
        finally
        {
            DeleteStaging(staged);
        }

        var logger = AppLog.For<OodleDownload>();
        LogDownloaded(logger, release.Url, path);
        return path;
    }

    private static async Task<bool> IsIntactAsync(string path, OodleRelease release, CancellationToken cancellationToken)
    {
        var file = new FileInfo(path);
        if (!file.Exists || file.Length != release.Size) return false;

        return Matches(await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false), release);
    }

    private static bool Matches(ReadOnlySpan<byte> bytes, OodleRelease release) =>
        string.Equals(Convert.ToHexString(SHA256.HashData(bytes)), release.Sha256, StringComparison.OrdinalIgnoreCase);

    private static void DeleteStaging(string staged)
    {
        try
        {
            File.Delete(staged); // gone already after a successful move
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogStagingNotDeleted(AppLog.For<OodleDownload>(), staged, ex);
        }
    }

    private async Task<byte[]> FetchAsync(OodleRelease release, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await FetchOnceAsync(release, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (attempt < MaxAttempts && IsTransient(ex))
            {
                LogRetrying(AppLog.For<OodleDownload>(), release.Url, attempt, ex);
                var backoff = _retryDelay * Math.Pow(2, attempt - 1) * (1 + (RandomNumberGenerator.GetInt32(0, 50) / 100.0));
                await Task.Delay(backoff, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task<byte[]> FetchOnceAsync(OodleRelease release, CancellationToken cancellationToken)
    {
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        attempt.CancelAfter(AttemptTimeout);
        try
        {
            using var response = await _http.GetAsync(release.Url, HttpCompletionOption.ResponseHeadersRead, attempt.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            // One byte more than expected is enough to tell a longer body, whatever length it claims.
            var buffer = new byte[release.Size + 1];
            using var body = await response.Content.ReadAsStreamAsync(attempt.Token).ConfigureAwait(false);
            var length = await body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, attempt.Token).ConfigureAwait(false);
            if (!Matches(buffer.AsSpan(0, length), release))
                throw new InvalidDataException($"The download from {release.Url} is not the expected file.");

            return buffer[..length];
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException($"No complete answer from {release.Url} in time.", ex);
        }
        catch (IOException ex)
        {
            // A connection lost mid-body; as an IOException it would read as a failure to write the cache folder.
            throw new HttpRequestException($"The connection to {release.Url} was lost.", ex);
        }
    }

    // 429 is left out on purpose: a rate limit is waited out by FailureLifetime, not by asking again within seconds.
    private static bool IsTransient(Exception ex) => ex switch
    {
        TimeoutException => true,
        HttpRequestException { StatusCode: null or HttpStatusCode.RequestTimeout or >= HttpStatusCode.InternalServerError } => true,
        _ => false,
    };

    /// <summary>The short reason shown to the user, or null for an exception that is not a download failure.</summary>
    private static string? Describe(Exception ex) => ex switch
    {
        HttpRequestException { StatusCode: { } status } => $"the server answered {(int)status}",
        HttpRequestException => "no connection to the download server",
        TimeoutException => "the download timed out",
        InvalidDataException => "the downloaded file failed its checksum",
        IOException or UnauthorizedAccessException => "the cache folder could not be read or written",
        _ => null,
    };

    [LoggerMessage(Level = LogLevel.Information, Message = "Downloaded Oodle from {Url} to {Path}")]
    private static partial void LogDownloaded(ILogger logger, Uri url, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Downloading Oodle from {Url} failed on attempt {Attempt}; trying again")]
    private static partial void LogRetrying(ILogger logger, Uri url, int attempt, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Oodle could not be downloaded from {Url}")]
    private static partial void LogFailed(ILogger logger, Uri url, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete the staged download {Staged}")]
    private static partial void LogStagingNotDeleted(ILogger logger, string staged, Exception exception);
}
