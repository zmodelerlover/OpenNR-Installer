using AmdNr.Core;

namespace AmdNr.Core.Tests;

/// <summary>A player's own ReShade with no version information under the name OptiScaler wants (7SEaS, 2026-12): known
/// by its exports, never touched, and OptiScaler goes in under another name that update and uninstall follow.</summary>
public class ReShadeKeptTests
{
    private static readonly byte[] ReShade = Fixture.PeExporting(true, "ReShadeVersion");

    private static string Game(string tag, byte[]? dxgi, params string[] imports)
    {
        var game = Fixture.Temp(tag);
        File.WriteAllBytes(Path.Combine(game, "Game.exe"), Fixture.PeWithImports(true, ["d3d12.dll", .. imports.DefaultIfEmpty("winmm.dll")]));
        if (dxgi is not null) File.WriteAllBytes(Path.Combine(game, "dxgi.dll"), dxgi);
        return game;
    }

    private static bool Is(string game, string name, byte[] bytes) => File.ReadAllBytes(Path.Combine(game, name)).SequenceEqual(bytes);

    private static bool Has(string game, string name) => File.Exists(Path.Combine(game, name));

    private static void Good(Report report) => Assert.False(report.Failed, report.ToLog("report"));

    [Fact]
    public void ItStaysAndUpdateAndUninstallFollowTheOtherName()
    {
        var game = Game("rsk-life", ReShade);
        var (src, pins) = OptiScalerRouteTests.Payloads("rsk-life", "0.8.0-opennr");
        var opti = File.ReadAllBytes(Path.Combine(src, Work.OptiScalerDllPayload));
        var pre = Work.Preflight(game, src, Preset.OptiScaler, pins, api: GraphicsApi.D3D12);
        Assert.True(Fixture.HasAny(pre, "OptiScaler goes in as winmm.dll"), pre.ToLog("pre"));
        Assert.False(Fixture.HasAny(pre, "a file with no version information"), pre.ToLog("pre"));

        Good(Work.Install(game, src, Preset.OptiScaler, pins, api: GraphicsApi.D3D12));
        Assert.True(Is(game, "dxgi.dll", ReShade));
        Assert.True(Is(game, "winmm.dll", opti));

        // Updated, with the name picked by nobody, by the wiki and by the player.
        opti = [.. opti, 1];
        File.WriteAllBytes(Path.Combine(src, Work.OptiScalerDllPayload), opti);
        ((Dictionary<string, string>)pins.OptiFiles)[Work.OptiScalerDllPayload] = Engine.Sha(opti);
        Good(Work.Install(game, src, Preset.OptiScaler, pins, api: GraphicsApi.D3D12));
        Good(Work.Install(game, src, Preset.OptiScaler, pins, suggestedProxy: "dxgi.dll"));
        Good(Work.Install(game, src, Preset.OptiScaler, pins, proxy: "dxgi.dll"));
        Assert.True(Is(game, "dxgi.dll", ReShade));
        Assert.True(Is(game, "winmm.dll", opti));
        Assert.False(Has(game, "version.dll"));

        Good(Work.Uninstall(game, Preset.OptiScaler));
        Assert.True(Is(game, "dxgi.dll", ReShade));
        Assert.False(Has(game, "winmm.dll"));
        Assert.False(Directory.Exists(Path.Combine(game, Engine.BackupDir)));
    }

    [Fact]
    public void ANameTheGameImportsComesFirstAndATakenOneIsSkipped()
    {
        var (src, pins) = OptiScalerRouteTests.Payloads("rsk-pick", "0.8.0-opennr");
        var imports = Game("rsk-imports", ReShade, "WINHTTP.dll");
        Good(Work.Install(imports, src, Preset.OptiScaler, pins));
        Assert.True(Has(imports, "winhttp.dll"));
        Assert.False(Has(imports, "winmm.dll"));

        // A Unity game: the executable imports the engine alone, and the engine the rest.
        var unity = Game("rsk-unity", ReShade, "UnityPlayer.dll");
        File.WriteAllBytes(Path.Combine(unity, "UnityPlayer.dll"), Fixture.PeWithImports(true, ["VERSION.dll", "UnityPlayer.dll"]));
        var sure = Work.Install(unity, src, Preset.OptiScaler, pins);
        Good(sure);
        Assert.True(Has(unity, "version.dll"));
        Assert.False(Fixture.HasAny(sure, "says it loads"), sure.ToLog("install"));

        var taken = Game("rsk-taken", ReShade, "winmm.dll", "version.dll");
        byte[] mod = [1, 2, 3];
        File.WriteAllBytes(Path.Combine(taken, "winmm.dll"), mod);
        Good(Work.Install(taken, src, Preset.OptiScaler, pins));
        Assert.True(Is(taken, "winmm.dll", mod));
        Assert.True(Is(taken, "dxgi.dll", ReShade));
        Assert.True(Has(taken, "version.dll"));

        // The API's own name, which the game imports, before one nothing says it loads.
        var api = Game("rsk-api", ReShade);
        File.WriteAllBytes(Path.Combine(api, "winmm.dll"), mod);
        Good(Work.Install(api, src, Preset.OptiScaler, pins));
        Assert.True(Has(api, "d3d12.dll"));
        Assert.False(Has(api, "d3d9.dll"));
    }

    [Fact]
    public void TheWikisOtherNamesComeFirstInItsOrder()
    {
        // Neither is imported, which the wiki knows better than the import table; winmm.dll and d3d12.dll are.
        var game = Game("rsk-wiki", ReShade);
        var (src, pins) = OptiScalerRouteTests.Payloads("rsk-wiki", "0.8.0-opennr");
        pins.WikiNames = ["dxgi.dll", "nvngx.dll", "WinInet.dll", "version.dll"];
        var report = Work.Install(game, src, Preset.OptiScaler, pins, suggestedProxy: "dxgi.dll");
        Good(report);
        Assert.True(Has(game, "wininet.dll"), report.ToLog("install"));
        Assert.False(Has(game, "winmm.dll"));
        Assert.False(Fixture.HasAny(report, "says it loads"), report.ToLog("install"));
        Good(Work.Install(game, src, Preset.OptiScaler, pins, suggestedProxy: "dxgi.dll"));
        Assert.False(Has(game, "version.dll"));

        // Taken by somebody else's file, the next of the wiki's.
        var taken = Game("rsk-wiki2", ReShade);
        File.WriteAllBytes(Path.Combine(taken, "wininet.dll"), [1, 2, 3]);
        Good(Work.Install(taken, src, Preset.OptiScaler, pins, suggestedProxy: "dxgi.dll"));
        Assert.True(Has(taken, "version.dll"));
        Assert.True(Is(taken, "wininet.dll", [1, 2, 3]));
    }

    [Fact]
    public void ANameNothingSaysTheGameLoadsIsSaidSo()
    {
        var game = Fixture.Temp("rsk-unsure");
        File.WriteAllBytes(Path.Combine(game, "Game.exe"), Fixture.PeWithImports(true, ["d3d11.dll", "kernel32.dll"]));
        File.WriteAllBytes(Path.Combine(game, "dxgi.dll"), ReShade);
        var (src, pins) = OptiScalerRouteTests.Payloads("rsk-unsure", "0.8.0-opennr");
        foreach (var report in new[] { Work.Preflight(game, src, Preset.OptiScaler, pins), Work.Install(game, src, Preset.OptiScaler, pins) })
        {
            Good(report);
            Assert.True(Fixture.HasAny(report, "Nothing in the game's files says it loads winmm.dll"), report.ToLog("report"));
        }
        Assert.True(Has(game, "winmm.dll"));
    }

    [Fact]
    public void WithEveryNameTakenNothingIsWritten()
    {
        var game = Game("rsk-full", ReShade);
        foreach (var name in Work.ProxyChoicesFor(Preset.OptiScaler).Where(n => n != "dxgi.dll"))
            File.WriteAllBytes(Path.Combine(game, name), [1, 2, 3]);
        var before = Directory.GetFiles(game).Order().ToList();
        var (src, pins) = OptiScalerRouteTests.Payloads("rsk-full", "0.8.0-opennr");
        Assert.True(Work.Preflight(game, src, Preset.OptiScaler, pins).Failed);
        var report = Work.Install(game, src, Preset.OptiScaler, pins);
        Assert.True(report.Failed);
        Assert.True(Fixture.HasAny(report, "every other one is taken"), report.ToLog("install"));
        Assert.True(Is(game, "dxgi.dll", ReShade));
        Assert.Equal(before, Directory.GetFiles(game).Order());
    }

    [Fact]
    public void AnUnknownDllKeepsTheWarningEvenIfItsTextNamesReShade()
    {
        // The name is in the file, as an import, and not among its exports.
        var unknown = Fixture.PeWithImports(true, ["kernel32.dll", "ReShadeVersion"]);
        Assert.False(PeImports.Exports(WriteTemp(unknown), "ReShadeVersion"));
        Assert.True(PeImports.Exports(WriteTemp(ReShade), "ReShadeVersion"));
        Assert.False(PeImports.Exports(WriteTemp([1, 2, 3]), "ReShadeVersion"));

        var game = Game("rsk-unknown", unknown);
        var (src, pins) = OptiScalerRouteTests.Payloads("rsk-unknown", "0.8.0-opennr");
        var report = Work.Install(game, src, Preset.OptiScaler, pins);
        Good(report);
        Assert.True(Fixture.HasAny(report, "dxgi.dll here is a file with no version information"), report.ToLog("install"));
        Assert.False(Has(game, "winmm.dll"));
        Good(Work.Uninstall(game, Preset.OptiScaler));
        Assert.True(Is(game, "dxgi.dll", unknown));
    }

    private static string WriteTemp(byte[] bytes)
    {
        var path = Path.Combine(Fixture.Temp("rsk-pe"), "a.dll");
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Fact]
    public void PutOverAnInstalledOptiScalerItStaysToo()
    {
        var game = Game("rsk-over", null);
        var (src, pins) = OptiScalerRouteTests.Payloads("rsk-over", "0.8.0-opennr");
        Good(Work.Install(game, src, Preset.OptiScaler, pins));
        File.WriteAllBytes(Path.Combine(game, "dxgi.dll"), ReShade);
        for (var i = 0; i < 2; i++)
        {
            Good(Work.Install(game, src, Preset.OptiScaler, pins));
            Assert.True(Is(game, "dxgi.dll", ReShade));
            Assert.True(Has(game, "winmm.dll"));
        }
        Good(Work.Uninstall(game, Preset.OptiScaler));
        Assert.True(Is(game, "dxgi.dll", ReShade));
        Assert.False(Has(game, "winmm.dll"));
    }

    [Fact]
    public void A32BitGameHasNoOtherNameAndIsRefused()
    {
        var reShade = Fixture.PeExporting(false, "ReShadeVersion");
        var game = Fixture.Temp("rsk-x86");
        File.WriteAllBytes(Path.Combine(game, "Game.exe"), Fixture.PeWithImports(false, ["d3d11.dll"]));
        File.WriteAllBytes(Path.Combine(game, "dxgi.dll"), reShade);
        var (src, pins) = OptiScalerRouteTests.Payloads("rsk-x86", "0.8.0-opennr");
        var report = Work.Install(game, src, Preset.OptiScaler, pins, api: GraphicsApi.D3D11);
        Assert.True(report.Failed);
        Assert.True(Fixture.HasAny(report, "in a 32-bit game it takes only dxgi.dll"), report.ToLog("install"));
        Assert.True(Is(game, "dxgi.dll", reShade));
    }

    /// <summary>OptiScaler hooks OpenGL only as opengl32.dll and D3D9 only as d3d9.dll: under any other name it would go in
    /// and do nothing there.</summary>
    [Theory]
    [InlineData("opengl32.dll", GraphicsApi.OpenGL, "an OpenGL game")]
    [InlineData("d3d9.dll", GraphicsApi.D3D9, "a D3D9 game")]
    public void WhereOnlyTheApisOwnNameWorksItIsRefused(string name, GraphicsApi api, string game)
    {
        var dir = Fixture.Temp("rsk-only");
        File.WriteAllBytes(Path.Combine(dir, "Game.exe"), Fixture.PeWithImports(true, [name, "winmm.dll", "kernel32.dll"]));
        File.WriteAllBytes(Path.Combine(dir, name), ReShade);
        var (src, pins) = OptiScalerRouteTests.Payloads("rsk-only", "0.8.0-opennr");
        foreach (var report in new[] { Work.Preflight(dir, src, Preset.OptiScaler, pins, api: api), Work.Install(dir, src, Preset.OptiScaler, pins, api: api) })
        {
            Assert.True(report.Failed, report.ToLog("report"));
            Assert.True(Fixture.HasAny(report, $"in {game} it takes only {name}"), report.ToLog("report"));
            Assert.False(Fixture.HasAny(report, "Nothing in the way"), report.ToLog("report"));
        }
        Assert.True(Is(dir, name, ReShade));
        Assert.Equal(2, Directory.GetFiles(dir).Length);

        // ReShade under a name the API does not need: OptiScaler takes the one it does.
        File.Move(Path.Combine(dir, name), Path.Combine(dir, "dxgi.dll"));
        Good(Work.Install(dir, src, Preset.OptiScaler, pins, proxy: "dxgi.dll", api: api));
        Assert.True(Has(dir, name));
        Assert.True(Is(dir, "dxgi.dll", ReShade));
    }

    /// <summary>Another name is suggested only where one would work.</summary>
    [Theory]
    [InlineData("dxgi.dll", GraphicsApi.D3D12, false)]
    [InlineData("winmm.dll", GraphicsApi.Vulkan, false)]
    [InlineData("opengl32.dll", GraphicsApi.OpenGL, true)]
    [InlineData("d3d9.dll", GraphicsApi.D3D9, true)]
    public void AnotherNameIsSuggestedOnlyWhereOneWorks(string name, GraphicsApi api, bool one)
    {
        var dir = Fixture.Temp("rsk-hint");
        File.WriteAllBytes(Path.Combine(dir, "Game.exe"), Fixture.PeWithImports(true, [name]));
        File.WriteAllBytes(Path.Combine(dir, name), [1, 2, 3]);
        var (src, pins) = OptiScalerRouteTests.Payloads("rsk-hint", "0.8.0-opennr");
        var report = Work.Preflight(dir, src, Preset.OptiScaler, pins, api: api);
        Good(report);
        Assert.True(Fixture.HasAny(report, $"{name} here is a file with no version information"), report.ToLog("report"));
        Assert.Equal(!one, Fixture.HasAny(report, "as the name to keep it loading"));
        Assert.Equal(one, Work.OneNameOnly(false, api));
        Assert.True(Work.OneNameOnly(true, api));
        if (api == GraphicsApi.Vulkan) Assert.False(Fixture.HasAny(report, "Pick winmm.dll"), report.ToLog("report"));
    }

    [Fact]
    public void OnLinuxTheLaunchLineHasTheNameItWentInAs()
    {
        var game = Game("rsk-linux", ReShade);
        var (src, pins) = OptiScalerRouteTests.Payloads("rsk-linux", "0.8.0-opennr");
        OnLinux.Run(Fixture.Temp("rsk-home"), () =>
        {
            var report = Work.Install(game, src, Preset.OptiScaler, pins);
            Good(report);
            Assert.True(Fixture.HasAny(report, "WINEDLLOVERRIDES=\"winmm=n,b\" %command%"), report.ToLog("install"));
            Assert.Equal("winmm=n,b", Work.LaunchSetupOf(game)!.Value);
            Assert.True(Is(game, "dxgi.dll", ReShade));
        });
    }
}
