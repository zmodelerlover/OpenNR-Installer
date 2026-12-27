// OpenSR and OpenFG in the payload list (Work.OpenSrFg.cs): each runtime with its kernels, and their RX 7000 and RX 6000 kernels apart.

namespace AmdNr.Core;

public sealed partial class PayloadManifest
{
    /// <summary>OpenSR, this project's DLSS Super Resolution runtime: OpenSrRuntime.dll, its kernels in opensr/ and
    /// its ACO records in opensr.aco/ (opensr\aco\ in the game). Inside an OptiScaler release only, downloaded only
    /// when ticked. No NVIDIA file: it reads the game's own nvngx_dlss.dll.</summary>
    public const string OpenSrComponent = "opensr";

    /// <summary>OpenSR's kernels for RX 7000 and RDNA3 / RDNA 3.5 graphics, in opensr-gfx11/, apart for
    /// <see cref="LmxxfGfx1200Component"/>'s reason and downloaded only on such a card.</summary>
    public const string OpenSrGfx11Component = "opensr-gfx11";

    /// <summary>OpenSR's kernels for RX 6000 graphics cards, preset K only (experimental), in opensr-gfx103/,
    /// downloaded only on such a card.</summary>
    public const string OpenSrGfx103Component = "opensr-gfx103";

    /// <summary>OpenSR's kernels for Mesa's RADV on an RX 9000 (OpenSR 0.1.3 on), opensr.radv/ (opensr\radv\ in the game):
    /// Linux only, as <see cref="OpenRrRadvComponent"/>.</summary>
    public const string OpenSrRadvComponent = "opensr-radv";

    /// <summary>OpenSR's ACO runtime for an RX 9000 on Windows: OpenSrRuntimeAco.dll, which OpenSrRuntime.dll opens beside
    /// itself, its kernels in opensr-aco/ and their records in opensr-aco.aco.gfx1200/ and opensr-aco.aco.gfx1201/
    /// (opensr-aco\aco\...). Without it OpenSR runs its own kernels.</summary>
    public const string OpenSrAcoComponent = "opensr-aco";

    /// <summary>OpenFG, this project's DLSS Frame Generation runtime: OpenFgRuntime.dll, its kernels in openfg/ and
    /// its networks in openfg.net/ (openfg\net\ in the game). It reads the game's own nvngx_dlssg.dll.</summary>
    public const string OpenFgComponent = "openfg";

    /// <summary>OpenFG's networks for RX 7000 and RDNA3 / RDNA 3.5 graphics, openfg.net-gfx11/ (openfg\net-gfx11\).</summary>
    public const string OpenFgGfx11Component = "openfg-gfx11";

    public static readonly string[] OpenSrFgComponents = [OpenSrComponent, OpenSrGfx11Component, OpenSrGfx103Component, OpenSrRadvComponent, OpenSrAcoComponent, OpenFgComponent, OpenFgGfx11Component];

    private PayloadPins WithOpenSrFg(PayloadPins pins)
    {
        (pins.OpenSrFiles, pins.OpenSrVersion) = Runtime(OpenSrComponent, OpenSrGfx11Component, OpenSrGfx103Component, OpenSrRadvComponent, OpenSrAcoComponent);
        (pins.OpenFgFiles, pins.OpenFgVersion) = Runtime(OpenFgComponent, OpenFgGfx11Component);
        return pins;
    }

    private (IReadOnlyDictionary<string, string>, string) Runtime(string name, params string[] kernels)
    {
        if (!Components.TryGetValue(name, out var c)) return (new Dictionary<string, string>(), string.Empty);
        var more = kernels.SelectMany(k => Components.TryGetValue(k, out var g) ? g.Installed : []);
        return (c.Installed.Concat(more).ToDictionary(f => f.RelativePath, f => Engine.Lower(f.Sha256), StringComparer.Ordinal), c.Version);
    }
}
