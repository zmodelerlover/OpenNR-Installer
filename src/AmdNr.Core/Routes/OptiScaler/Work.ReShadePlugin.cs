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
        if (dir.Length == 0 || !Directory.Exists(dir) || GraphicsDetector.Detect(dir).Width == Route.X86) return null;
        var m = InstalledManifest(dir);
        return ProxyChoicesFor(Preset.OptiScaler).Concat(["d3d11.dll", "dinput8.dll"]).Distinct(StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(n => File.Exists(Path.Combine(dir, n))
                                 && m?.Entries.Any(e => e.Owned && string.Equals(e.Name, n, StringComparison.OrdinalIgnoreCase)) != true
                                 && Identify(Path.Combine(dir, n)).IsReShade);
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
