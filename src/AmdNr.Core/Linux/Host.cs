// Which system's rules apply. The tests and the self-test turn the Linux ones on anywhere and point them at folders
// of their own, so the same code that runs on Linux is what they run.

namespace AmdNr.Core;

public static class Host
{
    private static readonly AsyncLocal<bool?> Pretend = new();
    private static readonly AsyncLocal<string?> FakeProc = new(), FakeHome = new();

    /// <summary>Linux paths, /proc, Proton: everything that is not Windows.</summary>
    public static bool Linux => Pretend.Value ?? !OperatingSystem.IsWindows();

    public static string Proc => FakeProc.Value ?? "/proc";

    /// <summary>The person's home folder, where every launcher keeps its settings.</summary>
    public static string Home => FakeHome.Value ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>The Linux rules from here on in this flow, with a /proc and a home of its own.</summary>
    public static void UseLinux(string? proc = null, string? home = null)
    {
        Pretend.Value = true;
        FakeProc.Value = proc;
        FakeHome.Value = home;
    }
}
