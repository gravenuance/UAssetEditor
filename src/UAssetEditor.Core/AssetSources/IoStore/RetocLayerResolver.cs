using System.Linq;
using System.Runtime.InteropServices;

namespace UAssetEditor.Core.AssetSources.IoStore;

/// <summary>Which version of an overridden asset a Paks-folder-wide retoc conversion should resolve to.</summary>
public enum RetocLayer
{
    /// <summary>The base game's own content only - the target container's own edits are excluded, even for the entries it overrides.</summary>
    Original,

    /// <summary>The target container's own edits, falling back to the base game for whatever it doesn't itself override.</summary>
    Modded,
}

/// <summary>
/// Resolves the directory retoc's own directory-scan should be pointed at for a given target
/// .utoc and <see cref="RetocLayer"/>. retoc's directory input (see `to-legacy --help`: "directory
/// with multiple .utoc") scans only that directory's own immediate entries - not subfolders - so
/// a mod living under a real Paks folder's "~mods" subfolder (this game's near-universal layout,
/// e.g. "Paks/~mods/&lt;file&gt;.utoc" or "Paks/~mods/&lt;author&gt;/&lt;file&gt;.utoc") is invisible
/// to a scan of "Paks" itself. Pointing retoc straight at the enclosing Paks folder - what this
/// app always did before this existed - therefore silently converts the BASE GAME's own vanilla
/// content for every requested entry whenever that entry's own container sits in a subfolder, not
/// an error, just wrong output: confirmed by converting a real, known-edited mod entry through
/// that path and finding none of its edits in the result. <see cref="RetocLayer.Modded"/> fixes
/// this by hard-linking the target's own .utoc/.ucas alongside the base game's containers in a
/// scratch directory retoc's scan can actually see both in - hard links (symbolic ones outside Windows), not copies,
/// so this costs no extra disk space or meaningful time even against a many-gigabyte base game install.
/// </summary>
public static class RetocLayerResolver
{
    private static readonly string[] ContainerExtensions = [".utoc", ".ucas"];

    /// <summary>
    /// Resolves <paramref name="utocPath"/>'s enclosing Paks folder is found and returns the
    /// directory (or, absent one, <paramref name="utocPath"/> itself, unchanged - there is
    /// nothing to widen against, and <paramref name="layer"/> is meaningless in that case)
    /// retoc should be given as its INPUT. Dispose the returned scope once the retoc call
    /// finishes to clean up any scratch directory it created.
    /// </summary>
    /// <param name="paksFolder">The game's Paks folder, for a container outside it (a fresh build); null finds the enclosing one.</param>
    public static RetocInputScope Resolve(string utocPath, RetocLayer layer, string? paksFolder = null)
    {
        ArgumentNullException.ThrowIfNull(utocPath);
        if (paksFolder != null && !Directory.Exists(paksFolder))
            throw new DirectoryNotFoundException($"Paks folder not found: {paksFolder}");

        paksFolder ??= RetocPaksFolderResolver.FindEnclosingPaksFolder(utocPath);
        if (paksFolder == null)
            return RetocInputScope.Unwidened(utocPath);

        // A "_P" (patch) container loose in Paks is a mod; a base-game chunk there is the vanilla content itself.
        var targetIsLooseMod = IsDirectlyIn(utocPath, paksFolder) && HasModName(utocPath);
        if (layer == RetocLayer.Original && !targetIsLooseMod)
            return RetocInputScope.Widened(paksFolder, temporaryDirectory: null);

        // Must land on the SAME VOLUME as paksFolder - hard links can't cross drives, and
        // Path.GetTempPath() (the system temp folder) is frequently on a different one from a
        // game installed to a non-system drive. Getting this wrong doesn't fail loudly: every
        // link below would just silently fall back to a full copy of each base-game container,
        // turning a near-instant operation into one that copies tens of gigabytes - confirmed by
        // a real run that blew well past a 6-minute timeout before this was caught. A dot-prefixed
        // sibling of "Paks" itself (inside its own parent) keeps it off any drive root, away from
        // Paks' own listing (so it's never itself picked up by a later, unrelated widen), and
        // guaranteed writable whenever Paks itself is.
        var scratchRoot = Path.Combine(Directory.GetParent(paksFolder)!.FullName, ".uae-retoc-temp");
        Directory.CreateDirectory(scratchRoot);
        var scratch = Path.Combine(scratchRoot, (layer == RetocLayer.Original ? "original-" : "modded-") + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scratch);
        try
        {
            // A mod sitting directly in Paks would otherwise leak into the "vanilla" view.
            LinkContainersFrom(paksFolder, scratch, exclude: layer == RetocLayer.Original ? utocPath : null);
            if (layer == RetocLayer.Modded) LinkContainer(utocPath, scratch);
        }
        catch
        {
            Directory.Delete(scratch, recursive: true);
            throw;
        }

        return RetocInputScope.Widened(scratch, scratch);
    }

    /// <summary>True for a game's own container: directly in its Paks folder and not named like a "_P" mod.</summary>
    public static bool IsBaseGameContainer(string utocPath)
    {
        ArgumentNullException.ThrowIfNull(utocPath);

        var paksFolder = RetocPaksFolderResolver.FindEnclosingPaksFolder(utocPath);
        return paksFolder != null && IsDirectlyIn(utocPath, paksFolder) && !HasModName(utocPath);
    }

    private static bool IsDirectlyIn(string utocPath, string folder) =>
        string.Equals(Path.GetFullPath(Path.GetDirectoryName(utocPath)!), Path.GetFullPath(folder), StringComparison.OrdinalIgnoreCase);

    private static bool HasModName(string utocPath) =>
        Path.GetFileNameWithoutExtension(utocPath).EndsWith("_P", StringComparison.OrdinalIgnoreCase);

    private static void LinkContainersFrom(string sourceFolder, string destFolder, string? exclude)
    {
        foreach (var utoc in Directory.EnumerateFiles(sourceFolder, "*.utoc"))
        {
            if (exclude != null && string.Equals(Path.GetFullPath(utoc), Path.GetFullPath(exclude), StringComparison.OrdinalIgnoreCase)) continue;
            LinkContainer(utoc, destFolder);
        }
    }

    private static void LinkContainer(string utocPath, string destFolder)
    {
        var sourceFolder = Path.GetDirectoryName(utocPath)!;
        var baseName = Path.GetFileNameWithoutExtension(utocPath);

        foreach (var extension in ContainerExtensions)
        {
            var source = Path.Combine(sourceFolder, baseName + extension);
            if (!File.Exists(source)) continue;

            var dest = Path.Combine(destFolder, baseName + extension);
            if (File.Exists(dest)) continue; // already linked - e.g. the target itself also appears in the base game's own folder listing

            LinkOrCopy(source, dest);
        }
    }

    private static void LinkOrCopy(string source, string dest)
    {
        // Windows allows symbolic links only to administrators and in developer mode, so it gets a hard link.
        if (!OperatingSystem.IsWindows())
            File.CreateSymbolicLink(dest, Path.GetFullPath(source));
        else if (!CreateHardLinkW(dest, source, IntPtr.Zero))
            File.Copy(source, dest); // cross-volume, or a filesystem without hard-link support
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateHardLinkW(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);
}

/// <summary>The directory (or standalone file) to hand retoc as INPUT, and the scratch directory (if any) to delete once the retoc call using it has finished.</summary>
public sealed class RetocInputScope : IDisposable
{
    public string InputDirectory { get; }
    private readonly string? _temporaryDirectory;

    private RetocInputScope(string inputDirectory, string? temporaryDirectory)
    {
        InputDirectory = inputDirectory;
        _temporaryDirectory = temporaryDirectory;
    }

    internal static RetocInputScope Unwidened(string utocPath) => new(utocPath, temporaryDirectory: null);
    internal static RetocInputScope Widened(string directory, string? temporaryDirectory) => new(directory, temporaryDirectory);

    public void Dispose()
    {
        if (_temporaryDirectory is not { } dir || !Directory.Exists(dir)) return;

        Directory.Delete(dir, recursive: true);

        // Also remove the shared ".uae-retoc-temp" wrapper once nothing's left in it, so a
        // Modded-layer conversion doesn't leave a permanent, empty, hidden folder sitting in the
        // user's actual game install forever - safe even under a rare concurrent-conversion race,
        // since deleting an empty directory can't lose anyone's data; a non-empty one (another
        // conversion's subfolder still in flight) is simply left alone.
        var parent = Path.GetDirectoryName(dir);
        if (parent is { } p && Directory.Exists(p) && !Directory.EnumerateFileSystemEntries(p).Any())
        {
            try { Directory.Delete(p); }
            catch (IOException) { /* another conversion just claimed it - fine, leave it */ }
        }
    }
}
