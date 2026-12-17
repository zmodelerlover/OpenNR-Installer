namespace AmdNr.Core.Tests;

/// <summary>The self-test Linux runs from the command line, here under the Linux rules on Windows' disk: the install, the
/// update, the rename, the repair and the uninstall end with the folder as it was. Links, permissions and /proc are
/// skipped; those are the ones that need the real thing.</summary>
public class LinuxSelfTestTests
{
    [Fact]
    public void TheWholeInstallUnderLinuxRulesEndsWhereItStarted()
    {
        var root = Fixture.Temp("linux-self");
        Directory.CreateDirectory(Path.Combine(root, "proc"));
        var test = new SelfTest(root, _ => { });
        OnLinux.Run(root, test.Run);
        Assert.True(test.Failures == 0, test.Report);
        Assert.Contains("OK    everything is as it was", test.Report);
    }
}

/// <summary>The Linux rules for one piece of a test, with the fake home and /proc it made, and gone after it.</summary>
internal static class OnLinux
{
    public static void Run(string home, Action test) => ExecutionContext.Run(ExecutionContext.Capture()!, _ =>
    {
        Host.UseLinux(Path.Combine(home, "proc"), home);
        LinuxProcesses.Forget();
        test();
    }, null);

    public static string Write(string home, string relative, string text)
    {
        var path = Path.Combine([home, .. relative.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }
}
