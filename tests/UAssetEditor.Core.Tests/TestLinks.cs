using System.Diagnostics;
using System.Runtime.InteropServices;

namespace UAssetEditor.Core.Tests;

/// <summary>Makes the links a test needs and unlinks them again. On Windows, junctions, hard links and 8.3 names need no privilege, unlike
/// symbolic links. A folder link must be removed as a link before its folder is deleted, or the delete walks into its target.</summary>
public sealed class TestLinks : IDisposable
{
    private readonly List<string> _folderLinks = [];

    /// <summary>A link to a folder that needs no privilege: a junction on Windows, a symbolic link elsewhere.</summary>
    public void MakeFolderLink(string link, string target)
    {
        if (OperatingSystem.IsWindows()) Run("cmd.exe", "/c", "mklink", "/J", link, target);
        else Directory.CreateSymbolicLink(link, target);
        _folderLinks.Add(link);
    }

    public static void MakeHardLink(string link, string target)
    {
        if (OperatingSystem.IsWindows()) Run("cmd.exe", "/c", "mklink", "/H", link, target);
        else Run("ln", "--", target, link);
    }

    /// <summary>The 8.3 name of an existing path, or the path unchanged when the volume keeps no short names (never outside Windows).</summary>
    public static string ShortName(string path)
    {
        if (!OperatingSystem.IsWindows()) return path;

        var buffer = new char[1024];
        var length = GetShortPathNameW(path, buffer, buffer.Length);
        return length is > 0 and < 1024 ? new string(buffer, 0, length) : path;
    }

    public void Dispose()
    {
        foreach (var link in _folderLinks.Where(Directory.Exists)) Directory.Delete(link);
        _folderLinks.Clear();
    }

    private static void Run(string program, params string[] arguments)
    {
        var start = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException($"{program} {string.Join(' ', arguments)} failed: {output}");
    }

    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetShortPathNameW(string longPath, [Out] char[] shortPath, int bufferLength);
}
