using AmdNr.Core;

namespace AmdNr.Core.Tests;

/// <summary>A newer OptiScaler.dll copied by hand over the one an install wrote: one install settles the folder, and
/// uninstall takes OptiScaler out and puts back what the player had.</summary>
public class ByHandTests
{
    internal static readonly byte[] Mod = [9, 9, 9];

    /// <summary>A payload of one version, whose OptiScaler.dll carries it as the real one does.</summary>
    internal static (string Src, PayloadPins Pins) Release(string version)
    {
        var (src, pins) = OptiScalerRouteTests.Payloads("hand-" + version, version);
        var dll = Path.Combine(src, "OptiScaler.dll");
        Versioned.Write(dll, "OptiScaler", version + " (abc) (20261222)");
        ((Dictionary<string, string>)pins.OptiFiles)["OptiScaler.dll"] = Engine.HashFile(dll);
        return (src, pins);
    }

    internal static PayloadManifest List(PayloadPins pins) => PayloadManifest.Parse($$$"""
        {"schema":1,"components":{
          "addon":{"version":"1","files":[{"name":"amd-nr.addon64","size":1,"sha256":"{{{new string('1', 64)}}}","url":"https://x/a"}]},
          "runtime":{"version":"1","files":[
            {"name":"dlssnr_amd_pass1.dll","size":1,"sha256":"{{{new string('2', 64)}}}","url":"https://x/r"},
            {"name":"dlssnr_on_amd_weights.bin","size":1,"sha256":"{{{pins.WeightsSha}}}","url":"https://x/w"}]},
          "optiscaler":{"version":"{{{pins.OptiScalerVersion}}}","files":[{"name":"o.zip","size":1,"sha256":"{{{new string('3', 64)}}}","url":"https://x/o"}],
            "extract":[{{{string.Join(",", pins.OptiFiles.Select(f =>
                $$"""{"name":"{{Path.GetFileName(f.Key)}}","path":"{{f.Key}}","size":1,"sha256":"{{f.Value}}"}"""))}}}]},
          "opti-runtime":{"version":"1","files":[{"name":"{{{pins.OptiRuntimeName}}}","size":1,"sha256":"{{{pins.OptiRuntimeSha}}}","url":"https://x/p"}]}
        }}
        """);

    internal static string Game()
    {
        var game = Fixture.Temp("hand-game");
        File.WriteAllBytes(Path.Combine(game, "Game.exe"), Fixture.PeWithImports(true, ["d3d12.dll", "dxgi.dll", "winmm.dll"]));
        return game;
    }

    internal static void Good(Report report) => Assert.False(report.Failed, report.ToLog("report"));

    /// <param name="build">What was copied in: the version the update brings, or a build of the player's.</param>
    /// <param name="next">The name the update goes in under, or null for an uninstall with no update in between.</param>
    [Theory]
    [InlineData("0.8.1-opennr", "dxgi.dll"), InlineData("0.8.1-opennr", "winmm.dll"), InlineData("0.8.1-opennr", null)]
    [InlineData("0.8.0.9-opennr", "dxgi.dll"), InlineData("0.8.0.9-opennr", "winmm.dll"), InlineData("0.8.0.9-opennr", null)]
    public void OneInstallSettlesItAndUninstallGivesTheModBack(string build, string? next)
    {
        var (src1, pins1) = Release("0.8.0-opennr");
        var (src2, pins2) = Release("0.8.1-opennr");
        foreach (var pins in new[] { pins1, pins2 })
            ((HashSet<string>)pins.OptiScalerBuilds).UnionWith([pins1.OptiFiles["OptiScaler.dll"], pins2.OptiFiles["OptiScaler.dll"]]);
        var game = Game();
        var dxgi = Path.Combine(game, "dxgi.dll");
        File.WriteAllBytes(dxgi, Mod);
        Good(Work.Install(game, src1, Preset.OptiScaler, pins1, proxy: "dxgi.dll"));
        var copied = Path.Combine(build == pins2.OptiScalerVersion ? src2 : Release(build).Src, "OptiScaler.dll");
        File.Copy(copied, dxgi, overwrite: true);
        if (next is not null)
        {
            Assert.True(Work.PayloadMovedOn(game, List(pins2)));
            Good(Work.Install(game, src2, Preset.OptiScaler, pins2, proxy: next));
            Assert.False(Work.PayloadMovedOn(game, List(pins2)));
            // Under another name there is no second OptiScaler left under the first.
            if (next != "dxgi.dll") Assert.Equal(Mod, File.ReadAllBytes(dxgi));
        }
        Good(Work.Uninstall(game, Preset.OptiScaler, optiBuilds: pins2.OptiScalerBuilds));
        Assert.Null(GameScanner.InstalledAs(game));
        Assert.False(File.Exists(Path.Combine(game, "winmm.dll")));
        Assert.Equal(Mod, File.ReadAllBytes(dxgi));
        // A build nobody published may have no other copy: one stays. A published one goes.
        var backups = Path.Combine(game, Engine.BackupDir);
        if (build == pins2.OptiScalerVersion) Assert.False(Directory.Exists(backups));
        else Assert.Equal(Engine.HashFile(copied), Engine.HashFile(Assert.Single(Directory.GetFiles(backups, "*", SearchOption.AllDirectories))));
    }

    /// <summary>Another mod copied over it, and the update sent to another name: the mod is the player's and nothing asks again.</summary>
    [Fact]
    public void AnotherModOverItStaysWhenTheUpdateTakesAnotherName()
    {
        var (src1, pins1) = Release("0.8.0-opennr");
        var (src2, pins2) = Release("0.8.1-opennr");
        var game = Game();
        Good(Work.Install(game, src1, Preset.OptiScaler, pins1, proxy: "dxgi.dll"));
        var dxgi = Path.Combine(game, "dxgi.dll");
        File.WriteAllBytes(dxgi, Mod);
        Good(Work.Install(game, src2, Preset.OptiScaler, pins2, proxy: "winmm.dll"));
        Assert.False(Work.PayloadMovedOn(game, List(pins2)));
        Good(Work.Uninstall(game, Preset.OptiScaler));
        Assert.Null(GameScanner.InstalledAs(game));
        Assert.Equal(Mod, File.ReadAllBytes(dxgi));
    }

    /// <summary>The player's own OptiScaler, there before the first install, comes back even when it is the build there now.</summary>
    [Theory]
    [InlineData(true), InlineData(false)]
    public void ThePlayersOwnOptiScalerComesBack(bool byHand)
    {
        var (src1, pins1) = Release("0.8.0-opennr");
        var (src2, pins2) = Release("0.8.1-opennr");
        var game = Game();
        var dxgi = Path.Combine(game, "dxgi.dll");
        File.Copy(Path.Combine(src1, "OptiScaler.dll"), dxgi);
        Good(Work.Install(game, src2, Preset.OptiScaler, pins2, proxy: "dxgi.dll"));
        if (byHand) File.Copy(Path.Combine(src1, "OptiScaler.dll"), dxgi, overwrite: true);
        else Good(Work.Install(game, src1, Preset.OptiScaler, pins1, proxy: "dxgi.dll"));
        Good(Work.Uninstall(game, Preset.OptiScaler));
        Assert.Null(GameScanner.InstalledAs(game));
        Assert.Equal(pins1.OptiFiles["OptiScaler.dll"], Engine.HashFile(dxgi));
        Assert.False(Directory.Exists(Path.Combine(game, Engine.BackupDir)));
    }

    /// <summary>The same in a 32-bit game, whose DLL is known by its export.</summary>
    [Theory]
    [InlineData(true), InlineData(false)]
    public void OneInstallSettlesA32BitGame(bool theNewOne)
    {
        var game = Fixture.Temp("hand-32");
        var exe = Path.Combine(game, "Game.exe");
        File.WriteAllBytes(exe, Fixture.PeWithImports(false, ["d3d11.dll", "dxgi.dll"]));
        (string Src, PayloadPins Pins) Two(string version, byte mark)
        {
            var (src, pins) = Release(version);
            Directory.CreateDirectory(Path.Combine(src, "x86"));
            foreach (var name in new[] { "x86/dxgi.dll", "x86/OptiScalerDx9Host.exe" })
            {
                File.WriteAllBytes(Path.Combine(src, name), [.. Fixture.PeExporting(false, "OptiScalerX86Status"), mark]);
                ((Dictionary<string, string>)pins.OptiFiles)[name] = Engine.HashFile(Path.Combine(src, name));
            }
            return (src, pins);
        }
        var (src1, pins1) = Two("0.8.0-opennr", 1);
        var (src2, pins2) = Two("0.8.1-opennr", 2);
        var dxgi = Path.Combine(game, "dxgi.dll");
        File.WriteAllBytes(dxgi, Mod);
        Good(Work.Install(exe, src1, Preset.OptiScaler, pins1, api: GraphicsApi.D3D11));
        File.WriteAllBytes(dxgi, theNewOne ? File.ReadAllBytes(Path.Combine(src2, "x86/dxgi.dll")) : [.. Fixture.PeExporting(false, "OptiScalerX86Status"), 3]);
        Good(Work.Install(exe, src2, Preset.OptiScaler, pins2, api: GraphicsApi.D3D11));
        Assert.Equal(Engine.HashFile(Path.Combine(src2, "x86/dxgi.dll")), Engine.HashFile(dxgi));
        Good(Work.Uninstall(exe, Preset.OptiScaler));
        Assert.Null(GameScanner.InstalledAs(game));
        Assert.Equal(Mod, File.ReadAllBytes(dxgi));
    }

    /// <summary>A list that is behind the install (a server not refreshed yet, an older app's own copy) does not call it out of
    /// date: updating to it would take the game back. The official OptiScaler's own numbers say nothing about ours.</summary>
    [Theory]
    [InlineData("0.8.0-opennr", true), InlineData("0.8.1-opennr", false), InlineData("0.8.2-opennr", false), InlineData("0.9.4-final", true)]
    public void AnOlderListDoesNotTakeTheGameBack(string there, bool outdated)
    {
        var (src, pins) = Release(there);
        var (_, listed) = Release("0.8.1-opennr");
        if (there == listed.OptiScalerVersion) listed = pins;
        var game = Game();
        Good(Work.Install(game, src, Preset.OptiScaler, pins));
        Assert.Equal(outdated, Work.PayloadMovedOn(game, List(listed)));
    }

    /// <summary>In a 32-bit game the DLL carries no version: the 64-bit one beside its host does.</summary>
    [Fact]
    public void NorA32BitOne()
    {
        var (_, listed) = Release("0.8.1-opennr");
        ((Dictionary<string, string>)listed.OptiFiles)["x86/dxgi.dll"] = new string('a', 64);
        var game = Fixture.Temp("hand-ahead32");
        Directory.CreateDirectory(Path.Combine(game, "OptiScaler64"));
        File.WriteAllBytes(Path.Combine(game, "dxgi.dll"), Fixture.PeExporting(false, "OptiScalerX86Status"));
        var m = new Manifest(Preset.OptiScaler.ManifestPreset(), Route.X86) { State = "installed" };
        m.Entries.Add(new Entry { Name = "dxgi.dll", Hash = Engine.HashFile(Path.Combine(game, "dxgi.dll")), Owned = true });
        Manifest.WriteAtomic(game, m);
        foreach (var (version, outdated) in new[] { ("0.8.0-opennr", true), ("0.8.2-opennr", false) })
        {
            Versioned.Write(Path.Combine(game, "OptiScaler64", "OptiScaler.dll"), "OptiScaler", version);
            Assert.Equal(outdated, Work.PayloadMovedOn(game, List(listed)));
        }
    }
}
