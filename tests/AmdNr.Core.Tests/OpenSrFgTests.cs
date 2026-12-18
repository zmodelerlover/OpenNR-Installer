using System.Text;
using AmdNr.Core;

namespace AmdNr.Core.Tests;

/// <summary>OpenSR and OpenFG beside OptiScaler: where they are offered, their files and folders, the keys they set in
/// OptiScaler.ini and give back, what the game's nvngx_dlss.dll and nvngx_dlssg.dll mean, and what the report says.</summary>
public class OpenSrFgTests
{
    private static readonly string[] SrFiles =
        [Work.OpenSrRuntimeName, "opensr/osr_pack.spv", "opensr.aco/aco.txt", "opensr.aco/hl_input_v.osra", "opensr-gfx11/rdna3.txt", "opensr-gfx103/rdna2.txt"];

    private static readonly string[] FgFiles =
        [Work.OpenFgRuntimeName, "openfg/fused.spv", "openfg.net/cf_r1.spv", "openfg.net-gfx11/cf_r1.spv"];

    private static (string Dir, PayloadPins Pins) Payloads(string tag)
    {
        var (dir, pins) = OptiScalerRouteTests.Payloads(tag, "0.7.0-opennr");
        Dictionary<string, string> Stage(string[] paths)
        {
            var files = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var path in paths)
            {
                var bytes = Encoding.UTF8.GetBytes($"stand-in {path}");
                Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(dir, path))!);
                File.WriteAllBytes(Path.Combine(dir, path), bytes);
                files[path] = Engine.Sha(bytes);
            }
            return files;
        }
        (pins.OpenSrFiles, pins.OpenSrVersion) = (Stage(SrFiles), "0.1.0");
        (pins.OpenFgFiles, pins.OpenFgVersion) = (Stage(FgFiles), "0.1.0");
        return (dir, pins);
    }

    private static string Game(string tag, string? dlss = "310.5.0.0", string? dlssg = "310.5.0.0", bool x64 = true, string api = "d3d12.dll")
    {
        var game = Fixture.Temp(tag);
        File.WriteAllBytes(Path.Combine(game, "Game.exe"), Fixture.PeWithImports(x64, [api]));
        if (dlss is not null) Versioned.Write(Path.Combine(game, "nvngx_dlss.dll"), "NVIDIA DLSS", dlss);
        if (dlssg is not null) Versioned.Write(Path.Combine(game, "nvngx_dlssg.dll"), "NVIDIA DLSS-G", dlssg);
        return game;
    }

    private static string Key(string game, string section, string key) =>
        Engine.Trim(Engine.GetIni(File.ReadAllText(Path.Combine(game, Work.OptiScalerIni)), section, key));

    [Fact]
    public void OpenSrIsForD3D12AndOpenFgForD3D12AndD3D11In64BitGames()
    {
        Assert.Equal(SrFgBlock.None, Work.OpenSrBlocked(Game("sf-sel-12")));
        Assert.Equal(SrFgBlock.Api, Work.OpenSrBlocked(Game("sf-sel-11", api: "d3d11.dll"), GraphicsApi.D3D11));
        Assert.Equal(SrFgBlock.None, Work.OpenFgBlocked(Game("sf-sel-11b", api: "d3d11.dll"), GraphicsApi.D3D11));
        Assert.True(Work.OpenFgMultiplied(Game("sf-sel-11c", api: "d3d11.dll"), GraphicsApi.D3D11));
        Assert.Equal(SrFgBlock.Api, Work.OpenFgBlocked(Game("sf-sel-vk", api: "vulkan-1.dll")));
        Assert.Equal(SrFgBlock.Width, Work.OpenSrBlocked(Game("sf-sel-32", x64: false, api: "d3d9.dll")));
        Assert.Equal(SrFgBlock.None, Work.OpenFgBlocked(Game("sf-sel-32b", x64: false, api: "d3d9.dll")));
        foreach (var name in new[] { Work.OpenSrRuntimeName, "opensr/osr_pack.spv", "opensr/aco/aco.txt", "opensr-gfx11/rdna3.txt",
                     Work.OpenFgRuntimeName, "openfg/fused.spv", "openfg/net/cf.spv", "openfg/net-gfx11/cf.spv" })
            Assert.True(Engine.IsAllowed(name), name);
        Assert.False(Engine.IsAllowed("opensr/aco/x/y.spv"));
        Assert.False(Engine.IsAllowed("openfg/other/cf.spv"));
        Assert.Equal("opensr/aco/aco.txt", Work.OpenSrFgDestination("opensr.aco/aco.txt"));
        Assert.Equal("openfg/net-gfx11/cf.spv", Work.OpenSrFgDestination("openfg.net-gfx11/cf.spv"));
        Assert.Equal("opensr-gfx11/rdna3.txt", Work.OpenSrFgDestination("opensr-gfx11/rdna3.txt"));
        Assert.Null(Work.OpenSrFgDestination("opennr-rr.shaders/x.spv"));
        foreach (var c in PayloadManifest.OpenSrFgComponents) Assert.Contains(c, PayloadManifest.OnDemand);
    }

    [Fact]
    public void OpenSrRunsInVulkanGamesFromOptiScaler080()
    {
        var game = Game("sf-sel-vk-sr", api: "vulkan-1.dll");
        Assert.Equal(SrFgBlock.Api, Work.OpenSrBlocked(game, GraphicsApi.Vulkan));
        Assert.Equal(SrFgBlock.Api, Work.OpenSrBlocked(game, GraphicsApi.Vulkan, "0.7.2-opennr"));
        Assert.Equal(SrFgBlock.None, Work.OpenSrBlocked(game, GraphicsApi.Vulkan, "0.8.0-opennr"));
        Assert.Equal(SrFgBlock.Api, Work.OpenSrBlocked(Game("sf-sel-vk-11", api: "d3d11.dll"), GraphicsApi.D3D11, "0.8.0-opennr"));
    }

    [Fact]
    public void TickedTheyGoInWithTheirKeysAndUntickedTheyComeOutAndGiveTheKeysBack()
    {
        var game = Game("sf-tick");
        var (src, pins) = Payloads("sf-tick");
        (pins.OpenSr, pins.OpenSrPreset, pins.OpenFg) = (true, "L", true);
        var check = Work.Preflight(game, src, Preset.OptiScaler, pins);
        Assert.False(check.Failed, check.ToLog("preflight"));
        Assert.True(Fixture.HasAny(check, "OpenSR 0.1.0 is there"), check.ToLog("preflight"));
        var report = Work.Install(game, src, Preset.OptiScaler, pins);
        Assert.False(report.Failed, report.ToLog("install"));
        foreach (var file in new[] { Work.OpenSrRuntimeName, "opensr/osr_pack.spv", "opensr/aco/hl_input_v.osra", "opensr-gfx11/rdna3.txt", "opensr-gfx103/rdna2.txt",
                     Work.OpenFgRuntimeName, "openfg/fused.spv", "openfg/net/cf_r1.spv", "openfg/net-gfx11/cf_r1.spv" })
            Assert.True(File.Exists(Path.Combine(game, file)), file);
        Assert.Equal("true", Key(game, "OpenSR", "Enabled"));
        Assert.Equal("L", Key(game, "OpenSR", "Preset"));
        Assert.Equal("dlssg", Key(game, "FrameGen", "FGInput"));
        Assert.Equal("openfg", Key(game, "FrameGen", "FGOutput"));
        Assert.Equal("auto", Key(game, "FrameGen", "OpenFGMultiplier"));
        Assert.Equal("5", Key(game, "FrameGen", "OpenFGMaxGenerated"));
        Assert.True(Fixture.HasAny(report, "nvngx_dlss.dll is 310.5.0: OpenSR builds"), report.ToLog("install"));
        Assert.True(Fixture.HasAny(report, "OpenFG is in as the game's DLSS Frame Generation"), report.ToLog("install"));
        Assert.Contains(InstallState.SrFg(game), l => l.StartsWith("opensr") && l.Contains(" on ") && l.Contains("OpenSrRuntime.dll here"));
        Assert.Contains(InstallState.SrFg(game), l => l.StartsWith("openfg") && l.Contains(" on ") && l.Contains("FGOutput=openfg"));

        File.WriteAllText(Path.Combine(game, "opensr.log"), "written while the game ran");
        (pins.OpenSr, pins.OpenFg) = (false, false);
        Assert.True(Fixture.HasAny(Work.Preflight(game, src, Preset.OptiScaler, pins), "OpenFG is installed here and is left off"));
        var off = Work.Install(game, src, Preset.OptiScaler, pins);
        Assert.False(off.Failed, off.ToLog("off"));
        foreach (var gone in new[] { Work.OpenSrRuntimeName, Work.OpenFgRuntimeName, "opensr.log" })
            Assert.False(File.Exists(Path.Combine(game, gone)), gone);
        foreach (var gone in new[] { "opensr", "opensr-gfx11", "opensr-gfx103", "openfg" })
            Assert.False(Directory.Exists(Path.Combine(game, gone)), gone);
        // The package's own ini again, as it ships.
        Assert.Equal("", Key(game, "OpenSR", "Enabled"));
        Assert.Equal("", Key(game, "FrameGen", "FGOutput"));
        Assert.Contains(InstallState.SrFg(game), l => l.StartsWith("opensr") && l.Contains(" off ") && l.Contains("no OpenSrRuntime.dll"));

        // An ini the person changed keeps everything but what this set: back to auto.
        (pins.OpenSr, pins.OpenFg) = (true, true);
        Assert.False(Work.Install(game, src, Preset.OptiScaler, pins).Failed);
        var kept = Path.Combine(game, Work.OptiScalerIni);
        File.AppendAllText(kept, "\r\n[DlssNr]\r\nNrBackend=mochizuki\r\n");
        (pins.OpenSr, pins.OpenFg) = (false, false);
        Assert.False(Work.Install(game, src, Preset.OptiScaler, pins).Failed);
        Assert.Equal("auto", Key(game, "OpenSR", "Enabled"));
        Assert.Equal("L", Key(game, "OpenSR", "Preset"));
        Assert.Equal("auto", Key(game, "FrameGen", "FGInput"));
        Assert.Equal("auto", Key(game, "FrameGen", "FGOutput"));
        Assert.Equal("auto", Key(game, "FrameGen", "OpenFGMaxGenerated"));
        Assert.Contains("NrBackend=mochizuki", File.ReadAllText(kept));
        Assert.False(File.Exists(Path.Combine(game, Work.OpenFgRuntimeName)));
    }

    [Fact]
    public void FromTheUpscalerItSetsTheMultiplierAndUninstallTakesEverything()
    {
        var game = Game("sf-upscaler", dlss: null);
        var (src, pins) = Payloads("sf-upscaler");
        (pins.OpenFg, pins.OpenFgMultiplier) = (true, 4);
        var report = Work.Install(game, src, Preset.OptiScaler, pins);
        Assert.False(report.Failed, report.ToLog("install"));
        Assert.Equal("upscaler", Key(game, "FrameGen", "FGInput"));
        Assert.Equal("4", Key(game, "FrameGen", "OpenFGMultiplier"));
        Assert.Equal("auto", Key(game, "FrameGen", "OpenFGMaxGenerated"));
        Assert.True(Fixture.HasAny(report, "4X from the game's upscaler"), report.ToLog("install"));
        Assert.False(File.Exists(Path.Combine(game, Work.OpenSrRuntimeName)));

        // An ini that is the person's keeps everything but OpenFG's keys.
        var kept = Path.Combine(game, Work.OptiScalerIni);
        File.WriteAllText(kept, "[FrameGen]\r\nFGInput=xefg\r\nFGOutput=xefg\r\n[DlssNr]\r\nNrBackend=mochizuki\r\n");
        pins.OpenFgMultiplier = 0;
        Assert.False(Work.Install(game, src, Preset.OptiScaler, pins).Failed);
        Assert.Equal("dlssg", Key(game, "FrameGen", "FGInput"));
        Assert.Equal("openfg", Key(game, "FrameGen", "FGOutput"));
        Assert.Contains("NrBackend=mochizuki", File.ReadAllText(kept));

        var gone = Work.Uninstall(game, Preset.OptiScaler);
        Assert.False(gone.Failed, gone.ToLog("uninstall"));
        Assert.False(File.Exists(Path.Combine(game, Work.OpenFgRuntimeName)));
        Assert.False(Directory.Exists(Path.Combine(game, "openfg")));
    }

    [Fact]
    public void TheNotesSayWhatTheGamesDlssAndDlssgMean()
    {
        var (src, pins) = Payloads("sf-notes");
        (pins.OpenSr, pins.OpenFg) = (true, true);
        string Said(string game) => Work.Preflight(game, src, Preset.OptiScaler, pins).ToLog("preflight");
        Assert.Contains("preset K only", Said(Game("sf-notes-k", dlss: "310.3.0.0")));
        Assert.Contains("the game stays on FSR", Said(Game("sf-notes-old", dlss: "3.7.10.0")));
        var none = Said(Game("sf-notes-none", dlss: null, dlssg: null));
        Assert.Contains("No nvngx_dlss.dll in this game", none);
        Assert.Contains("No nvngx_dlssg.dll in this game", none);
        // The newest of the game's copies is the one named, a deeper one too.
        var deep = Game("sf-notes-deep", dlss: "310.2.0.0");
        Directory.CreateDirectory(Path.Combine(deep, "Engine", "Plugins"));
        Versioned.Write(Path.Combine(deep, "Engine", "Plugins", "nvngx_dlss.dll"), "NVIDIA DLSS", "310.9.16.0");
        Assert.Equal(new Version(310, 9, 16), Work.OpenSrDlss(deep)[0].Version);
        Assert.Contains("OpenSR builds its network from it", Said(deep));
    }

    /// <summary>An Unreal game keeps its DLLs in Engine\Plugins beside the project, where OptiScaler finds them too; a
    /// game without a DLSS 310.5 gets NVIDIA's nvngx_dlss.dll in opensr\ for OpenSR, which comes out once it is off.</summary>
    [Fact]
    public void TheUnrealPluginsCountAndWithoutDlss3105ItBringsNvidiasForOpenSr()
    {
        var (src, pins) = Payloads("sf-dlss");
        var dlss = Encoding.UTF8.GetBytes("stand-in nvngx_dlss.dll");
        Directory.CreateDirectory(Path.Combine(src, "host-dlss"));
        File.WriteAllBytes(Path.Combine(src, "host-dlss", "nvngx_dlss.dll"), dlss);
        (pins.HostDlss, pins.HostDlssSha, pins.OpenSr) = ("host-dlss/nvngx_dlss.dll", Engine.Sha(dlss), true);
        var brought = Path.Combine("opensr", "nvngx_dlss_nvidia.dll");

        var root = Fixture.Temp("sf-dlss-unreal");
        var game = Path.Combine(root, "Game", "Binaries", "Win64");
        Directory.CreateDirectory(game);
        File.WriteAllBytes(Path.Combine(game, "Game.exe"), Fixture.PeWithImports(true, ["d3d12.dll"]));
        var plugin = Path.Combine(root, "Engine", "Plugins", "Runtime", "Nvidia", "DLSS", "Binaries", "ThirdParty", "Win64");
        Directory.CreateDirectory(plugin);
        Versioned.Write(Path.Combine(plugin, "nvngx_dlss.dll"), "NVIDIA DLSS", "310.9.16.0");
        Assert.Equal(new Version(310, 9, 16), Work.OpenSrDlss(game)[0].Version);
        Assert.False(Work.OpenSrBringsDlss(game, pins));
        Assert.False(Work.Install(game, src, Preset.OptiScaler, pins).Failed);
        Assert.False(File.Exists(Path.Combine(game, brought)));

        var old = Game("sf-dlss-old", dlss: "3.7.10.0");
        Assert.True(Work.OpenSrBringsDlss(old, pins));
        Assert.False(Work.OpenSrDlssCopied(old));
        var report = Work.Install(old, src, Preset.OptiScaler, pins);
        Assert.False(report.Failed, report.ToLog("install"));
        Assert.True(Work.OpenSrDlssCopied(old));
        Assert.True(Fixture.HasAny(report, "NVIDIA's goes in opensr"), report.ToLog("install"));
        Assert.Equal("stand-in nvngx_dlss.dll", File.ReadAllText(Path.Combine(old, brought)));
        pins.OpenSr = false;
        Assert.False(Work.Install(old, src, Preset.OptiScaler, pins).Failed);
        Assert.False(File.Exists(Path.Combine(old, brought)));
    }

    /// <summary>A game without nvngx_dlssg.dll gets the one danielblnc's DLSS-FG downloads, in OptiScaler\, in either
    /// mode; one with its own gets nothing; unticked or uninstalled it comes out as that option's does.</summary>
    [Fact]
    public void WithoutTheGamesNvngxDlssgItBringsTheDlssFgDownload()
    {
        var (src, pins) = Payloads("sf-dlssg");
        var dlssg = Encoding.UTF8.GetBytes("stand-in nvngx_dlssg.dll");
        Directory.CreateDirectory(Path.Combine(src, "dlssg"));
        File.WriteAllBytes(Path.Combine(src, "dlssg", "nvngx_dlssg.dll"), dlssg);
        (pins.Dlssg, pins.DlssgSha, pins.OpenFg) = ("dlssg/nvngx_dlssg.dll", Engine.Sha(dlssg), true);
        var brought = Path.Combine("OptiScaler", "nvngx_dlssg.dll");

        var own = Game("sf-dlssg-own");
        Assert.False(Work.OpenFgBringsDlssg(own, pins));
        Assert.False(Work.Install(own, src, Preset.OptiScaler, pins).Failed);
        Assert.False(File.Exists(Path.Combine(own, brought)));

        foreach (var (multiplier, input) in new[] { (0, "dlssg"), (4, "upscaler") })
        {
            var game = Game($"sf-dlssg-{multiplier}", dlssg: null);
            pins.OpenFgMultiplier = multiplier;
            Assert.True(Work.OpenFgBringsDlssg(game, pins));
            var check = Work.Preflight(game, src, Preset.OptiScaler, pins);
            Assert.True(Fixture.HasAny(check, "NVIDIA's goes in OptiScaler"), check.ToLog("preflight"));
            for (var run = 0; run < 2; run++)
            {
                var report = Work.Install(game, src, Preset.OptiScaler, pins);
                Assert.False(report.Failed, report.ToLog("install"));
                Assert.Equal("stand-in nvngx_dlssg.dll", File.ReadAllText(Path.Combine(game, brought)));
                Assert.Equal(input, Key(game, "FrameGen", "FGInput"));
                Assert.Equal("openfg", Key(game, "FrameGen", "FGOutput"));
            }
            Assert.False(Directory.Exists(Path.Combine(game, "OptiScaler", "streamline")));
            Assert.False(Work.HasHostFg(game));
            if (multiplier == 0)
            {
                pins.OpenFg = false;
                Assert.False(Work.Install(game, src, Preset.OptiScaler, pins).Failed);
                pins.OpenFg = true;
            }
            else Assert.False(Work.Uninstall(game, Preset.OptiScaler).Failed);
            Assert.False(File.Exists(Path.Combine(game, brought)));
        }
    }

    /// <summary>A 32-bit game gets OpenFG in OptiScaler64\ with the host, 2X-6X on the finished frame and NVIDIA's
    /// nvngx_dlssg.dll in OptiScaler64\OptiScaler\; unticked, all of it comes out. OpenSR is never offered there.</summary>
    [Fact]
    public void A32BitGameGetsOpenFgInTheHostsFolderOnTheFinishedFrame()
    {
        var (src, pins) = Payloads("sf-x86");
        var opti = (Dictionary<string, string>)pins.OptiFiles;
        foreach (var path in new[] { "x86/d3d9.dll", "x86/OptiScalerDx9Host.exe", "dlssg/nvngx_dlssg.dll" })
        {
            var bytes = Encoding.UTF8.GetBytes($"stand-in {path}");
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(src, path))!);
            File.WriteAllBytes(Path.Combine(src, path), bytes);
            if (path.StartsWith("x86/")) opti[path] = Engine.Sha(bytes);
            else (pins.Dlssg, pins.DlssgSha) = (path, Engine.Sha(bytes));
        }
        var game = Game("sf-x86", dlss: null, dlssg: null, x64: false, api: "d3d9.dll");
        var host = Path.Combine(game, "OptiScaler64");
        Assert.Equal(SrFgBlock.Width, Work.OpenSrBlocked(game));
        Assert.Equal(SrFgBlock.None, Work.OpenFgBlocked(game));
        Assert.True(Work.OpenFgMultiplied(game));
        Assert.True(Work.OpenFgBringsDlssg(game, pins));

        pins.OpenSr = true;
        Assert.True(Fixture.HasErr(Work.Preflight(game, src, Preset.OptiScaler, pins), "OpenSR runs in 64-bit games only"));
        (pins.OpenSr, pins.OpenFg) = (null, true);
        var check = Work.Preflight(game, src, Preset.OptiScaler, pins);
        Assert.False(check.Failed, check.ToLog("preflight"));
        Assert.True(Fixture.HasAny(check, @"NVIDIA's goes in OptiScaler64\OptiScaler\"), check.ToLog("preflight"));
        foreach (var multiplier in new[] { 0, 4 })
        {
            pins.OpenFgMultiplier = multiplier;
            var report = Work.Install(game, src, Preset.OptiScaler, pins);
            Assert.False(report.Failed, report.ToLog("install"));
            foreach (var file in new[] { Work.OpenFgRuntimeName, "openfg/fused.spv", "openfg/net/cf_r1.spv", "OptiScaler/nvngx_dlssg.dll" })
                Assert.True(File.Exists(Path.Combine(host, file)), file);
            Assert.False(Path.Exists(Path.Combine(game, Work.OpenFgRuntimeName)));
            Assert.False(Path.Exists(Path.Combine(game, "openfg")));
            Assert.Equal("upscaler", Key(host, "FrameGen", "FGInput"));
            Assert.Equal("openfg", Key(host, "FrameGen", "FGOutput"));
            Assert.Equal("true", Key(host, "FrameGen", "OpenFGFinalImage"));
            Assert.Equal("true", Key(host, "DlssNr", "PresentWithoutUpscaler"));
            Assert.Equal(multiplier == 0 ? "2" : "4", Key(host, "FrameGen", "OpenFGMultiplier"));
            Assert.True(Fixture.HasAny(report, $"OpenFG is in at {(multiplier == 0 ? 2 : 4)}X on the finished frame"), report.ToLog("install"));
        }

        pins.OpenFg = false;
        Assert.True(Fixture.HasAny(Work.Preflight(game, src, Preset.OptiScaler, pins), "OpenFG is installed here and is left off"));
        var off = Work.Install(game, src, Preset.OptiScaler, pins);
        Assert.False(off.Failed, off.ToLog("off"));
        foreach (var gone in new[] { Work.OpenFgRuntimeName, "openfg", "OptiScaler/nvngx_dlssg.dll" })
            Assert.False(Path.Exists(Path.Combine(host, gone)), gone);
        Assert.NotEqual("openfg", Key(host, "FrameGen", "FGOutput"));
        Assert.NotEqual("true", Key(host, "FrameGen", "OpenFGFinalImage"));

        pins.OpenFg = true;
        Assert.False(Work.Install(game, src, Preset.OptiScaler, pins).Failed);
        Assert.False(Work.Uninstall(game, Preset.OptiScaler).Failed);
        Assert.False(Path.Exists(Path.Combine(host, Work.OpenFgRuntimeName)));
        Assert.False(Path.Exists(Path.Combine(host, "openfg")));
    }

    [Fact]
    public void OneFrameGenerationPerGameAndAVersionWithoutThemIsRefused()
    {
        var game = Game("sf-one");
        var (src, pins) = Payloads("sf-one");
        (pins.OpenFg, pins.HostFg) = (true, true);
        Assert.True(Fixture.HasErr(Work.Preflight(game, src, Preset.OptiScaler, pins), "Pick one frame generation"));

        var (old, oldPins) = OptiScalerRouteTests.Payloads("sf-none", "0.6.10-opennr");
        oldPins.OpenSr = true;
        Assert.True(Fixture.HasErr(Work.Preflight(game, old, Preset.OptiScaler, oldPins), "no OpenSR"));
        Assert.True(Work.Install(game, old, Preset.OptiScaler, oldPins).Failed);
        Assert.False(File.Exists(Path.Combine(game, "dxgi.dll")));
    }

    [Fact]
    public void NotOfferedLeavesTheIniAlone()
    {
        var game = Game("sf-null");
        var (src, pins) = Payloads("sf-null");
        Assert.False(Work.Install(game, src, Preset.OptiScaler, pins).Failed);
        Assert.Equal("", Key(game, "OpenSR", "Enabled"));
        Assert.Equal("", Key(game, "FrameGen", "FGOutput"));
        Assert.False(File.Exists(Path.Combine(game, Work.OpenSrRuntimeName)));
    }

    /// <summary>The real archives, laid out as pin-opensr-openfg.ps1 made them, over an install of a version without
    /// them, on an RX 9000 and an RX 7000. Set AMDNR_TEST_SRFG_DIR to a folder holding that payload.json and files\
    /// with the four archives; skipped otherwise.</summary>
    [Fact]
    public void TheRealArchivesInstallOverAnOlderVersionAndComeOut()
    {
        var from = Environment.GetEnvironmentVariable("AMDNR_TEST_SRFG_DIR");
        if (string.IsNullOrWhiteSpace(from) || !File.Exists(Path.Combine(from, "payload.json"))) return;
        var manifest = PayloadManifest.Parse(File.ReadAllText(Path.Combine(from, "payload.json"))).Newest(PayloadManifest.OptiScalerComponent);
        foreach (var rx7000 in new[] { false, true })
        {
            var tag = rx7000 ? "sf-real-7000" : "sf-real-9000";
            var real = rx7000 ? manifest.Without(PayloadManifest.OpenSrGfx103Component).Pins()
                : manifest.Without(PayloadManifest.OpenSrGfx11Component, PayloadManifest.OpenSrGfx103Component, PayloadManifest.OpenFgGfx11Component).Pins();
            var (src, pins) = OptiScalerRouteTests.Payloads(tag, "0.6.10-opennr");
            var game = Game(tag, dlss: "310.9.16.0", dlssg: "310.9.16.0");
            Assert.False(Work.Install(game, src, Preset.OptiScaler, pins).Failed);

            foreach (var c in PayloadManifest.OpenSrFgComponents.Where(c => (rx7000 || !c.EndsWith("gfx11")) && c != PayloadManifest.OpenSrGfx103Component))
            {
                var component = manifest.Component(c);
                using var zip = System.IO.Compression.ZipFile.OpenRead(Path.Combine(from, "files", component.Files[0].Name));
                foreach (var f in component.Installed)
                {
                    var to = Path.Combine(src, f.RelativePath);
                    Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                    using (var entry = zip.GetEntry(f.RelativePath)!.Open())
                    using (var file = File.Create(to)) entry.CopyTo(file);
                }
            }
            (pins.OpenSrFiles, pins.OpenSrVersion, pins.OpenFgFiles, pins.OpenFgVersion) = (real.OpenSrFiles, real.OpenSrVersion, real.OpenFgFiles, real.OpenFgVersion);
            (pins.OpenSr, pins.OpenFg) = (true, true);
            var report = Work.Install(game, src, Preset.OptiScaler, pins);
            Assert.False(report.Failed, report.ToLog("install"));
            int Count(string dir) => Directory.Exists(Path.Combine(game, dir)) ? Directory.GetFiles(Path.Combine(game, dir)).Length : 0;
            Assert.Equal(196, Directory.GetFiles(Path.Combine(game, "opensr"), "*.spv").Length);
            Assert.Equal(2, Count("opensr/aco"));
            Assert.Equal(34, Count("openfg"));
            Assert.Equal(32, Count("openfg/net"));
            Assert.Equal(rx7000 ? 148 : 0, Count("opensr-gfx11"));
            Assert.Equal(rx7000 ? 34 : 0, Count("openfg/net-gfx11"));
            foreach (var (path, sha) in real.OpenSrFiles.Concat(real.OpenFgFiles))
                Assert.Equal(sha, Engine.HashFile(Path.Combine(game, Work.OpenSrFgDestination(path)!)));
            foreach (var dir in new[] { "opensr", "openfg" })
                Assert.Empty(Directory.GetFiles(Path.Combine(game, dir), "nvngx*", SearchOption.AllDirectories));

            var gone = Work.Uninstall(game, Preset.OptiScaler);
            Assert.False(gone.Failed, gone.ToLog("uninstall"));
            foreach (var left in new[] { "opensr", "opensr-gfx11", "openfg", Work.OpenSrRuntimeName, Work.OpenFgRuntimeName })
                Assert.False(Path.Exists(Path.Combine(game, left)), left);
        }
    }

    [Fact]
    public void TheShippedPayloadCarriesThemInTheNewestReleaseOnlyAndNothingOfNvidias()
    {
        var shipped = PayloadManifest.Parse(PayloadCache.Embedded("payload.json")!);
        var newest = shipped.Newest(PayloadManifest.OptiScalerComponent);
        var pins = newest.Pins();
        Assert.Contains(Work.OpenSrRuntimeName, pins.OpenSrFiles.Keys);
        Assert.Contains(Work.OpenFgRuntimeName, pins.OpenFgFiles.Keys);
        Assert.Contains(pins.OpenSrFiles.Keys, k => k.StartsWith("opensr-gfx11/", StringComparison.Ordinal));
        foreach (var path in pins.OpenSrFiles.Keys.Concat(pins.OpenFgFiles.Keys))
        {
            Assert.NotNull(Work.OpenSrFgDestination(path));
            Assert.True(Engine.IsAllowed(Work.OpenSrFgDestination(path)!), path);
            Assert.DoesNotContain("nvngx", path, StringComparison.OrdinalIgnoreCase);
        }
        // The RX 7000 kernels stay out of an RX 9000's pins, and every one of them out of other cards'.
        var rx9000 = newest.Without(PayloadManifest.OpenSrGfx11Component, PayloadManifest.OpenFgGfx11Component).Pins();
        Assert.DoesNotContain(rx9000.OpenSrFiles.Keys, k => k.StartsWith("opensr-gfx11/", StringComparison.Ordinal));
        Assert.Empty(newest.WithoutLmxxf().Pins().OpenFgFiles);
        Assert.NotEmpty(newest.WithoutLmxxf(rx7000: true).Pins().OpenFgFiles);
        // No release before 0.7.0 has them, so the tiles stay hidden there.
        Assert.All(shipped.OptiScalerMenu().Where(r => r.Version is not ("0.7.2-opennr" or "0.7.1-opennr" or "0.7.0-opennr")),
            r => Assert.DoesNotContain(PayloadManifest.OpenSrComponent, r.Components.Keys));
    }

    [Fact]
    public void TheReportNamesWhyOpenSrOrOpenFgDidNotRun()
    {
        var game = Fixture.Temp("sf-diag");
        File.WriteAllText(Path.Combine(game, "OptiScaler.log"),
            "[12:00:00] [info] OpenSR not used: no nvngx_dlss.dll with K, L or M weights\n"
            + "[12:00:01] [error] OpenFG: no nvngx_dlssg.dll found (the game's folder or OptiScaler's); the network weights come from it\n");
        var found = Diagnosis.Of(game, null, true);
        Assert.Contains(found, f => f.Cause.StartsWith("OpenSR did not run"));
        Assert.Contains(found, f => f.Cause.StartsWith("OpenFG found no nvngx_dlssg.dll"));
        Assert.Empty(InstallState.SrFg(game));
    }
}
