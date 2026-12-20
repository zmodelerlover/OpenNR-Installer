// What the app does from a terminal, on Linux: --version, and --self-test [report file], which runs the engine's
// self-test (AmdNr.Core.SelfTest) and then the parts that are the app's own -- replacing itself and the applications
// menu -- in a temporary folder. It ends by saying what this machine looks like to the app: the card, the drivers,
// the games found. No window is opened and nothing is sent.

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using AmdNr.Core;

namespace AmdNr.App;

internal static class SelfTestRun
{
    public static bool Handles(string[] args) => args.Length > 0 && args[0] is "--version" or "--self-test" or SelfTest.HoldFlag or "--help";

    public static int Run(string[] args)
    {
        switch (args[0])
        {
            case "--version":
                Console.WriteLine($"OpenNR Installer {App.Version}");
                return 0;
            case "--help":
                Console.WriteLine("OpenNR Installer\n  (nothing)                 opens the app\n  --version\n  --self-test [report.txt]  tests installing on this system, in a temporary folder");
                return 0;
            case SelfTest.HoldFlag:
                return SelfTest.Hold(args[1]);
        }
        var root = Directory.CreateTempSubdirectory("opennr-selftest-").FullName;
        // Before anything asks where the data goes: the person's own settings and menu are not this test's.
        Environment.SetEnvironmentVariable("AMDNR_HOME", Path.Combine(root, "data"));
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", Path.Combine(root, "share"));
        var report = Path.GetFullPath(args.Length > 1 ? args[1] : "opennr-selftest.txt");
        var test = new SelfTest(Directory.CreateDirectory(Path.Combine(root, "game")).FullName, Console.WriteLine);
        var clock = Stopwatch.StartNew();
        int result;
        try
        {
            test.Say($"OpenNR Installer {App.Version} self-test, {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
            Machine(test);
            test.Say("");
            ExecutionContext.Run(ExecutionContext.Capture()!, _ => test.Run(), null);
            Update(test, Path.Combine(root, "app"));
            Menu(test, Path.Combine(root, "share"));
            Games(test);
            test.Say($"{clock.Elapsed.TotalSeconds:0.0} s");
            result = test.Finish();
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.WriteLine($"left in {root}: {e.Message}"); }
        }
        try
        {
            File.WriteAllText(report, test.Report);
            Console.WriteLine($"report: {report}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Console.WriteLine($"the report could not be written: {e.Message}"); }
        return result;
    }

    /// <summary>The app replacing itself, with copies of itself: a good download, one that does not start, a bad
    /// signature and a folder it cannot write to.</summary>
    private static void Update(SelfTest test, string dir)
    {
        Directory.CreateDirectory(dir);
        var app = Path.Combine(dir, "OpenNR-Installer");
        test.Check("self-update: the new file is tried, swapped in and runs, and the old one is swept", () =>
        {
            File.Copy(Environment.ProcessPath!, app);
            var staged = AppUpdater.Staged(app);
            File.Copy(app, staged);
            AppUpdater.CheckRuns(staged);
            var parked = AppUpdater.Swap(app, staged);
            AppUpdater.CheckRuns(app);
            AppUpdater.SweepOld(app);
            return File.Exists(parked) || File.Exists(staged) || !File.Exists(app) ? "files left: " + string.Join(", ", Directory.GetFiles(dir)) : null;
        });
        test.Check("self-update: a download that does not start replaces nothing", () =>
        {
            var staged = AppUpdater.Staged(app);
            File.WriteAllText(staged, "not a program");
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(staged, (UnixFileMode)0b111_101_101);
            try { AppUpdater.CheckRuns(staged); }
            catch (InstallException) { return File.Exists(app) && !File.Exists(staged) ? null : "the download is still there"; }
            return "it was taken for good";
        });
        test.Check("self-update: the sums count only with the right signature", () =>
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var sums = Encoding.UTF8.GetBytes("a sum");
            var signature = Convert.ToBase64String(key.SignData(sums, HashAlgorithmName.SHA256));
            var mine = Convert.ToBase64String(key.ExportSubjectPublicKeyInfo());
            return !AppUpdater.VerifySums(sums, signature, mine) ? "a good signature is refused"
                : AppUpdater.VerifySums(sums, signature) ? "another key's signature is accepted" : null;
        });
        test.Check("self-update: a folder of the system's is refused before downloading", () =>
        {
            if (Environment.IsPrivilegedProcess) SelfTest.Skip("running as root");
            try { AppUpdater.Staged("/usr/bin/OpenNR-Installer"); }
            catch (InstallException) { return null; }
            return "not refused";
        });
    }

    private static void Menu(SelfTest test, string share) => test.Check("the applications menu: added, starts the copy, and removed whole", () =>
    {
        var before = Directory.Exists(share) ? Directory.GetFiles(share, "*", SearchOption.AllDirectories).Length : 0;
        AppMenu.Add();
        var entry = Path.Combine(share, "applications", "opennr-installer.desktop");
        var exec = File.ReadLines(entry).FirstOrDefault(l => l.StartsWith("Exec=", StringComparison.Ordinal))?[5..].Trim('"');
        if (exec is null || !File.Exists(exec)) return $"Exec is {exec}";
        AppUpdater.CheckRuns(exec);
        AppMenu.Remove();
        var left = Directory.GetFiles(share, "*", SearchOption.AllDirectories).Where(f => !f.EndsWith(".cache", StringComparison.Ordinal)).ToList();
        return left.Count > before ? "left: " + string.Join(", ", left) : null;
    });

    private static void Machine(SelfTest test)
    {
        static string? First(string file, string start)
        {
            try { return File.ReadLines(file).FirstOrDefault(l => l.StartsWith(start, StringComparison.Ordinal)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        }
        var state = GpuService.Read();
        test.Say($"system   {First("/etc/os-release", "PRETTY_NAME=")?[12..].Trim('"') ?? Environment.OSVersion.VersionString}, kernel {Environment.OSVersion.Version}");
        test.Say($"session  {Environment.GetEnvironmentVariable("XDG_SESSION_TYPE")} {Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP")}{(Environment.IsPrivilegedProcess ? ", as root" : "")}");
        test.Say($"card     {state.Gpu} (RX 9000 {state.Rdna4}, RX 7000 {state.Rx7000}, RX 6000 {state.Rx6000Card}), driver {state.Driver}");
        test.Say($"vulkan   {(LinuxChecks.VulkanDrivers() is { } drivers ? string.Join(", ", drivers) : "no driver folder found")}");
        test.Say($"temp     {Mounts.Of(Path.GetTempPath())}");
        var said = new Report();
        LinuxChecks.Machine(said, state.Driver, state.Gpu == "unknown" ? null : state.LooksLikeRadeon, LinuxChecks.VulkanDrivers());
        foreach (var (_, text) in said.Lines) test.Say($"note     {text}");
    }

    /// <summary>The person's own libraries, read only.</summary>
    private static void Games(SelfTest test)
    {
        test.Say("");
        var games = LinuxGames.All();
        test.Say($"games found on this machine: {games.Count}");
        foreach (var g in games.Take(60))
            test.Say($"  {g.Launcher,-8} {g.Game.Name} | {g.Game.InstallPath} | prefix {(g.Prefix is null ? "none yet" : LinuxChecks.HasInterop(g.Prefix) switch { true => "new enough", false => "Proton too old", _ => "no vkd3d-proton" })}"
                     + (Mounts.Of(g.Game.InstallPath) is { } m ? $" | {m.Type}{(m.ReadOnly ? ", read-only" : "")}" : ""));
    }
}
