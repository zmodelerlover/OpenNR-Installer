// What Linux adds to an install, an uninstall and the pre-flight: the machine and the game's Proton are looked at, and
// the prefix is set to load OptiScaler (Linux/LinuxSetup.cs).

namespace AmdNr.Core;

public static partial class Work
{
    /// <summary>The names Wine has to take from beside the game: OptiScaler's, and REFramework's when it is in.</summary>
    private static List<string> WineLoads(string dir)
    {
        var dlls = InstalledOptiProxies(InstalledManifest(dir)).Concat(InstalledOptiProxies(InstalledManifest(dir, Route.X86))).Distinct().ToList();
        if (dlls.Count > 0 && File.Exists(Path.Combine(dir, Engine.ReFrameworkManifestName))) dlls.Add("dinput8.dll");
        return dlls;
    }

    /// <summary>The executable the setting is for: the one the install went beside, or the one found there.</summary>
    private static string? WineExe(string gameDir, string dir) =>
        ResolveTarget(gameDir) is var target && File.Exists(target) ? target : DetectedIn(dir).Executable;

    /// <summary>After an install that went well: the game's prefix loads OptiScaler, or the report gives the line that
    /// does. Not being able to is never a failed install.</summary>
    private static Report SetUpWine(Report report, string gameDir, Preset preset)
    {
        if (!Host.Linux || report.Failed || ResolveSource(gameDir) is not { Length: > 0 } dir || WineLoads(dir) is not { Count: > 0 } dlls) return report;
        Forget();
        if (WineExe(gameDir, dir) is not { } exe) return report;
        var setup = LinuxSetup.Install(dir, exe, dlls);
        if (setup.Need == LaunchNeed.Nothing)
            report.Ok($"Nothing to set in the launcher: {(setup.Launcher == LinuxLauncher.Steam ? "Proton" : "the game's Wine prefix")} loads {Joined(dlls)} "
                      + $"from the game's folder. If OptiScaler's menu (Insert) never opens, use this as launch options: {setup.Line}");
        else
            report.Warn($"One step left: {setup.Line} goes in the game's launch options, or Wine loads its own {Joined(dlls)} and OptiScaler never starts."
                        + (setup.Problem is { } why ? $" It could not be set for you: {why}" : ""));
        return report;
    }

    /// <summary>What the game's page shows about starting it: null when nothing of ours is installed there.</summary>
    public static LaunchSetup? LaunchSetupOf(string gameDir) =>
        Host.Linux && ResolveSource(gameDir) is { Length: > 0 } dir && WineLoads(dir) is { Count: > 0 } dlls && WineExe(gameDir, dir) is { } exe
            ? LinuxSetup.Look(dir, exe, dlls) : null;

    /// <summary>The setting goes with the files.</summary>
    private static void UnsetWine(string dir, Report report)
    {
        if (!Host.Linux || WineLoads(dir).Count > 0) return;
        foreach (var problem in LinuxSetup.Uninstall(dir))
            report.Warn($"The setting that loads OptiScaler stays in the game's Wine prefix, where it does nothing by itself: {problem}");
    }

    /// <summary>The machine's driver and card as the app read them, for <see cref="LinuxChecks"/>.</summary>
    public static (string? Driver, bool? Radeon)? Machine { get; set; }

    private static void CheckLinux(string gameDir, GraphicsApi? api, Report report)
    {
        if (!Host.Linux || ResolveSource(gameDir) is not { Length: > 0 } dir || !Directory.Exists(dir)) return;
        LinuxChecks.Machine(report, Machine?.Driver, Machine?.Radeon, LinuxChecks.VulkanDrivers());
        LinuxChecks.Proton(report, LinuxGames.For(dir), (api ?? DetectedIn(dir).OptiApi(true)) == GraphicsApi.D3D12);
        if (DetectedIn(dir).Width == Route.X86)
            report.Warn("This is a 32-bit game, and none was tested on Linux with this version. NR there runs in a 64-bit helper process "
                        + "beside the game, which may not start under Proton. It installs and uninstalls as any other; tell us how it goes.");
    }
}
