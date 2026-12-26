using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using UAssetEditor.Core.Logging;

namespace UAssetEditor.Core.Games.Rivals;

/// <summary>Where Marvel Rivals keeps its Windows user folder on Linux: in the Proton prefix of the Steam library that holds the game.</summary>
internal static partial class RivalsProtonPrefix
{
    private const string SteamAppId = "2767030";

    // The native package, its older link, Flatpak and Snap.
    private static readonly string[] SteamFolders =
        [".local/share/Steam", ".steam/steam", ".var/app/com.valvesoftware.Steam/.local/share/Steam", "snap/steam/common/.local/share/Steam"];

    /// <summary>The game's <c>AppData/Local</c> under <paramref name="home"/>; where the main library would have it when there is none.</summary>
    public static string LocalAppData(string home)
    {
        var steam = SteamFolders.Select(folder => Path.Combine(home, folder)).ToList();
        return steam.SelectMany(LibrariesOf).Select(LocalAppDataIn).FirstOrDefault(Directory.Exists) ?? LocalAppDataIn(steam[0]);
    }

    private static string LocalAppDataIn(string library) =>
        Path.Combine(library, "steamapps", "compatdata", SteamAppId, "pfx", "drive_c", "users", "steamuser", "AppData", "Local");

    [GeneratedRegex("""^\s*"path"\s+"(?<path>[^"]+)"\s*$""", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex LibraryPath();

    /// <summary>The Steam folder itself, then the other libraries it lists.</summary>
    private static IEnumerable<string> LibrariesOf(string steam)
    {
        var list = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(list)) return [steam];

        try
        {
            return [steam, .. LibraryPath().Matches(File.ReadAllText(list)).Select(match => match.Groups["path"].Value)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogListNotRead(AppLog.For(typeof(RivalsProtonPrefix)), list, ex);
            return [steam];
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The Steam libraries in {List} could not be read; only the main one is searched")]
    private static partial void LogListNotRead(ILogger logger, string list, Exception exception);
}
