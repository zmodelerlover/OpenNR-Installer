using AmdNr.Core;

namespace AmdNr.Core.Tests;

/// <summary>A player's ReShade put over, or found under, a name an OptiScaler install wrote or wants: it is the player's
/// through every update, switch and uninstall, and no record of the install outlives it.</summary>
public class ReShadeOverTests
{
    private static readonly byte[] ReShade = Fixture.PeExporting(true, "ReShadeVersion");

    private static (string Game, string Src, PayloadPins Pins) Set(string tag, params string[] imports)
    {
        var game = Fixture.Temp(tag);
        File.WriteAllBytes(Path.Combine(game, "Game.exe"), Fixture.PeWithImports(true, imports));
        var (src, pins) = OptiScalerRouteTests.Payloads(tag, "0.8.0-opennr");
        return (game, src, pins);
    }

    private static void Put(string game, string name, byte[] bytes) => File.WriteAllBytes(Path.Combine(game, name), bytes);

    private static bool Is(string game, string name, byte[] bytes) =>
        File.Exists(Path.Combine(game, name)) && File.ReadAllBytes(Path.Combine(game, name)).SequenceEqual(bytes);

    private static void Good(Report report) => Assert.False(report.Failed, report.ToLog("report"));

    private static void Gone(string game)
    {
        Assert.Null(GameScanner.InstalledAs(game));
        Assert.True(Is(game, "dxgi.dll", ReShade));
    }

    /// <summary>With and without an update in between, and with nothing, that same ReShade or another mod in the backup.</summary>
    [Theory]
    [InlineData(true, 0), InlineData(true, 1), InlineData(true, 2)]
    [InlineData(false, 0), InlineData(false, 1), InlineData(false, 2)]
    public void PutOverOptiScalerItOutlivesTheRecord(bool update, int before)
    {
        var (game, src, pins) = Set("rso-over", "d3d12.dll", "dxgi.dll", "winmm.dll");
        byte[] other = [9, 9, 9];
        if (before == 2) Put(game, "dxgi.dll", other);
        Good(Work.Install(game, src, Preset.OptiScaler, pins));
        // What v1.0.3 did with the player's ReShade: OptiScaler took its name and it went to the backup.
        if (before == 1)
        {
            var path = Path.Combine(game, Engine.ManifestNameX64);
            var m = Manifest.Decode(Engine.Read(path));
            var entry = m.Entries.Single(e => e.Name == "dxgi.dll");
            (entry.Backup, entry.BackupHash) = ($"{Engine.BackupDir}/1/dxgi.dll", Engine.Sha(ReShade));
            Directory.CreateDirectory(Path.Combine(game, Engine.BackupDir, "1"));
            Put(game, entry.Backup, ReShade);
            Manifest.WriteAtomic(game, m);
        }
        Put(game, "dxgi.dll", ReShade);
        if (update)
        {
            Good(Work.Install(game, src, Preset.OptiScaler, pins));
            Assert.True(File.Exists(Path.Combine(game, "winmm.dll")));
            Assert.DoesNotContain(Manifest.Decode(Engine.Read(Path.Combine(game, Engine.ManifestNameX64))).Entries, e => e.Name == "dxgi.dll");
        }
        Good(Work.Uninstall(game, Preset.OptiScaler));
        Gone(game);
        Assert.False(File.Exists(Path.Combine(game, "winmm.dll")));
        // Another mod's file that the install had displaced has no name to go back to, and is not thrown away.
        var kept = Directory.Exists(Path.Combine(game, Engine.BackupDir))
            ? Directory.GetFiles(Path.Combine(game, Engine.BackupDir), "*", SearchOption.AllDirectories) : [];
        Assert.Equal(before == 2 ? 1 : 0, kept.Length);
        if (before == 2) Assert.Equal(other, File.ReadAllBytes(kept[0]));

        // Nothing is left to refuse the other route.
        Transaction.Apply(game, Preset.Dx12.ManifestPreset(), Route.X64,
            new SortedDictionary<string, Blob>(StringComparer.Ordinal) { ["amd-nr.addon64"] = new byte[] { 1 } }, []);
    }

    [Fact]
    public void UpdatedByThePlayerAfterItIsStillThePlayers()
    {
        var (game, src, pins) = Set("rso-later", "d3d12.dll", "dxgi.dll", "winmm.dll");
        Good(Work.Install(game, src, Preset.OptiScaler, pins));
        Put(game, "dxgi.dll", ReShade);
        Good(Work.Install(game, src, Preset.OptiScaler, pins));
        // Any other build of it, one with version information included, is not in the record either.
        byte[] newer = [.. ReShade, 0];
        Put(game, "dxgi.dll", newer);
        Good(Work.Install(game, src, Preset.OptiScaler, pins));
        Assert.True(Is(game, "dxgi.dll", newer));
        Assert.DoesNotContain(Manifest.Decode(Engine.Read(Path.Combine(game, Engine.ManifestNameX64))).Entries, e => e.Name == "dxgi.dll");
    }

    [Fact]
    public void OnLinuxOnlyTheNameOptiScalerHasIsOverridden()
    {
        var (game, src, pins) = Set("rso-wine", "d3d12.dll", "dxgi.dll", "winmm.dll");
        OnLinux.Run(Fixture.Temp("rso-home"), () =>
        {
            Good(Work.Install(game, src, Preset.OptiScaler, pins));
            Put(game, "dxgi.dll", ReShade);
            Good(Work.Install(game, src, Preset.OptiScaler, pins));
            Assert.Equal("winmm=n,b", Work.LaunchSetupOf(game)!.Value);
            Good(Work.Uninstall(game, Preset.OptiScaler));
            Assert.Null(Work.LaunchSetupOf(game));
            Gone(game);
        });
    }

    /// <summary>The player's own ReShade can be the very build this app pins: in the backup, beside OptiScaler, or put over it.</summary>
    [Theory]
    [InlineData("displaced"), InlineData("beside"), InlineData("over"), InlineData("moved")]
    public void TheirCopyOfThePinnedReShadeIsNotTakenByItsHash(string how)
    {
        var (game, src, pins) = Set("rso-pin", "d3d12.dll", "dxgi.dll", "winmm.dll");
        var made = Path.Combine(Fixture.Temp("rso-build"), "ReShade64.dll");
        Versioned.Write(made, "ReShade", "6.8.0.1");
        var pinned = File.ReadAllBytes(made);
        string[] builds = [Engine.Sha(pinned)];
        pins.MoveReShade = how == "moved";
        if (how != "over") Put(game, "dxgi.dll", pinned);
        Good(Work.Install(game, src, Preset.OptiScaler, pins, proxy: how == "beside" ? "winmm.dll" : null));
        if (how == "over") Put(game, "dxgi.dll", pinned);
        Good(Work.Uninstall(game, Preset.OptiScaler, pinned: builds));
        Assert.True(Is(game, "dxgi.dll", pinned));
        Assert.Null(GameScanner.InstalledAs(game));
        // The second pass the app makes when the settings are to go too.
        Work.Uninstall(game, Preset.OptiScaler, removeConfig: true, pinned: builds);
        Assert.True(Is(game, "dxgi.dll", pinned));
        Assert.False(File.Exists(Path.Combine(game, Work.OptiScalerIni)));
    }
}
