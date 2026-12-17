// What a Linux machine needs for the modules to run, said in the pre-flight. None of it stops an install: the files are
// right either way, and the person may be about to update Mesa or pick another Proton. What cannot be read is not said.

using System.Text.RegularExpressions;

namespace AmdNr.Core;

public static partial class LinuxChecks
{
    /// <summary>The oldest Mesa anybody ran the modules on.</summary>
    public static readonly Version MesaTested = new(26, 2);

    /// <summary>The Vulkan drivers installed, by the names of their files ("radeon_icd.x86_64.json"), or null when there
    /// is no folder to read (NixOS keeps them elsewhere).</summary>
    public static IReadOnlyList<string>? VulkanDrivers(IEnumerable<string>? folders = null)
    {
        var files = new List<string>();
        var any = false;
        foreach (var dir in folders ?? ["/usr/share/vulkan/icd.d", "/etc/vulkan/icd.d", "/usr/local/share/vulkan/icd.d",
                     "/run/opengl-driver/share/vulkan/icd.d", "/usr/lib/x86_64-linux-gnu/GL/vulkan/icd.d"])
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                any = true;
                files.AddRange(Directory.EnumerateFiles(dir, "*.json").Select(f => Path.GetFileName(f)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return any ? files : null;
    }

    [GeneratedRegex(@"(?:Mesa )?(\d+)\.(\d+)", RegexOptions.None, 2000)]
    private static partial Regex MesaNumber();

    /// <param name="driver">The driver as the machine page shows it: "Mesa 26.3.1-arch3.5", or the kernel when Mesa could
    /// not be read.</param>
    /// <param name="radeon">Whether the card is AMD's; null when that is not known.</param>
    public static void Machine(Report report, string? driver, bool? radeon, IReadOnlyList<string>? drivers)
    {
        if (radeon == false)
        {
            report.Warn("No AMD Radeon was found on this machine: OpenRR, OpenSR, OpenFG and NR run on Radeon cards only.");
            return;
        }
        if (drivers is not null && !drivers.Any(d => d.Contains("radeon", StringComparison.OrdinalIgnoreCase)))
        {
            report.Warn("Mesa's Vulkan driver for Radeon (RADV) is not installed, and nothing here runs without it. Install "
                        + "vulkan-radeon (Arch, CachyOS, openSUSE: libvulkan_radeon) or mesa-vulkan-drivers (Fedora, Debian, Ubuntu), and restart.");
            return;
        }
        if (driver?.StartsWith("Mesa", StringComparison.Ordinal) == true && MesaNumber().Match(driver) is { Success: true } m
            && new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)) < MesaTested)
            report.Warn($"{driver} is older than {MesaTested}, the oldest these modules were tested on. If one of them refuses to start, "
                        + "update Mesa first.");
    }

    /// <summary>The id of ID3D12DXVKInteropDevice1 as it sits in a DLL: the door OpenRR, OpenSR and OpenFG go through. A
    /// vkd3d-proton that has it in is new enough, whatever its Proton is called.</summary>
    internal static readonly byte[] Interop = new Guid("902d8115-59eb-4406-9518-fe00f991ee65").ToByteArray();

    /// <summary>Whether the vkd3d-proton in this prefix has the interop, or null when it is not there to read (the game was
    /// never started, or runs without Proton).</summary>
    public static bool? HasInterop(string prefix)
    {
        var system = Path.Combine(prefix, "drive_c", "windows", "system32");
        var dlls = new[] { "d3d12core.dll", "d3d12.dll" }.Select(n => Path.Combine(system, n)).Where(File.Exists).ToList();
        if (dlls.Count == 0) return null;
        try { return dlls.Any(d => Engine.ScanFile(d, b => b.IndexOf(Interop) >= 0, Interop.Length)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>What the game's Proton means for an install: too old for the modules, or not there yet.</summary>
    public static void Proton(Report report, LinuxGame? game, bool d3d12)
    {
        if (!d3d12 || game is null) return;
        if (game.Prefix is null)
        {
            if (game.Launcher == LinuxLauncher.Steam)
                report.Info("This game was not started with Proton yet. Pick Proton Experimental or GE-Proton 11 for it in Steam: "
                            + "Properties, Compatibility.");
            return;
        }
        if (HasInterop(game.Prefix) == false)
            report.Warn($"The Proton this game last ran with{Version(game.Prefix)} is too old for OpenRR, OpenSR and OpenFG: they refuse to start on "
                        + "it. Pick Proton Experimental or GE-Proton 11 for the game and start it once.");
    }

    /// <summary>" (9.0-200)": the first line of the version file beside a Proton prefix.</summary>
    private static string Version(string prefix)
    {
        try
        {
            var file = Path.Combine(Path.GetDirectoryName(prefix) ?? "", "version");
            return File.Exists(file) && File.ReadLines(file).FirstOrDefault()?.Trim() is { Length: > 0 } v ? $" ({v})" : "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }
}
