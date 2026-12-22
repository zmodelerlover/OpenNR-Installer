// A ReShade the player put beside the game under a proxy name (dxgi.dll, d3d12.dll...) next to our OptiScaler: as
// d3d12.dll it flickers and costs frame rate, and as OptiScaler's own name it stops loading. OptiScaler loads ReShade
// itself from ReShade64.dll beside the game's exe with [Plugins] LoadReShade=true (Util::ReShadePath and Config.cpp
// in the fork), 64-bit only. When the player says yes (the sheet asks), the install copies it there, takes the proxy to
// the backup, and sets the key; uninstall brings the proxy back from the backup, takes ReShade64.dll out and gives the
// key back to auto while it still says true. Only a file whose version resource says ReShade is moved, and an
// ReShade64.dll already here that is another file is never replaced.

namespace AmdNr.Core;

public sealed partial class PayloadPins
{
    /// <summary>The player said yes to handing the ReShade beside the game to OptiScaler as ReShade64.dll.</summary>
    public bool MoveReShade { get; set; }

    /// <summary>Every name the OptiScaler wiki gives for this game, best first (<see cref="ApiDatabase.OptiScalerNames"/>).</summary>
    public IReadOnlyList<string> WikiNames { get; set; } = [];
}

public static partial class Work
{
    public const string ReShadePlugin = "ReShade64.dll";

    /// <summary>The ReShade beside a 64-bit game under a name it loads as a proxy, that no install of ours put there:
    /// what the install can hand to OptiScaler. Null when there is none, or it cannot be told from its version
    /// resource.</summary>
    public static string? ReShadeToMove(string gameDir)
    {
        var dir = ResolveSource(gameDir);
        if (dir.Length == 0 || !Directory.Exists(dir) || DetectedIn(dir).Width == Route.X86) return null;
        var m = InstalledManifest(dir);
        return ProxyChoicesFor(Preset.OptiScaler).Concat(["d3d11.dll", "dinput8.dll"]).Distinct(StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(n => File.Exists(Path.Combine(dir, n))
                                 && m?.Entries.Any(e => e.Owned && string.Equals(e.Name, n, StringComparison.OrdinalIgnoreCase)) != true
                                 && Identify(Path.Combine(dir, n)).IsReShade);
    }

    /// <summary>A ReShade whose file has no version information, known by the ReShadeVersion every ReShade exports. No
    /// add-on and no other proxy exports it; that they mention ReShade in their text says nothing.</summary>
    internal static bool IsUnversionedReShade(string path) =>
        File.Exists(path) && Identify(path).Product is null && PeImports.Exports(path, "ReShadeVersion");

    /// <summary>Whether a ReShade is here under a name OptiScaler goes in as. No OptiScaler install writes one there, so
    /// over a file one wrote it is the player's.</summary>
    private static bool IsAReShade(string dir, string name) =>
        ProxyChoicesFor(Preset.OptiScaler).Contains(name, StringComparer.OrdinalIgnoreCase) && Disk.At(dir, name) is var path
        && (IsUnversionedReShade(path) || File.Exists(path) && Identify(path).IsReShade);

    /// <summary>The name OptiScaler goes in as: the one asked for, and the one it gets beside a ReShade there.</summary>
    private static (string Asked, string Name) OptiName(string dir, PayloadPins pins, string? proxy, string? suggested, GraphicsApi? api,
        Manifest? m, Report report)
    {
        var detected = DetectedIn(dir);
        var x86 = detected.Width == Route.X86;
        var asked = x86 ? OptiX86Proxy(X86Api(detected, api, pins.OptiScalerVersion))
            : OptiProxyFor(proxy, m, suggested, OptiRunsEverywhere(pins.OptiScalerVersion) ? api : null);
        return (asked, AroundReShade(dir, asked, m, x86, api, pins.WikiNames, report));
    }

    /// <summary>The refusal an OptiScaler install here ends in for its name, or null: asked before an install takes an
    /// earlier one out, so a refused one leaves that as it was.</summary>
    private static Report? NameRefused(string gameDir, Preset preset, PayloadPins pins, string? proxy, string? suggested, GraphicsApi? api)
    {
        if (!preset.IsOptiScaler() || ResolveSource(gameDir) is not { Length: > 0 } dir || !Directory.Exists(dir)) return null;
        var report = new Report();
        OptiName(dir, pins, proxy, suggested, api, InstalledManifest(dir, DetectedIn(dir).Width == Route.X86 ? Route.X86 : Route.X64), report);
        if (!report.Failed) return null;
        report.Info("Nothing was written: fix the problem above and run it again.");
        return report;
    }

    /// <summary>The file that has this name once what an install takes out first is out, or null: the other route's
    /// install, or one cut off in the middle, gives back what it displaced.</summary>
    private static string? AfterSwitch(string dir, string name, Manifest? m, Preset preset = Preset.OptiScaler)
    {
        var here = Disk.HasFile(dir, name) ? Disk.At(dir, name) : null;
        if (m is null || m.State == "installed" && !OtherRouteInstalled(m, dir, preset)
            || m.Entries.Find(e => e.Owned && string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)) is not { } entry
            || here is not null && Engine.HashFile(here) != entry.Hash) return here;
        return entry.Backup.Length > 0 && Path.Combine(dir, entry.Backup) is var backup && File.Exists(backup) ? backup : null;
    }

    /// <summary>The one name OptiScaler works under in this game, or null when any does: a 32-bit game has the proxy of its
    /// API, and the OpenGL and D3D9 hooks go in only as those APIs' own DLL (dllmain.cpp in the fork).</summary>
    private static string? OnlyName(string name, bool x86, GraphicsApi? api) =>
        x86 || api is null && name is "opengl32.dll" or "d3d9.dll" ? name
        : api is GraphicsApi.OpenGL or GraphicsApi.D3D9 ? OptiProxyForApi(api) : null;

    /// <summary>Whether no name but the one it has would work for OptiScaler in such a game (<see cref="OnlyName"/>).</summary>
    public static bool OneNameOnly(bool x86, GraphicsApi? api) => OnlyName("", x86, api) is not null;

    /// <summary>The name OptiScaler goes in as when <paramref name="name"/> is a ReShade without version information,
    /// which is the player's and stays: the next free one the OptiScaler wiki gives for the game, or the one an install
    /// here already has, or a free one the game imports, or any other free one, with a warning, since nothing says the game loads it. A graphics API's own name is taken only
    /// when it is imported, and after the others. With none left, or where OptiScaler works under one name only
    /// (<see cref="OnlyName"/>) and it is this one, the install is refused.</summary>
    internal static string AroundReShade(string dir, string name, Manifest? m, bool x86, GraphicsApi? api, IReadOnlyList<string> wiki, Report report)
    {
        bool ReShadeAt(string n) => AfterSwitch(dir, n, m) is { } file && IsUnversionedReShade(file);
        if (!ReShadeAt(name)) return name;
        var back = AfterSwitch(dir, name, m) != Disk.At(dir, name);
        var whose = back ? $"The {name} that comes back from the backup when the install here is taken out" : $"{name} here";
        static bool OfAnApi(string n) => n is "dxgi.dll" or "d3d12.dll" or "d3d9.dll" or "opengl32.dll";
        var imports = DetectedIn(dir).Executable is { } exe ? PeImports.ReadWithNeighbours(exe) : [];
        var installed = InstalledOptiProxies(m).ToList();
        var given = wiki.Select(n => ProxyChoicesFor(Preset.OptiScaler).FirstOrDefault(c => c.Equals(n, StringComparison.OrdinalIgnoreCase)))
            .OfType<string>().Where(n => installed.Contains(n) || AfterSwitch(dir, n, m) is null).ToList();
        var only = OnlyName(name, x86, api);
        var other = (only is not null ? [only] : given.Concat(installed)
            .Concat(ProxyChoicesFor(Preset.OptiScaler)
                .Where(n => AfterSwitch(dir, n, m) is null && (!OfAnApi(n) || imports.Contains(n)))
                .OrderBy(n => !imports.Contains(n) ? 2 : OfAnApi(n) ? 1 : 0)))
            .FirstOrDefault(n => n != name && !ReShadeAt(n));
        if (other is null)
            report.Err($"{whose} is a ReShade with no version information, and OptiScaler has no other name to go in as: "
                       + (only is null ? "every other one is taken. "
                          : $"in {(x86 ? "a 32-bit" : only == "d3d9.dll" ? "a D3D9" : "an OpenGL")} game it takes only {only}. ")
                       + (back ? $"Nothing was changed. To switch, uninstall what is here first, then move {name} out of the game folder yourself."
                          : $"This ReShade is not touched: move {name} out of the game folder yourself to install OptiScaler."));
        else
            report.Info($"{whose} is a ReShade with no version information. It stays as it is, and OptiScaler goes in as {other}.");
        if (other is not null && only is null && !given.Contains(other) && !imports.Contains(other))
            report.Warn($"Nothing in the game's files says it loads {other}. If Insert does not open OptiScaler's menu in the game, it does not: "
                        + $"pick another name under \"OptiScaler loads as\" and install again, or move your ReShade out of {name} yourself.");
        return other ?? name;
    }

    private static string ManualReShade(string from) =>
        $"ReShade is here as {from}. To keep it with OptiScaler, put a copy of it beside the game as {ReShadePlugin} and set "
        + $"LoadReShade=true under [Plugins] in {OptiScalerIni}. Not as d3d12.dll: there it flickers and costs frame rate.";

    /// <summary>What the pre-flight says about a ReShade here.</summary>
    private static void CheckReShadePlugin(string dir, PayloadPins pins, Report report)
    {
        if (ReShadeToMove(dir) is not { } from) return;
        if (!pins.MoveReShade) report.Info(ManualReShade(from) + " Install offers to do it.");
        else if (DifferentPlugin(dir, from)) report.Warn(DifferentPluginText(from));
        else report.Info($"ReShade ({from}) goes in as {ReShadePlugin} for OptiScaler to load (LoadReShade=true under [Plugins]); "
                         + $"uninstall puts it back as {from}.");
    }

    private static bool DifferentPlugin(string dir, string from) =>
        File.Exists(Path.Combine(dir, ReShadePlugin)) && Engine.HashFile(Path.Combine(dir, ReShadePlugin)) != Engine.HashFile(Path.Combine(dir, from));

    private static string DifferentPluginText(string from) =>
        $"ReShade is here as {from}, and another {ReShadePlugin} is beside the game already: nothing is moved. Keep one of them "
        + $"as {ReShadePlugin} and set LoadReShade=true under [Plugins] in {OptiScalerIni}.";

    /// <summary>The ReShade handed to OptiScaler when the player said yes, and the ini about to be written with the key
    /// while an earlier install's ReShade64.dll is here. The name it leaves, to go to the backup when that is not the
    /// one OptiScaler takes; null otherwise.</summary>
    private static string? AddReShadePlugin(SortedDictionary<string, Blob> files, string dir, string proxyName, PayloadPins pins,
        bool x86, string iniName, Manifest? manifest, Report report)
    {
        if (x86) return null;
        var on = manifest?.Entries.Any(e => e.Name == ReShadePlugin) == true && File.Exists(Path.Combine(dir, ReShadePlugin));
        string? leaves = null;
        if (pins.MoveReShade && ReShadeToMove(dir) is { } from)
        {
            if (DifferentPlugin(dir, from)) report.Warn(DifferentPluginText(from));
            else
            {
                files[ReShadePlugin] = File.ReadAllBytes(Path.Combine(dir, from));
                (on, leaves) = (true, string.Equals(from, proxyName, StringComparison.OrdinalIgnoreCase) ? null : from);
                report.Info($"ReShade ({from}) goes in as {ReShadePlugin} and OptiScaler loads it (LoadReShade=true under "
                            + $"[Plugins]); uninstall puts it back as {from}.");
            }
        }
        if (on && files.TryGetValue(iniName, out var ini))
            files[iniName] = System.Text.Encoding.UTF8.GetBytes(ReShadeIni(System.Text.Encoding.UTF8.GetString(ini.ToArray()), true));
        return leaves;
    }

    /// <summary>LoadReShade=true under [Plugins], or back to auto while it still says true.</summary>
    private static string ReShadeIni(string text, bool on) =>
        on ? Engine.SetIni(text, "Plugins", "LoadReShade", "true")
        : string.Equals(Engine.Trim(Engine.GetIni(text, "Plugins", "LoadReShade")), "true", StringComparison.OrdinalIgnoreCase)
            ? Engine.SetIni(text, "Plugins", "LoadReShade", "auto")
            : text;

    /// <summary>An OptiScaler.ini kept here after an install with ReShade64.dll, or an uninstall that took it out.</summary>
    private static void PointIniAtReShade(string dir, bool on, Report report)
    {
        var ini = Path.Combine(dir, OptiScalerIni);
        try
        {
            if (!File.Exists(ini)) return;
            var before = File.ReadAllText(ini);
            var after = ReShadeIni(before, on);
            if (after == before) return;
            File.WriteAllText(ini, after);
            if (!on) report.Info($"{OptiScalerIni} no longer loads ReShade (LoadReShade is back to auto).");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            report.Warn($"{OptiScalerIni} could not be updated for ReShade: {e.Message}");
        }
    }
}
