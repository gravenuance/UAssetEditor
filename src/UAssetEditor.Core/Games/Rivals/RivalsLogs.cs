using System.Text;

namespace UAssetEditor.Core.Games.Rivals;

/// <summary>Where Marvel Rivals writes its logs, and what they say about the installed game.</summary>
public static class RivalsLogs
{
    /// <summary><c>%LOCALAPPDATA%\Marvel\Saved\Logs</c>; on Linux the same folder in the game's Proton prefix.</summary>
    public static string DefaultDirectory { get; } = Path.Combine(
        OperatingSystem.IsLinux()
            ? RivalsProtonPrefix.LocalAppData(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile))
            : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Marvel", "Saved", "Logs");

    /// <summary>The most recently written <c>*.log</c> in <paramref name="directory"/>, or null when there is none.</summary>
    public static string? Newest(string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        if (!Directory.Exists(directory)) return null;
        return Directory.EnumerateFiles(directory, "*.log")
            .Where(path => path.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
            .MaxBy(File.GetLastWriteTimeUtc);
    }

    /// <summary>The largest log file read; a 3-hour session's log is 4.6 MB (2026-11).</summary>
    public const long MaxLogBytes = 64L << 20;

    /// <summary>Reads a log in full. The game may still have it open for writing, so it is opened with sharing.</summary>
    /// <exception cref="InvalidDataException">The file is over <see cref="MaxLogBytes"/>.</exception>
    public static byte[] ReadAll(string path) => ReadAll(path, MaxLogBytes);

    internal static byte[] ReadAll(string path, long maxBytes)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return ReadAll(stream, path, maxBytes);
    }

    /// <summary>Up to the length the stream had when opened: a log the game truncates or rotates meanwhile gives what is left.</summary>
    internal static byte[] ReadAll(Stream stream, string path, long maxBytes)
    {
        var length = stream.Length;
        if (length > maxBytes) throw new InvalidDataException($"{path} is {length} bytes; a game log over {maxBytes} bytes is not read.");
        var bytes = new byte[length];
        var read = stream.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
        return read == bytes.Length ? bytes : bytes[..read];
    }

    /// <summary>
    /// The game build the newest log in <paramref name="directory"/> was written by, decoding only as far as its engine version
    /// line. Null when there is no log, it cannot be read or decoded, or it has no such line: a stale-usmap check must never
    /// fail a command, so every such case reads as "unknown".
    /// </summary>
    public static int? InstalledBuild(string directory)
    {
        try
        {
            if (Newest(directory) is not { } log) return null;

            int? build = null;
            RivalsLogDecoder.Decode(ReadAll(log), chunk =>
            {
                if (!RivalsLogSummary.TryFindEngineVersion(Encoding.UTF8.GetString(chunk.Span), out _, out var found)) return true;
                build = found;
                return false;
            });
            return build;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return null;
        }
    }
}
