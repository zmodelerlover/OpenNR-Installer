namespace AmdNr.Core.Tests;

/// <summary>danielblnc 0.9.0: its networks run on the host's D3D12 compute runtime (RX 7000 and RX 9000; AMD's HIP
/// runtime on an RX 6000), which OptiScaler 0.7.1 on hosts. On the OptiScaler route the default and recommended build on
/// every card; an RX 9000 is offered 0.9.0, 0.8.0 and 0.4.3 only, all recommended; the ReShade routes keep theirs; and its host serves DLSS-SR, DLSS-RR and DLSS-FG as 0.8.0's does.</summary>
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
    public void TheDefaultAndRecommendedOnEveryCardOnOptiScaler()
    {
        // RX 9000: 0.9.0, 0.8.0 and 0.4.3 only, all recommended, 0.9.0 the default; a pick left out falls back to it.
        var rdna4 = Work.RuntimeOffer(Runs(true, "0.7.1-opennr"), rdna4: true);
        Assert.Equal(["0.9.0", "0.8.0", "0.4.3"], rdna4.Select(r => r.Version));
        Assert.All(rdna4, r => Assert.Equal(Work.RuntimeBadge.Recommended, Work.BadgeFor(r.Version, rdna4: true)));
        Assert.Equal("0.9.0", Work.RuntimePick(rdna4, null, rdna4: true));
        Assert.Equal("0.4.3", Work.RuntimePick(rdna4, "0.4.3", rdna4: true));
        Assert.Equal("0.8.0", Work.RuntimePick(rdna4, "0.8.0", rdna4: true));
        Assert.Equal("0.9.0", Work.RuntimePick(rdna4, "0.6.0", rdna4: true));
        Assert.Null(Work.UnstableOnRdna4("0.9.0", rdna4: true));
        Assert.Null(Work.UnstableOnRdna4("0.8.0", rdna4: true));
        Assert.Contains("Pick 0.9.0", Work.UnstableOnRdna4("0.6.0", rdna4: true));

        // RX 7000 and RDNA 3 APUs: 0.9.0 the default and recommended, 0.8.0 and 0.6.0 untagged.
        var other = Work.RuntimeOffer(Runs(true, "0.7.1-opennr"), rdna4: false);
        Assert.Equal(["0.9.0", "0.8.0", "0.6.0"], other.Select(r => r.Version));
        Assert.Equal("0.9.0", Work.RuntimePick(other, null, rdna4: false));
        Assert.Equal("0.6.0", Work.RuntimePick(other, "0.6.0", rdna4: false));
        Assert.Equal(Work.RuntimeBadge.Recommended, Work.BadgeFor("0.9.0", rdna4: false));
        Assert.Equal(Work.RuntimeBadge.None, Work.BadgeFor("0.8.0", rdna4: false));
        Assert.Equal(Work.RuntimeBadge.None, Work.BadgeFor("0.6.0", rdna4: false));

        // RX 6000: 0.9.0 (HIP runtime) the default and 0.6.0; no 0.8.0 (its D3D12 runtime crashes there).
        var rdna2 = Work.RuntimeOffer(Runs(true, "0.7.1-opennr"), rdna4: false, beforeRdna3: true);
        Assert.Equal(["0.9.0", "0.6.0"], rdna2.Select(r => r.Version));
        Assert.Equal("0.9.0", Work.RuntimePick(rdna2, null, rdna4: false));
        Assert.Equal("0.9.0", Work.RuntimePick(rdna2, "0.8.0", rdna4: false));
    }

    [Fact]
    public void BeforeOptiScaler071AndOnTheReShadeRoutesTheDefaultsStay()
    {
        var old = Work.RuntimeOffer(Runs(true, "0.7.0-opennr"), rdna4: true);
        Assert.Equal(["0.8.0", "0.4.3"], old.Select(r => r.Version));
        Assert.Equal("0.4.3", Work.RuntimePick(old, null, rdna4: true));
        Assert.Equal("0.6.0", Work.RuntimePick(Work.RuntimeOffer(Runs(true, "0.7.0-opennr"), rdna4: false), null, rdna4: false));

        // The add-on on an RX 9000: 0.4.3 alone, the default; a pick of 0.6.0 falls back to it.
        var addon4 = Work.RuntimeOffer(Runs(false, "9.9.9"), rdna4: true);
        Assert.Equal(["0.4.3"], addon4.Select(r => r.Version));
        Assert.Equal("0.4.3", Work.RuntimePick(addon4, "0.6.0", rdna4: true));
        Assert.Equal(Work.RuntimeBadge.Recommended, Work.BadgeFor("0.4.3", rdna4: true));
        var addon = Work.RuntimeOffer(Runs(false, "9.9.9"), rdna4: false);
        Assert.Equal(["0.6.0"], addon.Select(r => r.Version));
        Assert.Null(Work.RuntimePick(addon, null, rdna4: false));
        Assert.Equal(Work.RuntimeBadge.None, Work.BadgeFor("0.6.0", rdna4: false));
    }

    [Fact]
    public void AGameIsOfferedTheVersionsOfItsRoute()
    {
        var payload = Shipped();
        Assert.Contains("0.9.0", Work.RuntimeChoices(payload.Newest(PayloadManifest.OptiScalerComponent), Preset.OptiScaler, true, false).Select(r => r.Version));
        Assert.DoesNotContain("0.9.0", Work.RuntimeChoices(payload, Preset.Dx12, true, false).Select(r => r.Version));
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
