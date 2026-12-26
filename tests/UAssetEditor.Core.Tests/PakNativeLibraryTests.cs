using System.IO.Compression;
using UAssetAPI;

namespace UAssetEditor.Core.Tests;

public sealed class PakNativeLibraryTests
{
    private static byte[] EmbeddedLibrary(string file)
    {
        using var resource = typeof(PakBuilder).Assembly.GetManifestResourceStream($"UAssetAPI.{file}.gz")
            ?? throw new InvalidOperationException($"UAssetAPI embeds no {file}.gz");
        using var gzip = new GZipStream(resource, CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        gzip.CopyTo(bytes);
        return bytes.ToArray();
    }

    [Fact]
    public void OnlyTheWindowsAndLinuxLibrariesAreEmbedded()
    {
        var libraries = typeof(PakBuilder).Assembly.GetManifestResourceNames().Where(name => name.Contains("repak_bind", StringComparison.Ordinal)).Order(StringComparer.Ordinal);

        Assert.Equal(["UAssetAPI.librepak_bind.so.gz", "UAssetAPI.repak_bind.dll.gz"], libraries);
    }

    [Theory]
    [InlineData("repak_bind.dll")]
    [InlineData("librepak_bind.so")]
    public void TheEmbeddedLibraries_NeverSearchForOodleByName(string file)
    {
        var library = EmbeddedLibrary(file);

        // A build that falls back to an Oodle library beside the executable or on PATH carries its name;
        // the host's validated REPAK_OODLE_DLL must be the only way one loads.
        Assert.True(library.AsSpan().IndexOf("oo2core"u8) < 0, $"the embedded {file} names an Oodle library to search for");
        Assert.True(library.AsSpan().IndexOf("REPAK_OODLE_DLL"u8) >= 0, $"the embedded {file} does not read REPAK_OODLE_DLL");
    }
}
