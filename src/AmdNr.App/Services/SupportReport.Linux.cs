// What only Linux has to say in a problem report: the distro and the Vulkan drivers, the disk the game is on, the
// launcher and the Proton it runs with, whether that Proton loads OptiScaler, and Proton's own log when there is one.

using System.IO.Compression;
using System.Text;
using AmdNr.Core;

namespace AmdNr.App;

public static partial class SupportReport
{
    private static void Linux(ZipArchive zip, GameCard? card, string? installFolder)
    {
        var o = new StringBuilder();
        void Line(string what, string? says) => o.AppendLine($"{what,-16}{says ?? "-"}");
        foreach (var file in new[] { "/etc/os-release", "/proc/version" })
            try { o.AppendLine(File.ReadAllText(file).TrimEnd()); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        o.AppendLine();
        Line("session", $"{Environment.GetEnvironmentVariable("XDG_SESSION_TYPE")} {Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP")}");
        Line("vulkan drivers", LinuxChecks.VulkanDrivers() is { } drivers ? string.Join(", ", drivers) : null);
        Line("data disk", $"{Mounts.Of(AppPaths.Root)}");
        Line("steam", string.Join(", ", LinuxGames.SteamRoots()));
        if (installFolder is { Length: > 0 })
        {
            var dir = File.Exists(installFolder) ? Path.GetDirectoryName(installFolder)! : installFolder;
            Line("game disk", $"{Mounts.Of(Disk.Real(dir))}");
            var game = LinuxGames.For(dir);
            Line("launcher", $"{game?.Launcher}");
            Line("prefix", game?.Prefix);
            if (game?.Prefix is { } prefix)
            {
                Line("interop", LinuxChecks.HasInterop(prefix)?.ToString());
                foreach (var name in new[] { "version", "config_info" })
                {
                    var file = Path.Combine(Path.GetDirectoryName(prefix) ?? "", name);
                    if (File.Exists(file)) Copy(zip, new FileInfo(file), $"proton/{name}");
                }
            }
            Line("launch", $"{Work.LaunchSetupOf(installFolder)}");
            Line("running", string.Join(", ", LinuxProcesses.All().Select(p => $"{p.Name} ({p.Pid})")));
        }
        Text(zip, "linux.txt", o.ToString());
        // PROTON_LOG=1 writes it in the home folder, by the game's Steam number.
        if (card?.Entry.AppId is { Length: > 0 } id && new FileInfo(Path.Combine(Host.Home, $"steam-{id}.log")) is { Exists: true } log)
            Copy(zip, log, $"proton/{log.Name}");
    }
}
