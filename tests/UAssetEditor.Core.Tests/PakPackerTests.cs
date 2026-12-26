using System.Text;
using UAssetAPI;
using UAssetEditor.Core.AssetSources;
using UAssetEditor.Core.Games;
using UAssetEditor.Mcp.Tests.Rig;

namespace UAssetEditor.Core.Tests;

[Collection("Pak")]
public class PakPackerTests
{
    [Fact]
    public void Build_LooseFolder_ProducesAPakContainingEveryFileByRelativePath()
    {
        var sourceFolder = Path.Combine(Path.GetTempPath(), "UAssetEditorTest_Pack_" + Guid.NewGuid());
        Directory.CreateDirectory(Path.Combine(sourceFolder, "Sub"));
        File.WriteAllBytes(Path.Combine(sourceFolder, "Foo.uasset"), Encoding.UTF8.GetBytes("foo-uasset"));
        File.WriteAllBytes(Path.Combine(sourceFolder, "Sub", "Bar.uasset"), Encoding.UTF8.GetBytes("bar-uasset"));
        var outputPath = sourceFolder + ".pak";

        try
        {
            PakPacker.Build(sourceFolder, outputPath, cancellationToken: TestContext.Current.CancellationToken);

            using var check = new PakAssetSource(outputPath);
            Assert.Equal(
                new[] { "Foo.uasset", "Sub/Bar.uasset" },
                check.ListAllEntries().OrderBy(e => e, StringComparer.Ordinal));
            using (var rented = check.ReadOriginalBytes("Foo.uasset", TestContext.Current.CancellationToken))
                Assert.Equal(Encoding.UTF8.GetBytes("foo-uasset"), rented.ToArray());
            using (var rented = check.ReadOriginalBytes("Sub/Bar.uasset", TestContext.Current.CancellationToken))
                Assert.Equal(Encoding.UTF8.GetBytes("bar-uasset"), rented.ToArray());
        }
        finally
        {
            Directory.Delete(sourceFolder, recursive: true);
            if (File.Exists(outputPath)) File.Delete(outputPath);
        }
    }

    [Fact]
    public void Build_UsesTheGivenMountPoint()
    {
        var sourceFolder = Path.Combine(Path.GetTempPath(), "UAssetEditorTest_Pack_" + Guid.NewGuid());
        Directory.CreateDirectory(sourceFolder);
        File.WriteAllBytes(Path.Combine(sourceFolder, "Foo.uasset"), Encoding.UTF8.GetBytes("foo"));
        var outputPath = sourceFolder + ".pak";

        try
        {
            PakPacker.Build(sourceFolder, outputPath, mountPoint: "../../../MyGame/", cancellationToken: TestContext.Current.CancellationToken);

            using var check = new PakAssetSource(outputPath);
            Assert.Equal("../../../MyGame/", check.MountPoint);
        }
        finally
        {
            Directory.Delete(sourceFolder, recursive: true);
            if (File.Exists(outputPath)) File.Delete(outputPath);
        }
    }

    [Fact]
    public void Build_EmptyMountPoint_BakesTheFolderStructureIntoEachEntryInstead()
    {
        // Regression test for the "point at the mod's root folder, no separate mount point"
        // usage pattern - the same result UnrealPak.exe's own -create filelist produces when
        // no -Mount= is passed: the full relative path (here "BendGame/Content/...") ends up
        // stored on every entry itself rather than split out into the pak's header.
        var sourceFolder = Path.Combine(Path.GetTempPath(), "UAssetEditorTest_Pack_" + Guid.NewGuid());
        Directory.CreateDirectory(Path.Combine(sourceFolder, "BendGame", "Content"));
        File.WriteAllBytes(Path.Combine(sourceFolder, "BendGame", "Content", "Foo.uasset"), Encoding.UTF8.GetBytes("foo"));
        var outputPath = sourceFolder + ".pak";

        try
        {
            PakPacker.Build(sourceFolder, outputPath, mountPoint: "", cancellationToken: TestContext.Current.CancellationToken);

            using var check = new PakAssetSource(outputPath);
            Assert.Equal("", check.MountPoint);
            Assert.Equal(new[] { "BendGame/Content/Foo.uasset" }, check.ListAllEntries());
        }
        finally
        {
            Directory.Delete(sourceFolder, recursive: true);
            if (File.Exists(outputPath)) File.Delete(outputPath);
        }
    }

    [Fact]
    public void Build_ThatFails_KeepsThePakItWasToReplace_AndLeavesNoPartialPak()
    {
        // Held open, so reading the source fails after the new pak was begun. Linux locks are advisory; .NET keeps them between its own streams.
        using var folder = new TempFolder();
        var source = Directory.CreateDirectory(folder.Combine("src")).FullName;
        var output = folder.Combine("out", "mod.pak");
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        File.WriteAllText(output, "precious");
        using var held = new FileStream(Path.Combine(source, "Foo.uasset"), FileMode.Create, FileAccess.ReadWrite, FileShare.None);

        var result = PakPacker.Build(source, output, cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.HasFailures);
        Assert.Equal("precious", File.ReadAllText(output));
        Assert.Equal(["mod.pak"], Directory.GetFiles(Path.GetDirectoryName(output)!).Select(Path.GetFileName));
    }

    [Fact]
    public void Staged_WithAPartialPakThatCannotBeDeleted_KeepsTheBuildsOwnError()
    {
        // A virus scanner holding the half-written file: the clean-up fails, and must not hide why the build failed.
        if (!OperatingSystem.IsWindows()) return;
        using var folder = new TempFolder();
        var output = folder.Combine("mod.pak");
        FileStream? scanner = null;

        try
        {
            var result = PakPacker.Staged(output, staging =>
            {
                scanner = new FileStream(staging, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
                return new PakBulkResult { FailedEntries = [(staging, "the worker stopped")] };
            });

            Assert.Equal([(output, "the worker stopped")], result.FailedEntries);
            Assert.False(File.Exists(output));
        }
        finally
        {
            scanner?.Dispose();
        }
    }

    [Fact]
    public void Build_InAGamesVariant_WritesAPakThatGamesReadersOpen()
    {
        var key = PakAesKey.Parse(GameProfile.For(Game.MarvelRivals)!.AesKeyHex);
        var sourceFolder = Path.Combine(Path.GetTempPath(), "UAssetEditorTest_Pack_" + Guid.NewGuid());
        Directory.CreateDirectory(sourceFolder);
        File.WriteAllBytes(Path.Combine(sourceFolder, "Foo.uasset"), Encoding.UTF8.GetBytes("foo"));
        var outputPath = sourceFolder + ".pak";

        try
        {
            var result = PakPacker.Build(sourceFolder, outputPath, aesKey: key, variant: PakVariant.MarvelRivals, cancellationToken: TestContext.Current.CancellationToken);

            Assert.False(result.HasFailures);
            using var check = new PakAssetSource(outputPath, key, variant: PakVariant.MarvelRivals);
            using var rented = check.ReadOriginalBytes("Foo.uasset", TestContext.Current.CancellationToken);
            Assert.Equal(Encoding.UTF8.GetBytes("foo"), rented.ToArray());
            Assert.ThrowsAny<Exception>(() => PakMountPointReader.Read(outputPath, key, PakVariant.Standard));
        }
        finally
        {
            Directory.Delete(sourceFolder, recursive: true);
            if (File.Exists(outputPath)) File.Delete(outputPath);
        }
    }
}
