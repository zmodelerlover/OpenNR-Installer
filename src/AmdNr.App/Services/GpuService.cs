// What the machine says about itself. This exists because "nothing happens in game" is nearly always
// one of two things -- not a Radeon, or no HIP 7 -- and both are answerable here instead of in a
// support thread.
//
// The adapters come from DXGI, the same list a game's renderer picks from. WMI was used before: it
// is a second or more on a cold start, it ran on the thread that draws the window, and the library
// that reaches it cannot be trimmed out of a single-file executable safely. DXGI answers in
// milliseconds, lists only adapters that are actually there -- not ones left behind in the registry
// by a card that was swapped out -- and reports the driver's own version.

using System.Runtime.InteropServices;

namespace AmdNr.App;

/// <param name="Rdna4">Whether the card is RDNA4 (RX 9000 series), which the mochizuki runtime needs:
/// null when no adapter could be read, so nobody is told their card cannot do what it can.</param>
/// <param name="Rx7000">Whether the card is an RX 7000 (Work.IsRx7000), where mochizuki's RX 7000 network is offered,
/// experimental and off unless ticked: null as <paramref name="Rdna4"/> is.</param>
/// <param name="Rx6000">Whether the card is an RX 6000 (Work.IsRx6000), where mochizuki's RX 6000 network is offered the
/// same way: null as <paramref name="Rdna4"/> is.</param>
/// <param name="Rx6000Card">Whether it is an RX 6000 graphics card (Work.IsRx6000Card), not an RDNA2 APU: where HexNeural is
/// offered. Null as <paramref name="Rdna4"/> is.</param>
public sealed record SystemState(string Gpu, string Driver, bool Hip7, bool LooksLikeRadeon, bool? Rdna4 = null, bool? Rx7000 = null,
    bool? Rx6000 = null, bool? Rx6000Card = null)
{
    public bool Ready => (Hip7 || !HipApplies) && LooksLikeRadeon;

    /// <summary>HIP 7 is what the OptiScaler route's runtimes load on Windows; on Linux they are off and it is
    /// shown as not needed rather than missing.</summary>
    public static bool HipApplies => OperatingSystem.IsWindows();
}

public static unsafe class GpuService
{
    private const uint AmdVendor = 0x1002;
    private const uint SoftwareAdapter = 2; // DXGI_ADAPTER_FLAG_SOFTWARE

    public static SystemState Read()
    {
        var name = "unknown";
        var driver = "unknown";
        var radeon = false;
        bool? rdna4 = null, rx7000 = null, rx6000 = null, rx6000Card = null;
        try
        {
            // A laptop reports the integrated adapter too; the Radeon is the one that matters, and
            // of two Radeons the one with its own memory.
            var adapters = OperatingSystem.IsWindows() ? Adapters() : SysAdapters();
            var best = adapters.Where(a => a.Vendor == AmdVendor).OrderByDescending(a => a.Memory).FirstOrDefault()
                       ?? adapters.FirstOrDefault();
            if (best is not null)
            {
                name = best.Name;
                driver = best.Driver ?? driver;
                radeon = best.Vendor == AmdVendor || best.Name.Contains("Radeon", StringComparison.OrdinalIgnoreCase);
                // A machine whose card is another maker's is not RDNA4, and lmxxf's 590 MB stay out. No real adapter
                // in sight (Remote Desktop, a driver being reinstalled, the Basic Render Driver) says nothing about the
                // card, so that is unknown rather than "not RDNA4", which would strip lmxxf from an RX 9070.
                rdna4 = best.Vendor == AmdVendor ? IsRdna4(best.Vendor, best.Device, best.Name)
                    : adapters.Any(IsOtherDiscrete) ? false
                    : null;
                rx7000 = rdna4 is null ? null : best.Vendor == AmdVendor && AmdNr.Core.Work.IsRx7000(best.Vendor, best.Device, best.Name);
                rx6000 = rdna4 is null ? null : best.Vendor == AmdVendor && AmdNr.Core.Work.IsRx6000(best.Vendor, best.Device, best.Name);
                rx6000Card = rdna4 is null ? null : best.Vendor == AmdVendor && AmdNr.Core.Work.IsRx6000Card(best.Vendor, best.Device, best.Name);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or COMException
                                      or SEHException)
        {
            // No DXGI is a machine this cannot run on anyway; say "unknown" rather than fall over.
        }
        return new SystemState(name, driver, FindHip7() is not null, radeon, rdna4, rx7000, rx6000, rx6000Card);
    }

    /// <summary>The Navi 48 and Navi 44 device ids: RX 9070 XT, 9070 and 9070 GRE, Radeon AI PRO R9700,
    /// RX 9060 XT and 9060.</summary>
    private static readonly uint[] Rdna4Devices = [0x7550, 0x7551, 0x7590, 0x7591];

    /// <summary>RDNA4, by device id, or by the name every RDNA4 card has carried so far: RX 9000-something,
    /// or AI PRO R9000-something. A card named after neither is taken for what it says it is.</summary>
    public static bool IsRdna4(uint vendor, uint device, string name) =>
        vendor == AmdVendor
        && (Rdna4Devices.Contains(device)
            || System.Text.RegularExpressions.Regex.IsMatch(name, @"\bRX\s*9\d{3}|\bAI\s*PRO\s*R9\d{3}",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase));

    /// <summary>amdhip64_7.dll on the search path, or in the bin folder of the AMD HIP SDK that RX 6000 cards need,
    /// which sets HIP_PATH and leaves PATH alone. HIP 6 does not count, which is why the name is checked rather than
    /// "some HIP".</summary>
    public static string? FindHip7()
    {
        var places = new List<string> { Environment.SystemDirectory };
        if (Environment.GetEnvironmentVariable("HIP_PATH") is { Length: > 0 } hipPath)
            places.Add(Path.Combine(hipPath, "bin"));
        places.AddRange((Environment.GetEnvironmentVariable("PATH") ?? "").Split(';',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

        foreach (var dir in places)
        {
            try
            {
                var candidate = Path.Combine(dir, "amdhip64_7.dll");
                if (File.Exists(candidate)) return candidate;
            }
            catch (ArgumentException)
            {
                // A malformed PATH entry is not worth a crash.
            }
        }
        return null;
    }

    private sealed record Adapter(string Name, uint Vendor, uint Device, ulong Memory, string? Driver);

    private const uint NvidiaVendor = 0x10de, IntelVendor = 0x8086;

    /// <summary>Another maker's card with memory of its own: any NVIDIA, or an Intel Arc (an Intel adapter with a
    /// gigabyte or more of its own; the integrated ones borrow the system's).</summary>
    private static bool IsOtherDiscrete(Adapter a) =>
        a.Vendor == NvidiaVendor || (a.Vendor == IntelVendor && a.Memory >= 1UL << 30);

    /// <summary>Linux: the cards under /sys/class/drm, by PCI ids, named from the system's pci.ids when it has one.
    /// The "driver" is Mesa's version (RADV is what games run on), or the kernel's, where amdgpu lives, when Mesa
    /// cannot be read.</summary>
    private static List<Adapter> SysAdapters()
    {
        var found = new List<Adapter>();
        var cards = Directory.Exists("/sys/class/drm") ? Directory.GetDirectories("/sys/class/drm", "card?") : [];
        if (cards.Length == 0) return found;
        var kernel = File.Exists("/proc/sys/kernel/osrelease") ? File.ReadAllText("/proc/sys/kernel/osrelease").Trim() : null;
        var driver = MesaVersion() ?? (kernel is null ? null : $"Linux {kernel}");
        foreach (var card in cards)
        {
            try
            {
                var dev = Path.Combine(card, "device");
                uint Hex(string file) => Convert.ToUInt32(File.ReadAllText(Path.Combine(dev, file)).Trim(), 16);
                var vram = Path.Combine(dev, "mem_info_vram_total");
                var memory = File.Exists(vram) && ulong.TryParse(File.ReadAllText(vram).Trim(), out var m) ? m : 0;
                var (vendor, device) = (Hex("vendor"), Hex("device"));
                var name = PciName(vendor, device)
                           ?? $"{(vendor == AmdVendor ? "AMD Radeon" : "GPU")} [{vendor:x4}:{device:x4}] (Linux)";
                found.Add(new Adapter(name, vendor, device, memory, driver));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or OverflowException)
            {
                // A card whose ids cannot be read is left out.
            }
        }
        return found;
    }

    /// <summary>The card's name in pci.ids (hwdata), "Navi 48 [Radeon RX 9070/9070 XT/9070 GRE]" shown as
    /// "AMD Radeon RX 9070/9070 XT/9070 GRE (Navi 48)"; null when the file or the id is not there.</summary>
    internal static string? PciName(uint vendor, uint device, string? file = null)
    {
        file ??= new[] { "/usr/share/hwdata/pci.ids", "/usr/share/misc/pci.ids", "/usr/share/pci.ids" }.FirstOrDefault(File.Exists);
        if (file is null) return null;
        try
        {
            var inVendor = false;
            foreach (var line in File.ReadLines(file))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                if (line[0] != '\t')
                {
                    if (inVendor) return null;
                    inVendor = line.StartsWith($"{vendor:x4} ", StringComparison.OrdinalIgnoreCase);
                }
                else if (inVendor && line.Length > 1 && line[1] != '\t'
                         && line.AsSpan(1).StartsWith($"{device:x4} ", StringComparison.OrdinalIgnoreCase))
                {
                    var name = line[6..].Trim();
                    var open = name.IndexOf('[');
                    if (open > 0 && name.EndsWith(']')) name = $"{name[(open + 1)..^1]} ({name[..open].Trim()})";
                    return vendor == AmdVendor ? "AMD " + name : name;
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }

    /// <summary>Mesa's version, "Mesa 26.3.1-arch3.5", from whichever tool the system has: vulkaninfo, glxinfo,
    /// or the package manager. Null when none answers.</summary>
    private static string? MesaVersion()
    {
        string? Run(string exe, params string[] args)
        {
            try
            {
                using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, args)
                    { RedirectStandardOutput = true, RedirectStandardError = true });
                if (p is null) return null;
                var output = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(4000)) { p.Kill(); return null; }
                return p.ExitCode == 0 ? output.Result : null;
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return null; }
        }
        static string? Find(string? text, string pattern) =>
            text is null ? null : System.Text.RegularExpressions.Regex.Match(text, pattern) is { Success: true } m ? m.Groups[1].Value : null;

        if (Find(Run("vulkaninfo", "--summary"), @"driverInfo\s*=\s*(Mesa [^\s]+)") is { } vk) return vk;
        if (Find(Run("glxinfo", "-B"), @"OpenGL version string:.*?(Mesa [^\s]+)") is { } gl) return gl;
        // Package versions: "vulkan-radeon 3:26.3.1-5" (Arch), "26.3.1-1ubuntu1" (dpkg), "26.3.1" (rpm).
        var package = Find(Run("pacman", "-Q", "vulkan-radeon"), @"\s(?:\d+:)?([\d.]+\S*)")
                      ?? Find(Run("pacman", "-Q", "mesa"), @"\s(?:\d+:)?([\d.]+\S*)")
                      ?? Find(Run("dpkg-query", "-W", "-f=${Version}", "mesa-vulkan-drivers"), @"(?:\d+:)?([\d.]+\S*)")
                      ?? Find(Run("rpm", "-q", "--qf", "%{VERSION}", "mesa-vulkan-drivers"), @"([\d.]+\S*)");
        return package is null ? null : $"Mesa {package}";
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct AdapterDesc1
    {
        public fixed char Description[128];
        public uint VendorId, DeviceId, SubSysId, Revision;
        public nuint DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public uint LuidLow;
        public int LuidHigh;
        public uint Flags;
    }

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory1(in Guid riid, out IntPtr factory);

    private static readonly Guid IdxgiFactory1 = new("770aae78-f26f-4dba-a829-253c83d1b387");
    private static readonly Guid IdxgiDevice = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");

    /// <summary>A COM method, by its slot in the object's vtable.</summary>
    private static IntPtr Slot(IntPtr com, int slot) => (*(IntPtr**)com)[slot];

    private static void Release(IntPtr com) => ((delegate* unmanaged[Stdcall]<IntPtr, uint>)Slot(com, 2))(com);

    /// <summary>Every hardware adapter DXGI lists, with its driver version. The slots are IDXGIFactory1
    /// EnumAdapters1 (12), IDXGIAdapter CheckInterfaceSupport (9) and IDXGIAdapter1 GetDesc1 (10).</summary>
    private static List<Adapter> Adapters()
    {
        var found = new List<Adapter>();
        if (CreateDXGIFactory1(IdxgiFactory1, out var factory) < 0 || factory == IntPtr.Zero) return found;
        try
        {
            var enumAdapters = (delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)Slot(factory, 12);
            for (uint i = 0; i < 16; i++)
            {
                IntPtr adapter;
                if (enumAdapters(factory, i, &adapter) < 0) break; // DXGI_ERROR_NOT_FOUND ends the list
                try
                {
                    AdapterDesc1 desc;
                    var getDesc = (delegate* unmanaged[Stdcall]<IntPtr, AdapterDesc1*, int>)Slot(adapter, 10);
                    if (getDesc(adapter, &desc) < 0 || (desc.Flags & SoftwareAdapter) != 0) continue;

                    // The user-mode driver's version, as the driver itself reports it: the number
                    // Adrenalin shows as the driver version.
                    long umd;
                    var id = IdxgiDevice;
                    var check = (delegate* unmanaged[Stdcall]<IntPtr, Guid*, long*, int>)Slot(adapter, 9);
                    string? driver = check(adapter, &id, &umd) >= 0
                        ? $"{(umd >> 48) & 0xffff}.{(umd >> 32) & 0xffff}.{(umd >> 16) & 0xffff}.{umd & 0xffff}"
                        : null;

                    found.Add(new Adapter(new string(desc.Description).TrimEnd('\0', ' '), desc.VendorId,
                        desc.DeviceId, desc.DedicatedVideoMemory, driver));
                }
                finally
                {
                    Release(adapter);
                }
            }
        }
        finally
        {
            Release(factory);
        }
        return found;
    }
}
