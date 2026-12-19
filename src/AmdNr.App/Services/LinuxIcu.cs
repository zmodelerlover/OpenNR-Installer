using System.Runtime.InteropServices;

namespace AmdNr.App;

/// <summary>.NET stops the process at the first use of a culture when the system has no ICU library (a minimal
/// install, some containers). Before anything touches one, the app starts itself again in invariant mode: the
/// texts are our own, so only sorting and number formats fall back to the plain ones.</summary>
internal static class LinuxIcu
{
    private const string Invariant = "DOTNET_SYSTEM_GLOBALIZATION_INVARIANT";

    [DllImport("libc", SetLastError = true)] private static extern int setenv(string name, string value, int overwrite);
    [DllImport("libc", SetLastError = true)] private static extern int execv(string path, string?[] argv);

    public static void RestartWithoutItIfMissing(string[] args)
    {
        if (Environment.GetEnvironmentVariable(Invariant) is not null || Environment.ProcessPath is not { } self) return;
        for (var version = 99; version >= 50; version--)
            if (NativeLibrary.TryLoad($"libicuuc.so.{version}", out _)) return;
        setenv(Invariant, "1", 1);
        setenv("DOTNET_SYSTEM_GLOBALIZATION_PREDEFINED_CULTURES_ONLY", "0", 1);
        execv(self, [self, .. args, null]); // returns only when it failed: go on and let .NET say why
    }
}
