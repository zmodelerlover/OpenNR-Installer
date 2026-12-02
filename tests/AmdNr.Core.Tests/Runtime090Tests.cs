namespace AmdNr.Core.Tests;

/// <summary>danielblnc 0.9.0: its networks run on the host's D3D12 compute runtime (RX 7000 and RX 9000; AMD's HIP
/// runtime on an RX 6000), which OptiScaler 0.7.1 on hosts. Offered beside the others, the default on no card, not
/// flagged unstable on RX 9000, and its host serves DLSS-SR, DLSS-RR and DLSS-FG as 0.8.0's does.</summary>
public class Runtime090Tests
{
    private const string Raw090 = "2a45c7cd9714af30314997574237547f83d58f3b1f0c9bfcec48331f01b40c53";

    private static PayloadManifest Shipped() =>
        PayloadManifest.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "payload.json")));

    private static List<ComponentRelease> Runs(bool opti, string version) =>
        Shipped().RuntimeVersions().Where(r => Work.RuntimeRunsOn(r, opti, version)).ToList();

    [Fact]
    public void ItRunsOnOptiScalerFrom071AndNeverOnTheReShadeRoutes()
    {
        var v090 = Shipped().RuntimeVersions().Single(r => r.Version == "0.9.0");
        Assert.False(v090.Components.ContainsKey(PayloadManifest.RuntimeComponent));
        Assert.False(Work.RuntimeRunsOn(v090, optiScaler: true, "0.7.0-opennr"));
        Assert.True(Work.RuntimeRunsOn(v090, optiScaler: true, "0.7.1-opennr"));
        Assert.False(Work.RuntimeRunsOn(v090, optiScaler: false, "9.9.9"));
        Assert.Equal(new Version(0, 9, 0), Work.AcceptedRuntime(Raw090, "0.7.1-opennr"));
        Assert.Null(Work.AcceptedRuntime(Raw090, "0.7.0-opennr"));
        Assert.True(Work.RuntimeSized(15_692_800));
    }

    [Fact]
    public void OfferedOnRdna3AndRdna4WithoutMovingTheDefault()
    {
        var rdna4 = Work.RuntimeOffer(Runs(true, "0.7.1-opennr"), rdna4: true);
        Assert.Equal("0.9.0", rdna4[0].Version);
        Assert.Equal("0.4.3", Work.RuntimePick(rdna4, null, rdna4: true));
        Assert.Equal("0.9.0", Work.RuntimePick(rdna4, "0.9.0", rdna4: true));
        Assert.Equal(Work.RuntimeBadge.None, Work.BadgeFor("0.9.0", rdna4: true));
        Assert.Null(Work.UnstableOnRdna4("0.9.0", rdna4: true));
        Assert.Equal(Work.RuntimeBadge.Unstable, Work.BadgeFor("0.8.0", rdna4: true));

        var other = Work.RuntimeOffer(Runs(true, "0.7.1-opennr"), rdna4: false);
        Assert.Equal(["0.9.0", "0.8.0", "0.6.0"], other.Select(r => r.Version));
        Assert.Equal("0.6.0", Work.RuntimePick(other, null, rdna4: false));

        // An RX 6000 gets 0.9.0 (HIP runtime) but not 0.8.0 (its D3D12 runtime crashes there), and keeps 0.6.0 by default.
        var rdna2 = Work.RuntimeOffer(Runs(true, "0.7.1-opennr"), rdna4: false, beforeRdna3: true);
        Assert.Equal(["0.9.0", "0.6.0"], rdna2.Select(r => r.Version));
        Assert.Equal("0.6.0", Work.RuntimePick(rdna2, null, rdna4: false));
        Assert.DoesNotContain("0.9.0", Work.RuntimeOffer(Runs(true, "0.7.0-opennr"), rdna4: true).Select(r => r.Version));
    }

    [Fact]
    public void ItsHostServesDlssFgAs080Does()
    {
        var game = Fixture.Temp("runtime-090-hostfg");
        File.WriteAllBytes(Path.Combine(game, "Game.exe"), Fixture.PeWithImports(true, ["d3d12.dll"]));
        File.WriteAllText(Path.Combine(game, "nvngx_dlss.dll"), "dlss");
        Assert.Equal(Work.HostFgBlocked(game, "0.8.0"), Work.HostFgBlocked(game, "0.9.0"));
        Assert.NotEqual(HostFgBlock.Runtime, Work.HostFgBlocked(game, "0.9.0"));
        Assert.Equal(HostFgBlock.Runtime, Work.HostFgBlocked(game, "0.6.0"));
    }

    [Fact]
    public void ItGoesInAsPass1AloneWithTheWeights()
    {
        var game = Fixture.Temp("runtime-090");
        File.WriteAllBytes(Path.Combine(game, "Game.exe"), Fixture.PeWithImports(true, ["d3d12.dll"]));
        var (src, pins) = OptiScalerRouteTests.Payloads("runtime-090", runtimeVersion: "0.9.0");
        Assert.True(Work.Preflight(game, src, Preset.OptiScaler, pins).Lines.All(l => l.Level != Level.Err));
        var report = Work.Install(game, src, Preset.OptiScaler, pins);
        Assert.False(report.Failed, report.ToLog("install 0.9.0"));
        Assert.True(File.Exists(Path.Combine(game, "dlssnr_amd_pass1.dll")));
        Assert.False(File.Exists(Path.Combine(game, "dlssnr_amd_pass2.dll")));
        Assert.True(File.Exists(Path.Combine(game, Work.WeightsName)));
        // The game has no nvngx_dlss.dll of its own: OptiScaler\ gets NVIDIA's for the host's DLSS-SR, as with 0.8.0.
        Assert.True(Work.HostNeedsDlss(game, "0.9.0"));
    }
}
