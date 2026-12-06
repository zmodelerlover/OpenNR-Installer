using AmdNr.Core;

namespace AmdNr.Core.Tests;

// The look is one for the whole process, and every install drops it: alone, so another test's install cannot.
[CollectionDefinition("WorkLook", DisableParallelization = true)]
public class WorkLookCollection;

/// <summary>The look a game's page takes at its folder (Work.Look.cs): the tiles read the same answers from it as from
/// the folder, it is not walked again while it is kept, and an install or uninstall drops it.</summary>
[Collection("WorkLook")]
public class WorkLookTests
{
    /// <summary>An Unreal game: the executable in Game\Binaries\Win64, DLSS and DLSS-G in the engine's plugins above
    /// it, Streamline's DLSS-G and Ray Reconstruction deeper in the project.</summary>
    private static string Unreal(string tag)
    {
        var root = Fixture.Temp(tag);
        var game = Path.Combine(root, "Game", "Binaries", "Win64");
        Directory.CreateDirectory(game);
        File.WriteAllBytes(Path.Combine(game, "Game.exe"), Fixture.PeWithImports(true, ["d3d12.dll"]));
        var plugin = Path.Combine(root, "Engine", "Plugins", "Runtime", "Nvidia", "DLSS", "Binaries", "ThirdParty", "Win64");
        Directory.CreateDirectory(plugin);
        Versioned.Write(Path.Combine(plugin, "nvngx_dlss.dll"), "NVIDIA DLSS", "310.9.16.0");
        Versioned.Write(Path.Combine(plugin, "nvngx_dlssg.dll"), "NVIDIA DLSS-G", "310.5.0.0");
        Directory.CreateDirectory(Path.Combine(game, "rr"));
        File.WriteAllBytes(Path.Combine(game, "rr", "sl.dlss_g.dll"), []);
        Versioned.Write(Path.Combine(game, "rr", "nvngx_dlssd.dll"), "NVIDIA DLSS-D", "310.9.1.0");
        return game;
    }

    private static string Answers(string game) => string.Join("\n",
        string.Join(";", Work.OpenSrDlss(game)), string.Join(";", Work.OpenFgDlssg(game)), string.Join(";", Work.OpenRrDlssd(game)),
        Work.HostFgBlocked(game, "0.9.0"), Work.OpenSrBlocked(game), Work.OpenFgBlocked(game), Work.OpenFgMultiplied(game),
        Work.IsX86(game), Work.OpenRrBlocked(game), Work.OpenRrNeedsDlssd(game), Work.HostNeedsDlss(game, "0.8.0"));

    [Fact]
    public void TheLookAnswersAsTheFolderDoes()
    {
        var game = Unreal("look-same");
        Work.Forget();
        Assert.False(Work.Remembers(game));
        var walked = Answers(game);
        Assert.Contains("310.9.16", walked);
        Assert.Contains("OwnFg", walked);
        Work.Remember(game);
        Assert.True(Work.Remembers(game));
        Assert.Equal(walked, Answers(game));
        // No folder, nothing to wait for
        Assert.True(Work.Remembers(Path.Combine(game, "gone")));
        Work.Forget();
    }

    [Fact]
    public void ItIsNotWalkedAgainUntilAnInstallOrUninstallDropsIt()
    {
        var game = Unreal("look-drop");
        var (src, pins) = OptiScalerRouteTests.Payloads("look-drop", "0.7.0-opennr");
        Work.Remember(game);
        var deeper = Path.Combine(game, "rr", "more");
        Directory.CreateDirectory(deeper);
        Versioned.Write(Path.Combine(deeper, "nvngx_dlssd.dll"), "NVIDIA DLSS-D", "310.9.1.0");
        File.WriteAllBytes(Path.Combine(game, "Game.exe"), Fixture.PeWithImports(false, ["d3d9.dll"]));
        Assert.Single(Work.OpenRrDlssd(game));
        Assert.False(Work.IsX86(game));

        Work.Install(game, src, Preset.OptiScaler, pins);
        Assert.False(Work.Remembers(game));
        Assert.Equal(2, Work.OpenRrDlssd(game).Count);
        Assert.True(Work.IsX86(game));

        Work.Remember(game);
        Directory.CreateDirectory(Path.Combine(deeper, "again"));
        Versioned.Write(Path.Combine(deeper, "again", "nvngx_dlssd.dll"), "NVIDIA DLSS-D", "310.9.1.0");
        Assert.Equal(2, Work.OpenRrDlssd(game).Count);
        Work.Uninstall(game, Preset.OptiScaler);
        Assert.False(Work.Remembers(game));
        Assert.Equal(3, Work.OpenRrDlssd(game).Count);
    }
}
