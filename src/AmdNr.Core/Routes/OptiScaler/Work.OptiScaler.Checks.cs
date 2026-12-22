// What the OptiScaler route looks at before it writes: what already has the name OptiScaler goes in as,
// another AMD NR mod in the folder and whose OptiScaler.ini is here, whether the game has an upscaler
// for OptiScaler to take over, and whether the files here are an API it runs on.

namespace AmdNr.Core;

public static partial class Work
{
    /// <param name="preflight">Said before Install is pressed: the sheet asks to switch and takes the ReShade
    /// route out first, so there it is what Install does, not a problem.</param>
    /// <param name="moving">The player said yes to handing a ReShade here to OptiScaler (Work.ReShadePlugin.cs), which
    /// then says what happens to it.</param>
    private static void CheckOptiInTheWay(string dir, string proxyName, Manifest? m, Report report, bool preflight = false,
        bool moving = false, bool x86 = false, GraphicsApi? api = null)
    {
        if (OtherRouteInstalled(m, dir))
        {
            if (preflight)
                report.Info($"This folder has the {m!.Preset} ReShade route installed. The two routes are alternatives: "
                            + "Install asks, then takes that one out before this goes in.");
            else
                report.Err(
                    $"This folder has the {m!.Preset} ReShade route installed. The two routes are alternatives: "
                    + "uninstall that one here first, then install this.");
            return;
        }

        var existing = Disk.At(dir, proxyName);
        if (!File.Exists(existing) || m?.Entries.Any(e => e.Name == proxyName && e.Owned) == true) return;
        if (IsUnversionedReShade(existing)) return; // AroundReShade refused the install

        var (isReShade, product, version) = Identify(existing);
        var named = product is null ? "a file with no version information" : $"{product}{(version is null ? "" : $" {version}")}";
        if (product?.Contains("OptiScaler", StringComparison.OrdinalIgnoreCase) == true)
            report.Info($"{proxyName} here is already {named}. It is backed up and replaced, and uninstall puts it back.");
        else if (isReShade && x86)
            report.Warn(
                $"{proxyName} here is ReShade. OptiScaler takes that name, so this ReShade is backed up and stops "
                + "loading until you uninstall. OptiScaler loads a ReShade of its own only in 64-bit games, so there is no "
                + "way to keep both in this 32-bit one.");
        else if (isReShade && !moving)
            report.Warn(
                $"{proxyName} here is ReShade. OptiScaler takes that name, so this ReShade is backed up and stops "
                + "loading until you uninstall. To keep ReShade with OptiScaler, put a copy of it beside the game as "
                + $"{ReShadePlugin} (the original is in the backup) and set LoadReShade=true under [Plugins] in {OptiScalerIni}. "
                + "Not as d3d12.dll: there it flickers and costs frame rate.");
        else
            report.Warn(
                $"{proxyName} here is {named}. OptiScaler replaces it, the original is backed up and uninstall "
                + "puts it back." + (OnlyName(proxyName, x86, api) is null
                    ? $" Pick {(proxyName == "winmm.dll" ? "version.dll" : "winmm.dll")} as the name to keep it loading." : ""));
    }

    /// <summary>Files only the AMD NR mods of other projects leave: the AMDNR mod's packed lmxxf weights and its
    /// NGX shim.</summary>
    private static readonly string[] ForeignNrFiles = ["LmxxfNrRuntime.pak", "nvngx.dll_dlssnr.dll"];

    /// <summary>Sections only another project's OptiScaler.ini has.</summary>
    private static readonly string[] ForeignIniSections = ["[AmdGi]", "[AmdRtgi]", "[AmdLook]"];

    private static readonly string[] OurOptiScalerTags = ["opennr", "amd-nr"];

    /// <summary>Another AMD NR mod in this folder, each file with what it is: an OptiScaler that is not this
    /// project's build (ours call their version "...-opennr", up to 0.5.4 "...-amd-nr"), an lmxxf runtime that names
    /// another product, and the files only those mods leave. Empty when there is none, or what is here was
    /// installed by this app.</summary>
    internal static List<string> ForeignNrMod(string dir, Manifest? m)
    {
        bool Recorded(string name) =>
            m?.Entries.Any(e => e.Owned && string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)) == true;
        var found = new List<string>();
        foreach (var name in ProxyChoicesFor(Preset.OptiScaler).Where(n => !Recorded(n)))
        {
            var path = Path.Combine(dir, name);
            if (!File.Exists(path)) continue;
            var (_, product, version) = Identify(path);
            if (product?.Contains("OptiScaler", StringComparison.OrdinalIgnoreCase) == true
                && !OurOptiScalerTags.Any(t => version?.Contains(t, StringComparison.OrdinalIgnoreCase) == true))
                found.Add($"{name} ({product}{(version is null ? "" : $" {version}")})");
        }
        var lmxxf = Path.Combine(dir, LmxxfRuntimeName);
        if (File.Exists(lmxxf) && !Recorded(LmxxfRuntimeName)
            && Identify(lmxxf).Product is { } other && other.Contains("AMDNR", StringComparison.OrdinalIgnoreCase))
            found.Add($"{LmxxfRuntimeName} ({other})");
        found.AddRange(ForeignNrFiles.Where(n => File.Exists(Path.Combine(dir, n))));
        return found;
    }

    /// <summary>Whether the OptiScaler.ini here is another project's: one beside a foreign OptiScaler, or one
    /// with sections only another build has. Its settings are not this build's, so it is backed up and
    /// replaced instead of kept.</summary>
    private static bool ForeignIni(string dir, bool foreignMod)
    {
        var path = Path.Combine(dir, OptiScalerIni);
        if (!File.Exists(path)) return false;
        if (foreignMod) return true;
        try
        {
            var text = File.ReadAllText(path);
            return ForeignIniSections.Any(s => text.Contains(s, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void CheckForeignMod(string dir, Manifest? m, Report report)
    {
        if (ForeignNrMod(dir, m) is not { Count: > 0 } found) return;
        report.Warn(
            $"Another neural rendering mod is in this folder: {Joined(found)}. It is not this project's, and two of them in one "
            + $"folder load over each other. Its OptiScaler and its {OptiScalerIni} are backed up and replaced, and "
            + "uninstall puts them back; the rest of it stays, so remove that mod with its own uninstaller first.");
    }

    /// <summary>An OpenNR OptiScaler under another name than the one this install writes, that no install recorded: one
    /// an earlier uninstall left behind. The game then loads two OptiScalers and crashes (GTA San Andreas Definitive
    /// Edition with dxgi.dll left over and version.dll installed, 2026-10-25).</summary>
    internal static List<string> StrayOpenNrOptiScaler(string dir, Manifest? m, string proxyName) =>
        ProxyChoicesFor(Preset.OptiScaler)
            .Where(n => !string.Equals(n, proxyName, StringComparison.OrdinalIgnoreCase)
                        && m?.Entries.Any(e => e.Owned && string.Equals(e.Name, n, StringComparison.OrdinalIgnoreCase)) != true
                        && File.Exists(Path.Combine(dir, n)))
            .Where(n => Identify(Path.Combine(dir, n)) is var (_, product, version)
                        && product?.Contains("OptiScaler", StringComparison.OrdinalIgnoreCase) == true
                        && OurOptiScalerTags.Any(t => version?.Contains(t, StringComparison.OrdinalIgnoreCase) == true))
            .ToList();

    private static void CheckStrayOptiScaler(string dir, Manifest? m, string proxyName, Report report)
    {
        if (StrayOpenNrOptiScaler(dir, m, proxyName) is not { Count: > 0 } stray) return;
        report.Err($"An OpenNR OptiScaler is already here as {Joined(stray)}, left by an earlier install, and this one goes in "
                   + $"as {proxyName}: a game with two OptiScalers crashes. Delete {Joined(stray)} from the game folder, or "
                   + $"pick {stray[0]} as the name, and install again.");
    }

    /// <summary>The names NeuralHub's own loader goes in as.</summary>
    private static readonly string[] NeuralHubStubNames =
        ["version.dll", "winmm.dll", "dbghelp.dll", "dinput8.dll", "dxgi.dll", "d3d11.dll", "d3d12.dll"];

    /// <summary>danielblnc's NeuralHub installed in the game by its own app: its loader, found by its neuralhub.ini or
    /// neuralhub_stub.log beside the game, under whatever name it went in as (version.dll; winmm.dll in Metro 2033 and
    /// dbghelp.dll in Wuthering Waves, 2026-10-25). It takes over the game's DLSS/FSR and the swapchain as OptiScaler
    /// does, and with both a game went to a black screen (God of War Ragnarök, 2026-10-24) or crashed (Metro 2033);
    /// OptiScaler's danielblnc then stays off as well. The loader's name, "its loader" when none is found, or null.
    /// Those two files come with the game's first start, so before it the loader is known by its own text (CONTROL
    /// Resonant, 2026-12-15: installed without a word, and the game's DLSS never reached OptiScaler).</summary>
    internal static string? NeuralHubStub(string dir)
    {
        if (NeuralHubStubNames.FirstOrDefault(n => IsNeuralHubStub(Path.Combine(dir, n))) is { } stub) return stub;
        if (!File.Exists(Path.Combine(dir, "neuralhub.ini")) && !File.Exists(Path.Combine(dir, "neuralhub_stub.log")))
            return null;
        return NeuralHubStubNames.FirstOrDefault(n => File.Exists(Path.Combine(dir, n))
                                                      && Identify(Path.Combine(dir, n)) is var (isReShade, product, _)
                                                      && !isReShade
                                                      && product?.Contains("OptiScaler", StringComparison.OrdinalIgnoreCase) != true)
               ?? "its loader";
    }

    /// <summary>A small DLL that names neuralhub_stub, the log it writes, in ASCII or UTF-16.</summary>
    private static bool IsNeuralHubStub(string file)
    {
        try
        {
            if (new FileInfo(file) is not { Exists: true, Length: < 2 * 1024 * 1024 }) return false;
            var bytes = File.ReadAllBytes(file).AsSpan();
            return bytes.IndexOf("neuralhub_stub"u8) >= 0
                   || bytes.IndexOf(System.Text.Encoding.Unicode.GetBytes("neuralhub_stub")) >= 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    internal static bool HasNeuralHubStub(string dir) => NeuralHubStub(dir) is not null;

    private static void CheckNeuralHubStub(string dir, Report report)
    {
        if (NeuralHubStub(dir) is not { } stub) return;
        report.Warn($"danielblnc's NeuralHub is installed in this game ({stub}, with its neuralhub files). It takes over the "
                    + "game's DLSS/FSR and the screen as OptiScaler does: with both, the game's DLSS never reaches OptiScaler, "
                    + "and the game can stay on a black screen or crash. Remove the game from NeuralHub with NeuralHub first, or keep NeuralHub alone and leave this off.");
    }

    /// <summary>A renamed copy of one of Streamline's own DLLs: Streamline loads every sl.*.dll beside it as a plugin,
    /// and a backup such as sl.common.bak.dll crashes it ("plugin 'sl.common.bak' with priority &lt;= 0"). Only once
    /// OptiScaler shows an NVIDIA GPU does the game start Streamline, so the ReShade route runs and this one closes on
    /// launch. The Last of Us Part I with sl.common.dll renamed to sl.common.bak.dll (2026-10-12).</summary>
    internal static void CheckRenamedStreamline(string dir, Report report)
    {
        if (!Disk.HasFile(dir, "sl.interposer.dll")) return;
        string[] renamed;
        try
        {
            renamed = Disk.Files(dir, "sl.*.dll")
                .Select(Path.GetFileName)
                .OfType<string>()
                .Where(n => n.Count(c => c == '.') > 2)
                .ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return;
        }
        if (renamed.Length == 0) return;
        report.Warn($"{Joined(renamed)} in this folder {(renamed.Length == 1 ? "is a renamed copy" : "are renamed copies")} "
                    + "of the game's Streamline files. Streamline loads every sl.*.dll as a plugin and crashes the game "
                    + "on these once OptiScaler is in. Rename each back to its original name (sl.common.bak.dll to "
                    + "sl.common.dll), or verify the game's files.");
    }

    private static void CheckUpscaler(string dir, Report report, bool everywhere, string? executable)
    {
        if (everywhere)
        {
            var deep = GraphicsDetector.UpscalersDeep(dir, null, executable);
            report.Info(deep.Count > 0
                ? $"{Joined(deep)} found: in this game OptiScaler runs the network inside its upscaler, with the game's "
                  + "own depth and motion, once that upscaler is switched on in the game's settings. With it off, the "
                  + "network runs on the finished frame instead (NR without upscaling)."
                : "No DLSS, FSR or XeSS found in the game's files, so OptiScaler runs the network on the finished frame "
                  + $"(NR without upscaling), with {(Host.Linux ? "mochizuki" : "danielblnc's runtime")}. A game that does have one runs it inside that "
                  + "upscaler as soon as it is switched on.");
            return;
        }
        var found = GraphicsDetector.Upscalers(dir);
        if (found.Count > 0)
            report.Ok(
                $"{Joined(found)} {(found.Count == 1 ? "is" : "are")} here, so the game has an upscaler for "
                + "OptiScaler to take over. Switch it on in the game's settings.");
        else
            report.Warn(
                "No DLSS, FSR or XeSS files next to the game. OptiScaler only runs the network where the game "
                + "calls one of those upscalers, so a game without any has nothing for it to take over. The "
                + "D3D12 ReShade route is the one for that. Some engines keep these files elsewhere, so this is "
                + "only a warning.");
    }

    /// <summary>Whether the OptiScaler installed is newer than the newest this list has: the list is behind (a server not
    /// refreshed yet), and updating to it would take the game back. A 32-bit game's DLL carries no version, the one beside
    /// the host does.</summary>
    private static bool AheadOf(string folder, Manifest installed, PayloadManifest payload)
    {
        var names = InstalledOptiProxies(installed).ToList();
        if (names.Count == 0 || !payload.Has(PayloadManifest.OptiScalerComponent)) return false;
        var newest = AddonReleases.Version(payload.Newest(PayloadManifest.OptiScalerComponent).Component(PayloadManifest.OptiScalerComponent).Version);
        return newest is not null && names.Append($"{OptiHostFolder}/{OptiScalerDllPayload}").Select(n => Path.Combine(folder, n))
            .Any(p => IsOurOptiScaler(p) && AddonReleases.Version(Identify(p).Version ?? "") > newest);
    }

    private static void CheckOptiRouteIsReachable(string dir, Report report, bool everywhere, bool bridges = false,
        bool x86Wide = false)
    {
        var local = DetectedIn(dir);
        // An engine's default, not read from the game (a Godot 4 pack that cannot be read), says nothing against a route.
        if (local.Guessed) return;
        if (everywhere)
        {
            if (local.CanRunOptiScalerWith(true, bridges, x86Wide)) return;
            report.Warn(
                $"The files here read as {local.Tag}. OptiScaler runs on 64-bit D3D9, "
                + (x86Wide ? "D3D10, D3D11, D3D12, Vulkan and OpenGL games, and 32-bit D3D9, D3D10, D3D11 and OpenGL games. "
                   : bridges ? "D3D10, D3D11, D3D12, Vulkan and OpenGL games, and 32-bit D3D9 and D3D10 games. "
                   : "D3D11, D3D12, Vulkan and OpenGL games. ")
                + local.Why);
            return;
        }
        if (local.All.Count == 0 || local.All.Contains(GraphicsApi.D3D12)) return;
        report.Warn(
            $"The files here link {string.Join(", ", local.All.Select(GraphicsDetection.Short))}, not D3D12. "
            + $"{local.Why} OptiScaler's neural pass is built for D3D12; a D3D11 or Vulkan game reaches it only "
            + "through OptiScaler's D3D12-bridged upscalers.");
    }
}
