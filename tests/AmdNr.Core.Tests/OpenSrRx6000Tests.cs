using System.Text.Json.Nodes;
using AmdNr.Core;

namespace AmdNr.Core.Tests;

/// <summary>OpenSR on an RX 6000 graphics card: preset K only, its kernels in opensr-gfx103\, which go nowhere else,
/// and no OpenFG or OpenRR there.</summary>
public class OpenSrRx6000Tests
{
    /// <summary>The shipped payload's OptiScaler releases with an opensr-gfx103 component beside opensr-gfx11 (the same
    /// files under the RX 6000 folder), as a release that carries it will have.</summary>
    private static PayloadManifest WithGfx103()
    {
        var json = JsonNode.Parse(PayloadCache.Embedded("payload.json")!)!;
        foreach (var release in json["releases"]!["optiscaler"]!.AsArray())
            if (release!["components"]!.AsObject() is var components && components[PayloadManifest.OpenSrGfx11Component] is { } gfx11)
                components[PayloadManifest.OpenSrGfx103Component] = JsonNode.Parse(gfx11.ToJsonString().Replace("opensr-gfx11", "opensr-gfx103"));
        return PayloadManifest.Parse(json.ToJsonString()).Newest(PayloadManifest.OptiScalerComponent);
    }

    private static bool Under(PayloadPins pins, string folder) =>
        pins.OpenSrFiles.Keys.Any(k => k.StartsWith(folder + "/", StringComparison.Ordinal));

    [Fact]
    public void OnAnRx6000OnlyKIsOfferedAndInstalledAndTheSavedPresetStays()
    {
        Assert.Equal(["K"], Work.OpenSrPresetsOn(rx6000: true));
        Assert.Equal(Work.OpenSrPresets, Work.OpenSrPresetsOn(rx6000: false));
        foreach (var saved in new[] { null, "K", "L", "M" })
            Assert.Equal("K", Work.OpenSrPresetOn(saved, rx6000: true));
        Assert.Equal("M", Work.OpenSrPresetOn("M", rx6000: false));
        Assert.Equal("K", Work.OpenSrPresetOn(null, rx6000: false));
    }

    [Fact]
    public void ItsKernelsGoInOpensrGfx103AndAreDownloadedOnDemand()
    {
        Assert.Contains(PayloadManifest.OpenSrGfx103Component, PayloadManifest.OpenSrFgComponents);
        Assert.Contains(PayloadManifest.OpenSrGfx103Component, PayloadManifest.OnDemand);
        Assert.True(Engine.IsAllowed("opensr-gfx103/blk_enc0.spv"));
        Assert.True(Engine.IsAllowed("opensr-gfx103/rdna2.txt"));
        Assert.False(Engine.IsAllowed("opensr-gfx103/x/blk_enc0.spv"));
        Assert.Equal("opensr-gfx103/rdna2.txt", Work.OpenSrFgDestination("opensr-gfx103/rdna2.txt"));
    }

    [Fact]
    public void AnRx6000KeepsOpenSrWithItsKernelsAndNothingElseOfTheThree()
    {
        var manifest = WithGfx103();
        // What GameSheet.Selected leaves on an RX 6000 graphics card: no RX 7000 kernels either.
        var rx6000 = manifest.WithoutLmxxf(rx6000: true)
            .Without(PayloadManifest.OpenRrGfx11Component, PayloadManifest.OpenSrGfx11Component, PayloadManifest.OpenFgGfx11Component).Pins();
        Assert.Contains(Work.OpenSrRuntimeName, rx6000.OpenSrFiles.Keys);
        Assert.True(Under(rx6000, "opensr-gfx103"));
        Assert.False(Under(rx6000, "opensr-gfx11"));
        Assert.Empty(rx6000.OpenFgFiles);
        Assert.Empty(rx6000.OpenRrFiles);

        // Any other card without lmxxf (an RDNA2 APU, older Radeons) gets none of it.
        Assert.Empty(manifest.WithoutLmxxf().Pins().OpenSrFiles);
        Assert.Empty(manifest.WithoutLmxxf().Pins().OpenFgFiles);
    }

    [Fact]
    public void TheRx6000KernelsStayOutOfAnRx9000AndAnRx7000()
    {
        var manifest = WithGfx103();
        Assert.True(Under(manifest.Pins(), "opensr-gfx103"));
        var rx9000 = manifest.Without(PayloadManifest.OpenSrGfx11Component, PayloadManifest.OpenSrGfx103Component, PayloadManifest.OpenFgGfx11Component).Pins();
        Assert.False(Under(rx9000, "opensr-gfx103"));
        Assert.Contains(Work.OpenSrRuntimeName, rx9000.OpenSrFiles.Keys);
        var rx7000 = manifest.WithoutLmxxf(rx7000: true).Without(PayloadManifest.OpenSrGfx103Component).Pins();
        Assert.False(Under(rx7000, "opensr-gfx103"));
        Assert.True(Under(rx7000, "opensr-gfx11"));
        Assert.NotEmpty(rx7000.OpenFgFiles);
    }
}
