namespace UAssetEditor.Core.Tests;

/// <summary>What Oodle's library is called on the system the tests run on.</summary>
internal static class TestOodle
{
    public static string Pattern { get; } = OperatingSystem.IsWindows() ? "oo2core_*_win64.dll" : "liboo2corelinux64.so.*";

    public static string File(int version) => OperatingSystem.IsWindows() ? $"oo2core_{version}_win64.dll" : $"liboo2corelinux64.so.{version}";
}
