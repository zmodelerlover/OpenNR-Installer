// The runtime the add-on runs, picked on the game's page of a ReShade route: NrBackend in amd-nr.ini ([amd-nr]),
// danielblnc or mochizuki, as the add-on's own NR runtime choice writes it. Written once the install has committed,
// into the ini kept beside the add-on (made when there is none), and read back when the page opens. No pick leaves the
// key alone, so the add-on's default stands: mochizuki where it is installed, danielblnc anywhere else.

namespace AmdNr.Core;

public sealed partial class PayloadPins
{
    /// <summary>The runtime picked for the add-on on this game, <see cref="Work.DanielBackend"/> or "mochizuki"; null
    /// where nothing was picked, which leaves amd-nr.ini alone.</summary>
    public string? AddonBackend { get; set; }
}

public static partial class Work
{
    internal const string AddonIni = "amd-nr.ini";

    /// <summary>What amd-nr.ini names danielblnc's runtime by.</summary>
    public const string DanielBackend = "danielblnc";

    /// <summary>The runtime amd-nr.ini in this game's folder names, as the add-on reads it (anything but mochizuki is
    /// danielblnc), or null: no ini, no NrBackend in it, or a route without the add-on.</summary>
    public static string? AddonBackend(string gameDir, Preset preset)
    {
        if (preset.IsOptiScaler() || preset == Preset.FiveM) return null;
        try
        {
            if (InstallFolder(gameDir, preset) is not { } dir || !File.Exists(Path.Combine(dir, AddonIni))) return null;
            var named = Engine.Trim(Engine.GetIni(File.ReadAllText(Path.Combine(dir, AddonIni)), "amd-nr", "NrBackend"));
            return named.Length == 0 ? null
                : named.Equals(MochizukiBackend, StringComparison.OrdinalIgnoreCase) ? MochizukiBackend : DanielBackend;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>After an install: the runtime picked goes into amd-nr.ini. mochizuki only when it went in.</summary>
    private static void WriteAddonBackend(string dir, PayloadPins pins, bool mochizuki, Report report)
    {
        if (pins.AddonBackend is not { } backend || backend == MochizukiBackend && !mochizuki
            || backend is not (DanielBackend or MochizukiBackend)) return;
        var ini = Path.Combine(dir, AddonIni);
        try
        {
            var before = File.Exists(ini) ? File.ReadAllText(ini) : "";
            var after = Engine.SetIni(before, "amd-nr", "NrBackend", backend);
            if (after != before) File.WriteAllText(ini, after);
            report.Info($"{AddonIni} runs {backend} (NrBackend={backend}) from the next start of the game; "
                        + "NR runtime in the add-on's panel switches it.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            report.Warn($"{AddonIni} could not be updated with the runtime picked: {e.Message}");
        }
    }
}
