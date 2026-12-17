// OpenNR-Installer --self-test: the whole of what the app does to a game, done to one it makes itself in a temporary
// folder -- a Steam library behind the usual link, a game with names in odd case, a Proton prefix -- and compared byte
// for byte with what was there before. No window, no network, nothing outside that folder. It is how this is proved on
// a Linux nobody here has, in under a minute, and it writes a report to send back.

using System.Diagnostics;
using System.Text;

namespace AmdNr.Core;

public sealed partial class SelfTest
{
    /// <summary>What this process is started with by the test itself: hold a file mapped, as a running game does.</summary>
    public const string HoldFlag = "--self-test-hold";

    private readonly string _root;
    private readonly StringBuilder _report = new();
    private readonly Action<string> _say;
    private int _passed, _failed, _skipped;

    private string Home => Path.Combine(_root, "home");
    private string Steam => Path.Combine(Home, ".local", "share", "Steam");
    private string Library => Path.Combine(_root, "Jogos do João & cia");
    private string Game => Path.Combine(Library, "steamapps", "common", "Ação Teste");
    private string Bin => Path.Combine(Game, "bin", "X64");
    private string Exe => Path.Combine(Bin, "ACAO.EXE");
    private string PrefixDir => Path.Combine(Library, "steamapps", "compatdata", "424242", "pfx");

    /// <param name="root">An empty folder of the test's own.</param>
    public SelfTest(string root, Action<string> say)
    {
        _root = root;
        _say = say;
    }

    public int Failures => _failed;
    public string Report => _report.ToString();

    public void Say(string line)
    {
        _report.AppendLine(line);
        _say(line);
    }

    /// <summary>One check: null passes, words say what went wrong.</summary>
    public void Check(string what, Func<string?> test)
    {
        var clock = Stopwatch.StartNew();
        string? why;
        try { why = test(); }
        catch (SkipException e)
        {
            _skipped++;
            Say($"SKIP  {what}: {e.Message}");
            return;
        }
        catch (Exception e) { why = e.ToString(); }
        if (why is null) _passed++;
        else _failed++;
        Say($"{(why is null ? "OK   " : "FAIL ")} {what} ({clock.ElapsedMilliseconds} ms){(why is null ? "" : "\n      " + why.Replace("\n", "\n      "))}");
    }

    public static void Skip(string why) => throw new SkipException(why);
    private sealed class SkipException(string why) : Exception(why);

    public int Finish()
    {
        Say("");
        Say($"{(_failed == 0 ? "RESULT: ALL OK" : "RESULT: FAILED")}  passed {_passed}, failed {_failed}, skipped {_skipped}");
        return _failed == 0 ? 0 : 1;
    }

    /// <summary>The engine's part. The app adds its own (the update, the applications menu) around it.</summary>
    public void Run()
    {
        Host.UseLinux(OperatingSystem.IsWindows() ? Path.Combine(_root, "proc") : null, Home);
        Build();
        var before = Snapshot(_root);
        var (src, pins) = Payload("one");

        Check("finds the game in the second Steam library, once, by its real folder", () =>
        {
            var found = GameScanner.ScanAll();
            return found.Count != 1 ? $"found {found.Count}: {string.Join(", ", found.Select(f => f.InstallPath))}"
                : found[0].InstallPath != Disk.Real(Game) ? $"found {found[0].InstallPath}"
                : found[0] is not { Name: "Ação Teste", AppId: "424242" } ? $"read as {found[0]}" : null;
        });
        Check("finds the prefix of the game", () => LinuxGames.For(Game) is { Prefix: { } p } && p == PrefixDir ? null : $"{LinuxGames.For(Game)}");
        Check("finds the executable and its API with names in another case", () =>
        {
            var seen = GraphicsDetector.Detect(Game, "Ação Teste");
            return !string.Equals(seen.Executable, Exe, CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase) ? $"executable {seen.Executable}" : seen.Recommended != GraphicsApi.D3D12 ? $"API {seen.Recommended}"
                : !seen.Upscalers.Contains("nvngx_dlss.dll") ? "NVNGX_DLSS.DLL not seen" : null;
        });
        Check("the pre-flight has nothing against it", () => Ok(Work.Preflight(Exe, src, Preset.OptiScaler, pins, daniel: false)));
        Running(src, pins);
        Check("installs", () => Ok(Work.Install(Exe, src, Preset.OptiScaler, pins, daniel: false)));
        Check("every file is there, the game's DXGI.dll is in the backup and the kernels for RADV went in", () =>
            Missing("dxgi.dll", "OptiScaler.ini", "OptiScaler/libxess.dll", "OpenSrRuntime.dll", "opensr/radv/a.spv", "OpenNrRrRuntime.dll",
                "opennr-rr/shaders-radv/b.spv", "amd-nr.install.json")
            ?? (File.ReadAllText(Path.Combine(Bin, "dxgi.dll")) != "one OptiScaler.dll" ? "dxgi.dll is not OptiScaler"
                : CaseSensitive && File.Exists(Path.Combine(Bin, "DXGI.dll")) ? "the game's DXGI.dll is still beside ours"
                : GameScanner.InstalledAs(Bin) != RouteFamily.OptiScaler ? "not seen as installed" : null));
        Check("Wine is set to load it, in the game's prefix, for its executable only", () =>
            WineRegistry.Get(File.ReadAllText(Registry), "ACAO.EXE", "dxgi") != WineRegistry.Ours ? File.ReadAllText(Registry)
            : Work.LaunchSetupOf(Exe) is { Need: LaunchNeed.Nothing } ? null : "the page still asks for the launch options");
        Check("installs again over itself", () => Ok(Work.Install(Exe, src, Preset.OptiScaler, pins, daniel: false)));
        var (src2, pins2) = Payload("two");
        Check("updates to another version", () => Ok(Work.Install(Exe, src2, Preset.OptiScaler, pins2, daniel: false))
            ?? (File.ReadAllText(Path.Combine(Bin, "dxgi.dll")) == "two OptiScaler.dll" ? null : "dxgi.dll is the old one"));
        Check("moves to another name (winmm.dll), and the prefix follows", () => Ok(Work.Install(Exe, src2, Preset.OptiScaler, pins2, "winmm.dll", daniel: false))
            ?? (WineRegistry.Get(File.ReadAllText(Registry), "ACAO.EXE", "winmm") != WineRegistry.Ours ? "winmm is not set" : null)
            ?? (WineRegistry.Get(File.ReadAllText(Registry), "ACAO.EXE", "dxgi") is null ? null : "dxgi is still set"));
        Check("repairs: files deleted since come back", () =>
        {
            File.Delete(Path.Combine(Bin, "OpenSrRuntime.dll"));
            Directory.Delete(Path.Combine(Bin, "opensr"), recursive: true);
            return Ok(Work.Install(Exe, src2, Preset.OptiScaler, pins2, "winmm.dll", daniel: false)) ?? Missing("OpenSrRuntime.dll", "opensr/radv/a.spv");
        });
        File.WriteAllText(Path.Combine(Bin, "OptiScaler.log"), "a run\n");
        Check("uninstalls", () => Ok(Work.Uninstall(Exe, Preset.OptiScaler, removeConfig: true)));
        Check("everything is as it was: every byte, name, permission and link", () => Difference(before, Snapshot(_root)));
        OnALinuxDisk(src, pins, before);
    }

    private string Registry => Path.Combine(PrefixDir, "user.reg");
    private bool CaseSensitive => !File.Exists(Path.Combine(Game, "README.TXT"));

    private static string? Ok(Report r) => r.Failed ? r.ToLog("failed") : null;

    private string? Missing(params string[] names) =>
        names.Where(n => !File.Exists(Path.Combine(Bin, n))).ToList() is { Count: > 0 } gone ? $"missing: {string.Join(", ", gone)}" : null;

    // -- The game it makes ---------------------------------------------------------------------------------------------

    private void Build()
    {
        void Write(string path, string text) { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllText(path, text); }
        Directory.CreateDirectory(Path.Combine(Steam, "steamapps", "common"));
        Write(Path.Combine(Steam, "steamapps", "libraryfolders.vdf"),
            $"\"libraryfolders\"\n{{\n\t\"0\"\n\t{{\n\t\t\"path\"\t\t\"{Vdf(Steam)}\"\n\t}}\n\t\"1\"\n\t{{\n\t\t\"path\"\t\t\"{Vdf(Library)}\"\n\t}}\n}}\n");
        Write(Path.Combine(Library, "steamapps", "appmanifest_424242.acf"),
            "\"AppState\"\n{\n\t\"appid\"\t\t\"424242\"\n\t\"name\"\t\t\"Ação Teste\"\n\t\"installdir\"\t\t\"Ação Teste\"\n}\n");
        Directory.CreateDirectory(Bin);
        File.WriteAllBytes(Exe, Executable("d3d12.dll"));
        Write(Path.Combine(Bin, "DXGI.dll"), "the game's own dxgi\n");
        Write(Path.Combine(Bin, "NVNGX_DLSS.DLL"), "the game's own dlss\n");
        Write(Path.Combine(Game, "readme.txt"), "a file with\r\nits own line ends\n");
        Write(Path.Combine(PrefixDir, "user.reg"),
            "WINE REGISTRY Version 2\n;; All keys relative to \\\\User\\\\S-1-5-21-0-0-0-1000\n\n#arch=win64\n\n"
            + "[Software\\\\Wine\\\\DllOverrides] 1700000000\n#time=1da1766e7a2c000\n\"atl100\"=\"native,builtin\"\n\n"
            + "[Volatile Environment] 1700000000\n#time=1da1766e7a2c000\n\"NAME\"=\"Jo\\xe3o\"\n");
        if (OperatingSystem.IsWindows()) return;
        // The way Steam leaves it: ~/.steam/steam is a link, and the game has one of its own that leads out of its folder.
        Directory.CreateDirectory(Path.Combine(Home, ".steam"));
        Directory.CreateSymbolicLink(Path.Combine(Home, ".steam", "steam"), Steam);
        Write(Path.Combine(_root, "outside", "keep.txt"), "not the game's\n");
        Directory.CreateSymbolicLink(Path.Combine(Game, "linked"), Path.Combine(_root, "outside"));
        Disk.SetMode(Path.Combine(Bin, "DXGI.dll"), 0b111_101_000);
    }

    private static string Vdf(string path) => path.Replace(@"\", @"\\");

    /// <summary>A 64-bit PE that imports one DLL, which is all the detection reads.</summary>
    private static byte[] Executable(string import)
    {
        var b = new byte[0x400];
        void U16(int at, int v) => BitConverter.GetBytes((ushort)v).CopyTo(b, at);
        void U32(int at, uint v) => BitConverter.GetBytes(v).CopyTo(b, at);
        U16(0, 0x5a4d); U32(0x3c, 0x80); U32(0x80, 0x4550);
        U16(0x84, Engine.MachineX64); U16(0x86, 1); U16(0x94, 240); U16(0x98, 0x20b);
        U32(0x98 + 108, 16); U32(0x98 + 120, 0x1000); U32(0x98 + 124, 40);
        var section = 0x98 + 240;
        U32(section + 8, 0x200); U32(section + 12, 0x1000); U32(section + 16, 0x200); U32(section + 20, 0x200);
        U32(0x200, 1); U32(0x20c, 0x1040); U32(0x210, 1);
        Encoding.ASCII.GetBytes(import).CopyTo(b, 0x240);
        return b;
    }

    /// <summary>A payload folder of stand-ins, each file holding its own name, and the pins that match it.</summary>
    private (string Dir, PayloadPins Pins) Payload(string tag)
    {
        var dir = Path.Combine(Path.GetDirectoryName(_root)!, Path.GetFileName(_root) + "-payload", tag);
        Dictionary<string, string> Files(params string[] names)
        {
            var made = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var name in names)
            {
                var bytes = Encoding.UTF8.GetBytes(name.EndsWith(".ini") ? $"; {tag}\n[DlssNr]\nNrBackend=auto\n" : $"{tag} {name}");
                var full = Path.Combine(dir, name);
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllBytes(full, bytes);
                made[name] = Engine.Sha(bytes);
            }
            return made;
        }
        return (dir, new PayloadPins
        {
            AddonSha = new string('0', 64), AddonSize = 0, OptiScalerVersion = "0.8.0-opennr", OptiRuntimeName = "runtime.dll", OptiRuntimeVersion = "0.9.0",
            OptiFiles = Files("OptiScaler.dll", "OptiScaler.ini", "OptiScaler/libxess.dll", "OptiScaler/amd_fidelityfx_loader_dx12.dll", "D3D12_OptiScaler/D3D12Core.dll"),
            OpenSr = true, OpenSrVersion = "0.1.3", OpenSrFiles = Files("OpenSrRuntime.dll", "opensr/k.spv", "opensr.radv/a.spv"),
            OpenRr = true, OpenRrVersion = "0.2.1", OpenRrFiles = Files("OpenNrRrRuntime.dll", "opennr-rr.shaders/b.spv", "opennr-rr.shaders-radv/b.spv"),
        });
    }

    // -- Before and after ---------------------------------------------------------------------------------------------

    internal static SortedDictionary<string, string> Snapshot(string root)
    {
        // A disk blind to case may give a file back under the other spelling, which is the same file there.
        var all = new SortedDictionary<string, string>(Directory.Exists(root.ToUpperInvariant()) ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        Walk(new DirectoryInfo(root));
        return all;
        void Walk(DirectoryInfo dir)
        {
            foreach (var e in dir.EnumerateFileSystemInfos())
            {
                var name = Path.GetRelativePath(root, e.FullName);
                var mode = OperatingSystem.IsWindows() || e.LinkTarget is not null ? "" : Convert.ToString((int)File.GetUnixFileMode(e.FullName), 8);
                if (e.LinkTarget is { } to) all[name] = $"link to {to}";
                else if (e is DirectoryInfo sub) { all[name] = $"folder {mode}"; Walk(sub); }
                else all[name] = $"file {mode} {Engine.HashFile(e.FullName)}";
            }
        }
    }

    internal static string? Difference(SortedDictionary<string, string> before, SortedDictionary<string, string> after)
    {
        var lines = before.Where(b => !after.ContainsKey(b.Key)).Select(b => $"gone: {b.Key}")
            .Concat(after.Where(a => !before.ContainsKey(a.Key)).Select(a => $"left behind: {a.Key}"))
            .Concat(before.Where(b => after.TryGetValue(b.Key, out var now) && now != b.Value).Select(b => $"changed: {b.Key}\n  was {b.Value}\n  is  {after[b.Key]}"))
            .ToList();
        return lines.Count == 0 ? null : string.Join("\n", lines);
    }
}
