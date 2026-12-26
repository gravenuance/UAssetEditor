using UAssetEditor.Core.Games.Rivals;

namespace UAssetEditor.Core.Tests.Games;

public sealed class RivalsProtonPrefixTests : IDisposable
{
    private const string InLibrary = "steamapps/compatdata/2767030/pfx/drive_c/users/steamuser/AppData/Local";

    private readonly string _home = Path.Combine(Path.GetTempPath(), "UAssetEditorTest_Proton_" + Guid.NewGuid().ToString("N"));

    public RivalsProtonPrefixTests() => Directory.CreateDirectory(_home);

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private string Prefix(string library)
    {
        var path = Path.Combine(_home, library, InLibrary);
        Directory.CreateDirectory(path);
        return path;
    }

    // As Steam writes it, tabs included.
    private void ListLibraries(string steam, params string[] libraries)
    {
        var folder = Path.Combine(_home, steam, "steamapps");
        Directory.CreateDirectory(folder);
        var entries = libraries.Select((library, i) => $"\t\"{i}\"\n\t{{\n\t\t\"path\"\t\t\"{library}\"\n\t\t\"label\"\t\t\"\"\n\t}}\n");
        File.WriteAllText(Path.Combine(folder, "libraryfolders.vdf"), $"\"libraryfolders\"\n{{\n{string.Concat(entries)}}}\n");
    }

    private static void AssertSamePath(string expected, string actual) => Assert.Equal(Path.GetFullPath(expected), Path.GetFullPath(actual));

    [Theory]
    [InlineData(".local/share/Steam")]
    [InlineData(".steam/steam")]
    [InlineData(".var/app/com.valvesoftware.Steam/.local/share/Steam")]
    [InlineData("snap/steam/common/.local/share/Steam")]
    public void LocalAppData_IsInTheSteamFolder_HoweverSteamIsInstalled(string steam)
    {
        AssertSamePath(Prefix(steam), RivalsProtonPrefix.LocalAppData(_home));
    }

    [Fact]
    public void LocalAppData_IsInAnotherLibrary_WhenTheGameIsInstalledThere()
    {
        var games = Path.Combine(_home, "My Games").Replace('\\', '/');
        ListLibraries(".local/share/Steam", Path.Combine(_home, ".local/share/Steam").Replace('\\', '/'), games);

        AssertSamePath(Prefix(games), RivalsProtonPrefix.LocalAppData(_home));
    }

    [Fact]
    public void LocalAppData_WithoutTheGame_NamesWhereItWouldBe()
    {
        ListLibraries(".steam/steam", "/not/there");

        AssertSamePath(Path.Combine(_home, ".local/share/Steam", InLibrary), RivalsProtonPrefix.LocalAppData(_home));
    }
}
