// OpenSR (DLSS Super Resolution K, L and M) and OpenFG (DLSS Frame Generation), this project's runtimes for RX 9000
// (RX 7000 experimental; OpenSR on an RX 6000 too, preset K only, experimental), beside OptiScaler from 0.7.0 on, each
// only when ticked: OpenSrRuntime.dll with opensr\ (opensr\aco\, opensr-gfx11\ on an RX 7000, opensr-gfx103\ on an
// RX 6000), OpenFgRuntime.dll with openfg\ (openfg\net\, and openfg\net-gfx11\).
// OpenSR builds its network from the game's own nvngx_dlss.dll (310.5 or newer for K, L and M; 310.2 to 310.4 have K
// only) and OpenFG from the game's nvngx_dlssg.dll. A game without a DLSS 310.5 gets NVIDIA's nvngx_dlss.dll (host-dlss)
// in opensr\ for OpenSR alone. A game without a DLSS-FG gets in OptiScaler\ the nvngx_dlssg.dll that
// danielblnc's DLSS-FG downloads (Work.HostFg.cs), where OptiScaler finds it for OpenFG in either mode. What the install
// says about those files is a hint: the runtimes check them by content when the game starts.
//
// OptiScaler.ini: OpenSR ticked sets [OpenSR] Enabled=true and Preset; OpenFG ticked runs as the game's DLSS Frame
// Generation (FGInput=dlssg, FGOutput=openfg) or, for a game without it, from the game's upscaler (FGInput=upscaler,
// OpenFGMultiplier 2 to 6). Left off again, what this set goes back to auto, and their files come out.
//
// A 32-bit game gets OpenFG (never OpenSR) in OptiScaler64\, where the 64-bit host runs OptiScaler as a D3D11 program on
// the finished frame: 2X to 6X from the optical flow of NR without upscaling (OpenFGFinalImage=true), with NVIDIA's
// nvngx_dlssg.dll in OptiScaler64\OptiScaler\, since a 32-bit game never brings a 64-bit one.

namespace AmdNr.Core;

/// <summary>Why OpenSR or OpenFG is not offered for a game (Work.OpenSrFg.cs).</summary>
public enum SrFgBlock { None, Width, Api }

/// <summary>An NVIDIA DLL in a game folder, by its path there, and its FileVersion (null when it gives none).</summary>
public sealed record GameDll(string Path, Version? Version);

public sealed partial class PayloadPins
{
    /// <summary>OpenSR's and OpenFG's files by their path in the payload folder (their RX 7000 kernels with them when
    /// downloaded), and their versions: empty when the OptiScaler version chosen does not carry them.</summary>
    public IReadOnlyDictionary<string, string> OpenSrFiles { get; set; } = new Dictionary<string, string>();
    public string OpenSrVersion { get; set; } = string.Empty;
    public IReadOnlyDictionary<string, string> OpenFgFiles { get; set; } = new Dictionary<string, string>();
    public string OpenFgVersion { get; set; } = string.Empty;

    /// <summary>OpenSR and OpenFG ticked (true) or unticked (false) for this game, set by the app like <see cref="OpenRr"/>;
    /// null where not offered, which leaves their keys in OptiScaler.ini alone.</summary>
    public bool? OpenSr { get; set; }
    public bool? OpenFg { get; set; }

    /// <summary>OpenSR's network: K (the lightest), L or M.</summary>
    public string OpenSrPreset { get; set; } = "K";

    /// <summary>0 runs OpenFG as the game's DLSS Frame Generation; 2 to 6 is that many frames out per real one, taken
    /// from the game's upscaler, for a game without DLSS-FG.</summary>
    public int OpenFgMultiplier { get; set; }
}

public static partial class Work
{
    public const string OpenSrRuntimeName = "OpenSrRuntime.dll";
    public const string OpenFgRuntimeName = "OpenFgRuntime.dll";
    private const string OpenSrLog = "opensr.log";
    private const string DlssgName = "nvngx_dlssg.dll";

    public static readonly string[] OpenSrPresets = ["K", "L", "M"];

    /// <summary>The presets offered on this card: K alone on an RX 6000, where L and M are too slow.</summary>
    public static IReadOnlyList<string> OpenSrPresetsOn(bool rx6000) => rx6000 ? ["K"] : OpenSrPresets;

    /// <summary>The preset installed: the one saved for the game (K when none), K on an RX 6000 whatever was saved,
    /// which stays saved for another card.</summary>
    public static string OpenSrPresetOn(string? saved, bool rx6000) => rx6000 ? "K" : saved ?? OpenSrPresets[0];

    /// <summary>The first DLSS with K, L and M inside, and the first with K.</summary>
    public static readonly Version OpenSrFloor = new(310, 5, 0), OpenSrKFloor = new(310, 2, 0);

    /// <summary>Where an OpenSR or OpenFG payload file goes: the runtimes beside OptiScaler, a file under a folder
    /// spelled with dots in the payload (opensr.aco/, openfg.net/) in that folder (opensr\aco\, openfg\net\).</summary>
    internal static string? OpenSrFgDestination(string payloadPath) =>
        payloadPath is OpenSrRuntimeName or OpenFgRuntimeName ? payloadPath
        : payloadPath.Split('/') is [var folder, var file] && Engine.OpenSrFgFolders.Contains(folder.Replace('.', '/'), StringComparer.Ordinal)
            ? $"{folder.Replace('.', '/')}/{file}"
            : null;

    private static bool IsOpenSrFile(string name) =>
        name == OpenSrRuntimeName || name.StartsWith("opensr/", StringComparison.Ordinal) || name.StartsWith("opensr-gfx11/", StringComparison.Ordinal)
        || name.StartsWith("opensr-gfx103/", StringComparison.Ordinal);

    /// <summary>OpenFG's files, in a 32-bit game's OptiScaler64\ too, where the nvngx_dlssg.dll is OpenFG's alone.</summary>
    private static bool IsOpenFgFile(string name) =>
        name.StartsWith(OptiHostFolder + "/", StringComparison.Ordinal)
            ? name[(OptiHostFolder.Length + 1)..] is var inner && (inner == HostFgDlssg || IsOpenFgFile(inner))
            : name == OpenFgRuntimeName || name.StartsWith("openfg/", StringComparison.Ordinal);

    /// <summary>What an install recorded of OpenSR and OpenFG here: what comes out when they are left off.</summary>
    private static IEnumerable<string> SrFgRecorded(Manifest? manifest, bool sr = true, bool fg = true) =>
        manifest?.Entries.Where(e => e.Owned && !e.Configuration && (sr && IsOpenSrFile(e.Name) || fg && IsOpenFgFile(e.Name)))
            .Select(e => e.Name) ?? [];

    private static IEnumerable<(string Name, string Sha)> SrFgPins(PayloadManifest payload) =>
        PayloadManifest.OpenSrFgComponents.Where(payload.Has).SelectMany(c => payload.Component(c).Installed)
            .Select(f => (OpenSrFgDestination(f.RelativePath), Engine.Lower(f.Sha256)))
            .Where(p => p.Item1 is not null).Select(p => (p.Item1!, p.Item2));

    /// <summary>What keeps OpenSR from this game: 64-bit D3D12 games, and Vulkan ones from OptiScaler 0.8.0 on.</summary>
    public static SrFgBlock OpenSrBlocked(string gameDir, GraphicsApi? api = null, string? optiScalerVersion = null) =>
        VersionOf(optiScalerVersion ?? "") >= OpenSrVulkanSince
            ? SrFgBlocked(gameDir, api, GraphicsApi.D3D12, GraphicsApi.Vulkan)
            : SrFgBlocked(gameDir, api, GraphicsApi.D3D12);

    /// <summary>The first OptiScaler release that runs OpenSR in Vulkan games.</summary>
    private static readonly Version OpenSrVulkanSince = new(0, 8, 0);

    /// <summary>What keeps OpenFG from this game: 64-bit D3D12 games, D3D11 ones from the upscaler, and 32-bit ones on
    /// the finished frame.</summary>
    public static SrFgBlock OpenFgBlocked(string gameDir, GraphicsApi? api = null) =>
        SrFgBlocked(gameDir, api, GraphicsApi.D3D12, GraphicsApi.D3D11) is var block && block == SrFgBlock.Width ? SrFgBlock.None : block;

    private static SrFgBlock SrFgBlocked(string gameDir, GraphicsApi? api, params GraphicsApi[] runs)
    {
        var dir = ResolveSource(gameDir);
        if (dir.Length == 0 || !Directory.Exists(dir)) return SrFgBlock.Api;
        var detected = DetectedIn(dir);
        if (detected.Width == Route.X86) return SrFgBlock.Width;
        return (api ?? detected.OptiApi(true)) is { } a && runs.Contains(a) ? SrFgBlock.None : SrFgBlock.Api;
    }

    /// <summary>Whether OpenFG runs 2X to 6X only here: OptiScaler on D3D11 takes its frames from the upscaler, a 32-bit
    /// game's host from the finished frame.</summary>
    public static bool OpenFgMultiplied(string gameDir, GraphicsApi? api = null) =>
        ResolveSource(gameDir) is { Length: > 0 } dir && Directory.Exists(dir) && DetectedIn(dir) is var detected
        && (detected.Width == Route.X86 || (api ?? detected.OptiApi(true)) == GraphicsApi.D3D11);

    /// <summary>The game's own copies of an NVIDIA DLL, newest first (any depth, OptiScaler\ and backups left out), from
    /// where OptiScaler looks too: in an Unreal game the folder above the project, where Engine\Plugins keeps them.</summary>
    private static IReadOnlyList<GameDll> GamesDll(string gameDir, string name)
    {
        var dir = ResolveSource(gameDir);
        if (dir.Length == 0 || !Directory.Exists(dir)) return [];
        var root = UnrealRoot(dir);
        IEnumerable<string> above = root is null ? [] : GamesOwn(root, [name]).Select(r => Path.GetRelativePath(dir, Path.Combine(root, r))).Where(GamesOwnFile);
        return GamesOwn(dir, [name]).Concat(above).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(r => new GameDll(r, DlssVersion(Path.Combine(dir, r)))).OrderByDescending(f => f.Version ?? new Version()).ToList();
    }

    /// <summary>The folder above an Unreal project (...\Game\Binaries\Win64 gives ...), as OptiScaler's lookup climbs to;
    /// null for any other layout.</summary>
    private static string? UnrealRoot(string dir)
    {
        var d = new DirectoryInfo(dir);
        string[] win = ["Win64", "WinGDK", "Win64MasterMasterSteamPGO"];
        return win.Contains(d.Name, StringComparer.OrdinalIgnoreCase) && d.Parent is { } b
               && b.Name.Equals("Binaries", StringComparison.OrdinalIgnoreCase) && b.Parent?.Parent is { } root ? root.FullName : null;
    }

    /// <summary>The nvngx_dlss.dll files here OpenSR may read, newest first.</summary>
    public static IReadOnlyList<GameDll> OpenSrDlss(string gameDir) => GamesDll(gameDir, DlssName);

    /// <summary>The nvngx_dlssg.dll files here OpenFG may read, newest first.</summary>
    public static IReadOnlyList<GameDll> OpenFgDlssg(string gameDir) => GamesDll(gameDir, DlssgName);

    private static string Of(Version? v) => v?.ToString() ?? "of no version";

    /// <summary>NVIDIA's nvngx_dlss.dll for OpenSR alone, in opensr\ under a name OptiScaler's own lookup never takes.</summary>
    private const string OpenSrDlssCopy = "opensr/nvngx_dlss_nvidia.dll";

    /// <summary>Whether an earlier install already put that copy here.</summary>
    public static bool OpenSrDlssCopied(string gameDir) => File.Exists(Path.Combine(gameDir, OpenSrDlssCopy));

    /// <summary>Whether OpenSR brings NVIDIA's nvngx_dlss.dll (the payload's host-dlss) here: the game has no DLSS 310.5
    /// or newer, which the runtime would take before the copy in opensr\ anyway.</summary>
    public static bool OpenSrBringsDlss(string gameDir, PayloadPins pins) =>
        pins.HostDlss.Length > 0 && !(OpenSrDlss(gameDir).FirstOrDefault()?.Version >= OpenSrFloor);

    private static void NoteOpenSr(string dir, PayloadPins pins, Report report)
    {
        var best = OpenSrDlss(dir).FirstOrDefault();
        if (OpenSrBringsDlss(dir, pins))
            report.Ok($"No DLSS 310.5 or newer in this game: NVIDIA's goes in opensr\\ and OpenSR builds its network from it.");
        else if (best is null)
            report.Warn("No nvngx_dlss.dll in this game: OpenSR builds its network from the game's own DLSS (310.5 or newer), "
                        + "so it runs only where the game brings DLSS Super Resolution.");
        else if (best.Version is not { } v || v < OpenSrKFloor)
            report.Warn($"{best.Path} is {Of(best.Version)}: OpenSR needs DLSS 310.5 or newer for K, L and M (310.2 to 310.4 have "
                        + "K only), so with this one the game stays on FSR. The runtime checks the file itself when the game starts.");
        else if (v < OpenSrFloor)
            report.Warn($"{best.Path} is {v}: it has preset K only, L and M need DLSS 310.5 or newer.");
        else report.Ok($"{best.Path} is {v}: OpenSR builds its network from it.");
    }

    /// <summary>Whether OpenFG brings NVIDIA's nvngx_dlssg.dll into OptiScaler\ here: the game has none of its own and the
    /// OptiScaler version chosen carries danielblnc's DLSS-FG download. A 32-bit game always gets it, in OptiScaler64\.</summary>
    public static bool OpenFgBringsDlssg(string gameDir, PayloadPins pins) =>
        pins.Dlssg.Length > 0 && (IsX86(gameDir) || OpenFgDlssg(gameDir).Count == 0);

    /// <summary>A 32-bit game: OpenFG runs there in the x64 host, experimental.</summary>
    public static bool IsX86(string gameDir) =>
        ResolveSource(gameDir) is { Length: > 0 } dir && Directory.Exists(dir) && DetectedIn(dir).Width == Route.X86;

    private static void NoteOpenFg(string dir, PayloadPins pins, bool x86, Report report)
    {
        if (!x86 && OpenFgDlssg(dir).FirstOrDefault() is { } dlssg)
            report.Ok($"{dlssg.Path} is {Of(dlssg.Version)}: OpenFG builds its network from it.");
        else if (OpenFgBringsDlssg(dir, pins))
            report.Ok($"No nvngx_dlssg.dll in this game: NVIDIA's goes in {(x86 ? OptiHostFolder + "\\" : "")}OptiScaler\\ and OpenFG "
                      + "builds its network from it.");
        else
            report.Warn("No nvngx_dlssg.dll in this game: OpenFG builds its network from the game's own DLSS Frame Generation "
                        + "file, so it runs only where the game brings one.");
    }

    private static string NoSrFg(string name) =>
        $"The OptiScaler version chosen has no {name}. Pick 0.7.0-opennr or newer, or leave {name} off.";

    private const string OneFg = "Pick one frame generation for this game, OpenFG or danielblnc's DLSS-FG, not both.";

    /// <summary>What the pre-flight says about OpenSR and OpenFG.</summary>
    private static void CheckOpenSrFg(string dir, string src, PayloadPins pins, bool x86, Report report)
    {
        if (x86 && pins.OpenSr == true) report.Err("OpenSR runs in 64-bit games only. Leave it off for this one.");
        var manifest = dir.Length > 0 && Directory.Exists(dir) ? InstalledManifest(dir, x86 ? Route.X86 : Route.X64) : null;
        foreach (var (name, on, files, version, sr) in new[]
                 {
                     ("OpenSR", pins.OpenSr, pins.OpenSrFiles, pins.OpenSrVersion, true),
                     ("OpenFG", pins.OpenFg, pins.OpenFgFiles, pins.OpenFgVersion, false),
                 })
        {
            if (on != true)
            {
                if (on == false && SrFgRecorded(manifest, sr, !sr).Any())
                    report.Info($"{name} is installed here and is left off this time: installing takes it out.");
                continue;
            }
            if (files.Count == 0)
            {
                report.Err(NoSrFg(name));
                continue;
            }
            if (src.Length > 0 && Directory.Exists(src))
            {
                var missing = files.Keys.Where(n => !File.Exists(Path.Combine(src, n))).ToList();
                if (missing.Count > 0) report.Err($"{Joined(missing)} {(missing.Count == 1 ? "is" : "are")} not in the payload folder.");
                else report.Ok($"{name} {version} is there: {(sr ? OpenSrRuntimeName + " and opensr\\" : OpenFgRuntimeName + " and openfg\\")} go in beside OptiScaler.");
            }
            if (dir.Length > 0 && Directory.Exists(dir))
            {
                if (sr) NoteOpenSr(dir, pins, report);
                else NoteOpenFg(dir, pins, x86, report);
            }
        }
        if (pins.OpenFg == true && pins.HostFg) report.Err(OneFg);
    }

    /// <summary>OpenSR's and OpenFG's files, verified, when ticked; the ini about to be written gets their keys. A 32-bit
    /// game takes OpenFG only, in OptiScaler64\.</summary>
    private static void AddOpenSrFg(SortedDictionary<string, Blob> files, string dir, string src, PayloadPins pins, bool x86,
        string iniName, Report report)
    {
        if (pins.OpenSr is null && pins.OpenFg is null) return;
        if (x86 && pins.OpenSr == true) report.Err("OpenSR runs in 64-bit games only. Leave it off for this one.");
        var home = x86 ? OptiHostFolder + "/" : "";
        if (files.TryGetValue(iniName, out var ini))
            files[iniName] = System.Text.Encoding.UTF8.GetBytes(SrFgIni(System.Text.Encoding.UTF8.GetString(ini.ToArray()), pins, x86));
        if (pins.OpenFg == true && pins.HostFg) report.Err(OneFg);
        foreach (var (name, on, map) in new[] { ("OpenSR", pins.OpenSr, pins.OpenSrFiles), ("OpenFG", pins.OpenFg, pins.OpenFgFiles) })
        {
            if (on != true || x86 && name == "OpenSR") continue;
            if (map.Count == 0)
            {
                report.Err(NoSrFg(name));
                continue;
            }
            foreach (var (path, sha) in map)
                if (OpenSrFgDestination(path) is { } to && VerifiedPayload(src, path, sha, report) is { } bytes)
                    files[home + to] = bytes;
        }
        if (pins.OpenFg == true && pins.OpenFgFiles.Count > 0 && OpenFgBringsDlssg(dir, pins)
            && VerifiedPayload(src, pins.Dlssg, pins.DlssgSha, report) is { } dlssg)
            files[home + HostFgDlssg] = dlssg;
        if (pins.OpenSr == true && !x86 && pins.OpenSrFiles.Count > 0 && OpenSrBringsDlss(dir, pins)
            && File.Exists(Path.Combine(src, pins.HostDlss)) && VerifiedPayload(src, pins.HostDlss, pins.HostDlssSha, report) is { } dlss)
            files[OpenSrDlssCopy] = dlss;
        if (pins.OpenSr == true && !x86) NoteOpenSr(dir, pins, report);
        if (pins.OpenFg == true) NoteOpenFg(dir, pins, x86, report);
    }

    /// <summary>OptiScaler.ini with OpenSR's and OpenFG's keys as ticked; left off, what this set goes back to auto. A
    /// 32-bit game's host runs OpenFG on the finished frame, 2X at the least.</summary>
    internal static string SrFgIni(string text, PayloadPins pins, bool x86 = false)
    {
        string Key(string section, string key) => Engine.Trim(Engine.GetIni(text, section, key)).ToLowerInvariant();
        if (pins.OpenSr == true && !x86)
            text = Engine.SetIni(Engine.SetIni(text, "OpenSR", "Enabled", "true"), "OpenSR", "Preset", pins.OpenSrPreset);
        else if (pins.OpenSr == false && Key("OpenSR", "Enabled") == "true")
            text = Engine.SetIni(text, "OpenSR", "Enabled", "auto");
        var upscaler = x86 || pins.OpenFgMultiplier is >= 2 and <= 6;
        // As the game's DLSS-FG, up to 5 generated a real frame (6X) offered to the game: OptiScaler's own default is 2
        // (3X), from before its pacer took 4X and up over from Streamline's
        if (pins.OpenFg == true)
        {
            text = Engine.SetIni(Engine.SetIni(Engine.SetIni(Engine.SetIni(text, "FrameGen", "FGInput", upscaler ? "upscaler" : "dlssg"),
                "FrameGen", "FGOutput", "openfg"), "FrameGen", "OpenFGMultiplier", upscaler ? $"{Math.Clamp(pins.OpenFgMultiplier, 2, 6)}" : "auto"),
                "FrameGen", "OpenFGMaxGenerated", upscaler ? "auto" : "5");
            return x86 ? Engine.SetIni(text, "FrameGen", "OpenFGFinalImage", "true") : text;
        }
        if (pins.OpenFg == false && Key("FrameGen", "FGOutput") == "openfg")
            foreach (var key in new[] { "FGInput", "FGOutput", "OpenFGMultiplier", "OpenFGMaxGenerated" }.Concat(x86 ? ["OpenFGFinalImage"] : []))
                text = Engine.SetIni(text, "FrameGen", key, "auto");
        return text;
    }

    /// <summary>After an install: an OptiScaler.ini kept here gets OpenSR's and OpenFG's keys as <see cref="SrFgIni"/>
    /// says, what they wrote beside the game goes with their files, and the report says what to do in the game.</summary>
    private static void PointIniAtOpenSrFg(string dir, PayloadPins pins, bool x86, IReadOnlyCollection<string> recorded, Report report)
    {
        // A 32-bit game's OptiScaler, ini and OpenFG are in OptiScaler64\.
        if (x86) dir = Path.Combine(dir, OptiHostFolder);
        var sr = pins.OpenSr == true && File.Exists(Path.Combine(dir, OpenSrRuntimeName));
        var fg = pins.OpenFg == true && File.Exists(Path.Combine(dir, OpenFgRuntimeName));
        if (!sr && recorded.Any(IsOpenSrFile))
        {
            RemoveFile(dir, OpenSrLog, report);
            PruneEmpty(dir, ["opensr/aco", "opensr", "opensr-gfx11", "opensr-gfx103"], report);
        }
        if (!fg && recorded.Any(IsOpenFgFile)) PruneEmpty(dir, ["openfg/net-gfx11", "openfg/net", "openfg"], report);
        if (pins.OpenSr is null && pins.OpenFg is null) return;
        var ini = Path.Combine(dir, OptiScalerIni);
        try
        {
            if (!File.Exists(ini)) return;
            var before = File.ReadAllText(ini);
            var after = SrFgIni(before, pins, x86);
            if (after != before) File.WriteAllText(ini, after);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            report.Warn($"{OptiScalerIni} could not be updated for OpenSR and OpenFG: {e.Message}");
            return;
        }
        if (sr)
            report.Info($"OpenSR is in, preset {pins.OpenSrPreset} ([OpenSR] Enabled=true). In the game pick DLSS Super Resolution: "
                        + "OptiScaler's menu (Insert) shows OpenSR in its upscaler list, and opensr.log beside the game says "
                        + "which nvngx_dlss.dll it read.");
        if (fg && x86)
            report.Info($"OpenFG is in at {Math.Clamp(pins.OpenFgMultiplier, 2, 6)}X on the finished frame (FGOutput=openfg, "
                        + "OpenFGFinalImage=true, with NR without upscaling): the 64-bit host makes the frames, and "
                        + "OptiScaler's menu (Insert) has OpenFG's settings under Frame Generation. Its lines are in "
                        + "OptiScaler64\\OptiScaler.log.");
        else if (fg)
            report.Info(pins.OpenFgMultiplier is >= 2 and <= 6
                ? $"OpenFG is in at {pins.OpenFgMultiplier}X from the game's upscaler (FGInput=upscaler, FGOutput=openfg, "
                  + $"OpenFGMultiplier={pins.OpenFgMultiplier}). In the game turn DLSS, FSR or XeSS on; OptiScaler's menu "
                  + "(Insert) has OpenFG's settings under Frame Generation."
                : "OpenFG is in as the game's DLSS Frame Generation (FGInput=dlssg, FGOutput=openfg, up to 6X with "
                  + "OpenFGMaxGenerated=5). In the game turn DLSS "
                  + "Frame Generation on; OptiScaler's menu (Insert) has OpenFG's settings under Frame Generation. Its lines "
                  + "are in OptiScaler.log.");
    }
}
