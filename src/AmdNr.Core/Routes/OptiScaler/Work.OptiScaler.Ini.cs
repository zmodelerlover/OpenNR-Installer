// What the OptiScaler route writes into a fresh OptiScaler.ini, and which lmxxf files it carries: mochizuki as the NR
// runtime on an RX 9000 card from 0.5.2 on (lmxxf there with an upscaler before), danielblnc anywhere else, NR
// without upscaling from 0.5.0 on, and
// the game as the only process to hook where a launcher beside it loads OptiScaler first.

namespace AmdNr.Core;

public static partial class Work
{
    /// <summary>Whether this OptiScaler carries lmxxf with the kernels of both RX 9000 series (9070 and 9060).</summary>
    private static bool LmxxfEverywhere(PayloadPins pins) =>
        pins.OptiFiles.ContainsKey(LmxxfRuntimeName)
        && pins.OptiFiles.Keys.Any(k => k.StartsWith("lmxxf-modules-gfx1200/", StringComparison.Ordinal));

    /// <summary>On an RX 9000 card, the one mochizuki goes in on, a fresh OptiScaler.ini runs lmxxf. Where lmxxf cannot
    /// run at all -- its weights left out on a card known not to be RDNA4 (<see cref="LmxxfWeighted"/>) -- a package's
    /// ini that names lmxxf runs danielblnc instead: 0.4.9's did, and an RX 7900 XT got a runtime it cannot run.
    /// Anywhere else the package's choice stands.</summary>
    private static byte[] RunsLmxxf(byte[] ini, bool wanted, bool cannotRun)
    {
        var text = System.Text.Encoding.UTF8.GetString(ini);
        if (wanted) return System.Text.Encoding.UTF8.GetBytes(Engine.SetIni(text, "DlssNr", "NrBackend", "lmxxf"));
        return cannotRun && Engine.Trim(Engine.GetIni(text, "DlssNr", "NrBackend")) == "lmxxf"
            ? System.Text.Encoding.UTF8.GetBytes(Engine.SetIni(text, "DlssNr", "NrBackend", "daniel"))
            : ini;
    }

    /// <summary>From 0.5.2 on, on the RX 9000 card mochizuki goes in on, a fresh OptiScaler.ini runs mochizuki.</summary>
    private static byte[] RunsMochizuki(byte[] ini, bool wanted) =>
        wanted
            ? System.Text.Encoding.UTF8.GetBytes(
                Engine.SetIni(System.Text.Encoding.UTF8.GetString(ini), "DlssNr", "NrBackend", MochizukiBackend))
            : ini;

    /// <summary>Whether lmxxf's weights are in this install: they are left out on a card lmxxf does not run on
    /// (<see cref="PayloadManifest.WithoutLmxxf"/>).</summary>
    private static bool LmxxfWeighted(PayloadPins pins) =>
        pins.OptiFiles.Keys.Any(k => k.StartsWith(LmxxfWeightsFolder, StringComparison.Ordinal));

    private const string LmxxfWeightsFolder = "native-game-tiled-assets/";

    /// <summary>From OptiScaler 0.5.0 on, a fresh OptiScaler.ini of a game with no DLSS, FSR or XeSS of its own runs
    /// the network on the finished frame, the only place it can run there. A game with one keeps it off: players
    /// found it on in every game and took it for the default to turn off.</summary>
    private static byte[] WithoutUpscaler(byte[] ini, bool everywhere) =>
        everywhere
            ? System.Text.Encoding.UTF8.GetBytes(
                Engine.SetIni(System.Text.Encoding.UTF8.GetString(ini), "DlssNr", "PresentWithoutUpscaler", "true"))
            : ini;

    /// <summary>The runtime a fresh OptiScaler.ini runs when danielblnc's is left out; null leaves it as it is.</summary>
    private static byte[] WithBackend(byte[] ini, string? backend) =>
        backend is null
            ? ini
            : System.Text.Encoding.UTF8.GetBytes(Engine.SetIni(System.Text.Encoding.UTF8.GetString(ini), "DlssNr", "NrBackend", backend));

    private static byte[] OnlyInTheGame(string dir, byte[] ini, Report report)
    {
        if (LauncherBeside(dir) is not { } l) return ini;
        report.Info($"{OptiScalerIni} names {l.Game} as the only process to hook: {l.Launcher} loads OptiScaler first.");
        var text = System.Text.Encoding.UTF8.GetString(ini);
        return System.Text.Encoding.UTF8.GetBytes(Engine.SetIni(text, "ProcessFilter", "TargetProcessName", l.Game));
    }

    /// <summary>On Linux only mochizuki runs and lmxxf and danielblnc are not installed: a kept ini that names another says so.</summary>
    private static void WarnKeptNrOnLinux(string dir, bool iniWritten, Report report)
    {
        if (!OperatingSystem.IsLinux() || iniWritten || KeptIniNames(dir) is not { } named || named is "off" or MochizukiBackend) return;
        report.Warn($"The {OptiScalerIni} kept here names {(named.Length > 0 ? named : "auto")} as the NR runtime, which does not run on Linux "
                    + $"and is not installed: pick mochizuki under NR runtime in OptiScaler's Neural tab, or delete {OptiScalerIni} and install again.");
    }

    /// <summary>The NR runtime the OptiScaler.ini kept here names, or null. Read after the install has committed, so a
    /// file that cannot be read now is only not said about, never a failed install.</summary>
    private static string? KeptIniNames(string dir)
    {
        try { return Engine.Trim(Engine.GetIni(File.ReadAllText(Path.Combine(dir, OptiScalerIni)), "DlssNr", "NrBackend")); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
