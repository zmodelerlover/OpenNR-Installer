using AmdNr.Core;

namespace AmdNr.Core.Tests;

/// <summary>A ReShade beside the game handed to OptiScaler as ReShade64.dll when the player says yes: moved, loaded
/// through [Plugins] LoadReShade, given back by uninstall; never over another ReShade64.dll, never a file that does not
/// say it is ReShade.</summary>
public class ReShadePluginTests
{
    private static string Game(string tag, string? reShadeAs = "d3d12.dll")
    {
        var game = Fixture.Temp(tag);
        File.WriteAllBytes(Path.Combine(game, "Game.exe"), Fixture.PeWithImports(true, ["d3d12.dll"]));
        if (reShadeAs is not null) Versioned.Write(Path.Combine(game, reShadeAs), "ReShade", "6.3.3.1958");
        return game;
    }

    private static string Key(string game) =>
        Engine.Trim(Engine.GetIni(File.ReadAllText(Path.Combine(game, Work.OptiScalerIni)), "Plugins", "LoadReShade"));

    private static string Sha(string game, string name) => Engine.HashFile(Path.Combine(game, name));

    [Fact]
    public void SaidYesItGoesInAsReShade64AndUninstallPutsItBack()
    {
        var game = Game("rsp-move");
        var original = Sha(game, "d3d12.dll");
        var (src, pins) = OptiScalerRouteTests.Payloads("rsp-move", "0.7.0-opennr");
        Assert.Equal("d3d12.dll", Work.ReShadeToMove(game));
        Assert.True(Fixture.HasAny(Work.Preflight(game, src, Preset.OptiScaler, pins), "Install offers to do it"));

        pins.MoveReShade = true;
        var report = Work.Install(game, src, Preset.OptiScaler, pins);
        Assert.False(report.Failed, report.ToLog("install"));
        Assert.Equal(original, Sha(game, Work.ReShadePlugin));
        Assert.False(File.Exists(Path.Combine(game, "d3d12.dll")));
        Assert.Equal("true", Key(game));
        Assert.Null(Work.ReShadeToMove(game));

        // Installed again, from the package's ini: the key comes back with it.
        Assert.False(Work.Install(game, src, Preset.OptiScaler, pins).Failed);
        Assert.Equal("true", Key(game));
        Assert.Equal(original, Sha(game, Work.ReShadePlugin));

        var gone = Work.Uninstall(game, Preset.OptiScaler);
        Assert.False(gone.Failed, gone.ToLog("uninstall"));
        Assert.Equal(original, Sha(game, "d3d12.dll"));
        Assert.False(File.Exists(Path.Combine(game, Work.ReShadePlugin)));
        if (File.Exists(Path.Combine(game, Work.OptiScalerIni))) Assert.NotEqual("true", Key(game));
    }

    [Fact]
    public void UnderOptiScalersOwnNameItMovesTooAndComesBackThere()
    {
        var game = Game("rsp-dxgi", "dxgi.dll");
        var original = Sha(game, "dxgi.dll");
        var (src, pins) = OptiScalerRouteTests.Payloads("rsp-dxgi", "0.7.0-opennr");
        pins.MoveReShade = true;
        var report = Work.Install(game, src, Preset.OptiScaler, pins);
        Assert.False(report.Failed, report.ToLog("install"));
        Assert.False(Fixture.HasAny(report, "stops loading until you uninstall"), report.ToLog("install"));
        Assert.Equal(original, Sha(game, Work.ReShadePlugin));
        Assert.NotEqual(original, Sha(game, "dxgi.dll"));
        Assert.Equal("true", Key(game));

        Assert.False(Work.Uninstall(game, Preset.OptiScaler).Failed);
        Assert.Equal(original, Sha(game, "dxgi.dll"));
        Assert.False(File.Exists(Path.Combine(game, Work.ReShadePlugin)));
    }

    [Fact]
    public void AnotherReShade64IsNeverReplacedAndTheSameOneOnlyGetsTheKey()
    {
        var game = Game("rsp-other");
        Versioned.Write(Path.Combine(game, Work.ReShadePlugin), "ReShade", "6.1.0.0");
        var theirs = Sha(game, Work.ReShadePlugin);
        var (src, pins) = OptiScalerRouteTests.Payloads("rsp-other", "0.7.0-opennr");
        pins.MoveReShade = true;
        var report = Work.Install(game, src, Preset.OptiScaler, pins);
        Assert.False(report.Failed, report.ToLog("install"));
        Assert.True(Fixture.HasAny(report, "nothing is moved"), report.ToLog("install"));
        Assert.Equal(theirs, Sha(game, Work.ReShadePlugin));
        Assert.True(File.Exists(Path.Combine(game, "d3d12.dll")));
        Assert.NotEqual("true", Key(game));

        var same = Game("rsp-same");
        File.Copy(Path.Combine(same, "d3d12.dll"), Path.Combine(same, Work.ReShadePlugin));
        var (src2, pins2) = OptiScalerRouteTests.Payloads("rsp-same", "0.7.0-opennr");
        pins2.MoveReShade = true;
        Assert.False(Work.Install(same, src2, Preset.OptiScaler, pins2).Failed);
        Assert.Equal("true", Key(same));
        Assert.False(File.Exists(Path.Combine(same, "d3d12.dll")));
        Assert.False(Work.Uninstall(same, Preset.OptiScaler).Failed);
        Assert.True(File.Exists(Path.Combine(same, "d3d12.dll")));
    }

    [Fact]
    public void AFileThatDoesNotSayItIsReShadeIsLeftAlone()
    {
        var game = Game("rsp-unknown", null);
        File.WriteAllBytes(Path.Combine(game, "d3d12.dll"), Fixture.PeWithImports(true, ["kernel32.dll"]));
        Assert.Null(Work.ReShadeToMove(game));
        var (src, pins) = OptiScalerRouteTests.Payloads("rsp-unknown", "0.7.0-opennr");
        pins.MoveReShade = true;
        Assert.False(Work.Install(game, src, Preset.OptiScaler, pins).Failed);
        Assert.True(File.Exists(Path.Combine(game, "d3d12.dll")));
        Assert.False(File.Exists(Path.Combine(game, Work.ReShadePlugin)));
        Assert.NotEqual("true", Key(game));
    }

    [Fact]
    public void AKeyThePlayerChangedIsKeptByUninstall()
    {
        var game = Game("rsp-changed");
        var (src, pins) = OptiScalerRouteTests.Payloads("rsp-changed", "0.7.0-opennr");
        pins.MoveReShade = true;
        Assert.False(Work.Install(game, src, Preset.OptiScaler, pins).Failed);
        var ini = Path.Combine(game, Work.OptiScalerIni);
        File.WriteAllText(ini, Engine.SetIni(File.ReadAllText(ini), "Plugins", "LoadReShade", "false"));
        Assert.False(Work.Uninstall(game, Preset.OptiScaler).Failed);
        if (File.Exists(ini)) Assert.Equal("false", Key(game));
        Assert.True(File.Exists(Path.Combine(game, "d3d12.dll")));
    }

    [Fact]
    public void A32BitGameIsNeverOffered()
    {
        var game = Fixture.Temp("rsp-x86");
        File.WriteAllBytes(Path.Combine(game, "Game.exe"), Fixture.PeWithImports(false, ["d3d9.dll"]));
        Versioned.Write(Path.Combine(game, "d3d9.dll"), "ReShade", "6.3.3.1958");
        Assert.Null(Work.ReShadeToMove(game));
        var (src, pins) = OptiScalerRouteTests.Payloads("rsp-x86", "0.7.0-opennr");
        var report = Work.Preflight(game, src, Preset.OptiScaler, pins);
        Assert.True(Fixture.HasAny(report, "is ReShade"), report.ToLog("x86"));
        Assert.False(Fixture.HasAny(report, Work.ReShadePlugin));
    }
}
