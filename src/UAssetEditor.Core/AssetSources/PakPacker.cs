using Microsoft.Extensions.Logging;
using UAssetAPI;
using UAssetEditor.Core.AssetSources.PakWorker;
using UAssetEditor.Core.Logging;

namespace UAssetEditor.Core.AssetSources;

/// <summary>
/// Builds a brand-new .pak from an arbitrary loose folder on disk - the counterpart to
/// <see cref="PakRepacker"/>, which only ever rebuilds from an already-open
/// <see cref="PakAssetSource"/>. Every file under <paramref name="sourceFolder"/> (recursively)
/// becomes one pak entry, keyed by its path relative to that folder; the pak is written in the given
/// <see cref="PakVariant"/>, which must be the game's own or its readers cannot open it. Writes go through the
/// out-of-process worker like every other repak call (see <see cref="PakWorkerProcess"/>) -
/// a crash mid-build is not resumable (a pak writer session can't append after the fact), so
/// it fails this whole attempt cleanly, discarding the partial output, rather than the app.
/// The pak is built under a staging name beside the output and moved into place once it is whole, so a failed or
/// cancelled build keeps the pak it was to replace, and a source folder that links to that pak still reads the old one.
/// </summary>
public static partial class PakPacker
{
    /// <summary>The mount point for a pak whose project folder is unknown.</summary>
    public const string GenericMountPoint = "../../../Game/";

    /// <summary>The pak version every front end writes unless told otherwise.</summary>
    public const PakVersion DefaultVersion = PakVersion.V11;

    /// <summary>
    /// The mount point every front end assumes for a pak built from <paramref name="sourceFolder"/>: the folder is taken to be
    /// named after the game's project folder ("../../../&lt;name&gt;/"). Null when the path has no folder name (a drive or
    /// share root) or is not yet a whole path, as while it is being typed.
    /// </summary>
    public static string? DefaultMountPoint(string sourceFolder)
    {
        ArgumentNullException.ThrowIfNull(sourceFolder);
        if (string.IsNullOrWhiteSpace(sourceFolder)) return null;
        string full;
        try
        {
            full = Path.GetFullPath(sourceFolder);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
        // A root keeps its separator, so it has no file name.
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(full));
        return name.Length == 0 ? null : $"../../../{name}/";
    }

    public static PakBulkResult Build(
        string sourceFolder,
        string outputPakPath,
        string mountPoint = GenericMountPoint,
        PakVersion version = DefaultVersion,
        PakCompression[]? compression = null,
        byte[]? aesKey = null,
        PakVariant variant = PakVariant.Standard,
        IProgress<(int Done, int Total)>? progress = null,
        CancellationToken cancellationToken = default) =>
        Staged(outputPakPath, staging => BuildInto(sourceFolder, staging, mountPoint, version, compression, aesKey, variant, progress, cancellationToken));

    private static PakBulkResult BuildInto(
        string sourceFolder,
        string outputPakPath,
        string mountPoint,
        PakVersion version,
        PakCompression[]? compression,
        byte[]? aesKey,
        PakVariant variant,
        IProgress<(int Done, int Total)>? progress,
        CancellationToken cancellationToken)
    {
        var files = Directory.EnumerateFiles(sourceFolder, "*", SearchOption.AllDirectories).ToList();

        using var writer = new PakWriterHandle(PakWorkerProcess.Shared);
        try
        {
            writer.OpenAsync(outputPakPath, mountPoint, version, compression, aesKey, variant, cancellationToken).GetAwaiter().GetResult();

            for (var i = 0; i < files.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var relativePath = Path.GetRelativePath(sourceFolder, files[i]).Replace(Path.DirectorySeparatorChar, '/');
                var bytes = File.ReadAllBytes(files[i]);
                writer.WriteFileAsync(relativePath, bytes, cancellationToken).GetAwaiter().GetResult();

                progress?.Report((i + 1, files.Count));
            }

            writer.WriteIndexAsync(cancellationToken).GetAwaiter().GetResult();
            return new PakBulkResult { SucceededCount = files.Count };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new PakBulkResult { FailedEntries = [(outputPakPath, ex.Message)] };
        }
    }

    /// <summary>Runs <paramref name="build"/> against a staging name beside <paramref name="output"/> and moves the pak into
    /// place only when it succeeded; a failed move is a failed build.</summary>
    internal static PakBulkResult Staged(string output, Func<string, PakBulkResult> build)
    {
        var target = Path.GetFullPath(output);
        var folder = Path.GetDirectoryName(target)!;
        var staging = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(target)}.{Guid.NewGuid():N}.partial{Path.GetExtension(target)}");
        try
        {
            Directory.CreateDirectory(folder);
            var result = build(staging);
            if (result.HasFailures) return new PakBulkResult { FailedEntries = [.. result.FailedEntries.Select(failed => (output, failed.Reason))] };

            File.Move(staging, target, overwrite: true);
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new PakBulkResult { FailedEntries = [(output, ex.Message)] };
        }
        finally
        {
            DeleteStaging(staging);
        }
    }

    // A no-op once the pak was moved into place. A staging file that cannot go (a scanner holding it) stays under its
    // staging name, so the error the caller sees is the build's own, not the clean-up's.
    private static void DeleteStaging(string staging)
    {
        try
        {
            if (File.Exists(staging)) File.Delete(staging);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogStagingNotDeleted(AppLog.For(typeof(PakPacker)), staging, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete the staged pak {Staging}; it stays under that name")]
    private static partial void LogStagingNotDeleted(ILogger logger, string staging, Exception exception);
}
