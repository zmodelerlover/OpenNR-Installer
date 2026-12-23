using AmdNr.Core;

namespace AmdNr.Core.Tests;

/// <summary>The ReShade routes with one mod in the backup and another copied over our ReShade before an update: both are
/// the player's, and neither is lost.</summary>
public class ReShadeOverModTests
{
    private static readonly byte[] First = [1, 1, 1], Second = [2, 2, 2];

    private static void Good(Report report) => Assert.False(report.Failed, report.ToLog("report"));

    private static void Check(string dir, string proxy, Func<Report> install, Func<Report> uninstall)
    {
        var path = Path.Combine(dir, proxy);
        File.WriteAllBytes(path, First);
        Good(install());
        Assert.NotEqual(First, File.ReadAllBytes(path));
        File.WriteAllBytes(path, Second);
        Good(install());
        Assert.NotEqual(Second, File.ReadAllBytes(path));
        Assert.Contains(Fixture.Walk(dir), f => File.ReadAllBytes(f).SequenceEqual(First));

        Good(uninstall());
        Assert.Equal(Second, File.ReadAllBytes(path));
        Assert.Contains(Fixture.Walk(dir), f => File.ReadAllBytes(f).SequenceEqual(First));
        Assert.Null(GameScanner.InstalledAs(dir));
    }

    [Fact]
    public void In64BitGames()
    {
        var game = Fixture.Temp("over-x64");
        File.WriteAllBytes(Path.Combine(game, "Game.exe"), Fixture.PeWithImports(true, ["d3d11.dll", "dxgi.dll"]));
        var (src, pins) = UninstallInvariantTests.ReShadePayloads("over-x64");
        Check(game, "dxgi.dll", () => Work.Install(game, src, Preset.Dx11, pins, proxy: "dxgi.dll"),
            () => Work.Uninstall(game, Preset.Dx11, pinned: [pins.ReShade64Sha]));
    }

    [Fact]
    public void In32BitGames()
    {
        var game = Fixture.Temp("over-x86");
        var exe = Path.Combine(game, "Game.exe");
        File.WriteAllBytes(exe, Fixture.Pe(false));
        var (app, pinned) = UninstallInvariantTests.X86Release("over-x86");
        var pins = new PayloadPins
        {
            AddonSha = "", AddonSize = 0, RuntimeSha = app.RuntimeSha, WeightsSha = app.WeightsSha,
            ReShade32Sha = app.ReShadeSha, D3d8To9Sha = app.D3d8To9Sha, BridgeVersion = "0.7.0",
        };
        Check(game, "d3d9.dll", () => Work.Install(exe, app.Release, Preset.X86Dx9, pins),
            () => Work.Uninstall(exe, Preset.X86Dx9, pinned: pinned));
    }

    [Fact]
    public void InFiveM()
    {
        var app = Path.Combine(Fixture.Temp("over-fivem"), "FiveM", "FiveM.app");
        foreach (var file in new[] { @"plugins\x.txt", @"data\cache\subprocess\FiveM_b3751_GTAProcess.exe", "CitizenFX.ini" })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(app, file))!);
            File.WriteAllBytes(Path.Combine(app, file), Fixture.Pe(true));
        }
        var (src, pins) = UninstallInvariantTests.ReShadePayloads("over-fivem");
        Check(app, "plugins/dxgi.dll", () => Work.Install(app, src, Preset.FiveM, pins), () => Work.Uninstall(app, Preset.FiveM));
    }
}
