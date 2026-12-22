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

    /// <summary>Another route's install with the player's ReShade in its backup, the way it is before a switch.</summary>
    private static void OtherRoute(string game, bool x64, byte[] reShade)
    {
        Put(game, "dxgi.dll", reShade);
        Transaction.Apply(game, (x64 ? Preset.Dx12 : Preset.X86Dx11).ManifestPreset(), x64 ? Route.X64 : Route.X86,
            new SortedDictionary<string, Blob>(StringComparer.Ordinal) { ["dxgi.dll"] = new byte[] { 1, 2, 3 } }, []);
        Assert.Equal(RouteFamily.ReShade, GameScanner.InstalledAs(game));
    }

    [Fact]
    public void ASwitchThatWouldBeRefusedAfterwardsIsRefusedBefore()
    {
        var (game, src, pins) = Set("rso-switch32");
        var reShade = Fixture.PeExporting(false, "ReShadeVersion");
        File.WriteAllBytes(Path.Combine(game, "Game.exe"), Fixture.PeWithImports(false, ["d3d11.dll", "dxgi.dll"]));
        OtherRoute(game, false, reShade);
        foreach (var report in new[]
                 {
                     Work.Preflight(game, src, Preset.OptiScaler, pins, api: GraphicsApi.D3D11),
                     Work.Install(game, src, Preset.OptiScaler, pins, api: GraphicsApi.D3D11),
                 })
        {
            Assert.True(report.Failed, report.ToLog("report"));
            Assert.True(Fixture.HasAny(report, "in a 32-bit game it takes only dxgi.dll"), report.ToLog("report"));
            // The dxgi.dll in the folder is the install's: the player's is in the backup.
            Assert.True(Fixture.HasAny(report, "uninstall what is here first, then move dxgi.dll"), report.ToLog("report"));
            Assert.False(Fixture.HasAny(report, "dxgi.dll here is"), report.ToLog("report"));
        }
        Assert.Equal(RouteFamily.ReShade, GameScanner.InstalledAs(game));
        Assert.True(Is(game, "dxgi.dll", [1, 2, 3]));
    }

    [Fact]
    public void TheCheckBeforeASwitchNamesWhatTheInstallAfterItUses()
    {
        var (game, src, pins) = Set("rso-switch64", "d3d12.dll", "dxgi.dll", "winmm.dll");
        OtherRoute(game, true, ReShade);
        var pre = Work.Preflight(game, src, Preset.OptiScaler, pins, api: GraphicsApi.D3D12);
        Good(pre);
        Assert.True(Fixture.HasAny(pre, "OptiScaler goes in as winmm.dll"), pre.ToLog("pre"));
        Good(Work.Uninstall(game, Preset.Dx12));
        Good(Work.Install(game, src, Preset.OptiScaler, pins, api: GraphicsApi.D3D12));
        Assert.True(File.Exists(Path.Combine(game, "winmm.dll")));
        Assert.True(Is(game, "dxgi.dll", ReShade));
    }

    /// <summary>OptiScaler with the player's ReShade in its backup, and the ReShade route: the check before the switch says what
    /// the install after it does, with the version information a real OptiScaler has.</summary>
    [Theory]
    [InlineData("dxgi.dll", "dinput8.dll", true), InlineData("dxgi.dll", "d3d12.dll", true), InlineData("dxgi.dll", null, false)]
    [InlineData("d3d12.dll", null, false), InlineData("d3d12.dll", "dxgi.dll", true), InlineData(null, null, false), InlineData(null, "d3d12.dll", false)]
    public void ASwitchToReShadeIsCheckedAgainstWhatComesBack(string? theirs, string? pick, bool refused)
    {
        var (game, src, pins) = Set("rso-back", "d3d12.dll", "dxgi.dll", "winmm.dll");
        if (theirs is not null) Versioned.Write(Path.Combine(game, theirs), "ReShade", "6.5.1");
        Good(Work.Install(game, src, Preset.OptiScaler, pins, proxy: theirs));
        Dress(game, theirs ?? "dxgi.dll", "OptiScaler", "0.8.0-opennr");
        var (reSrc, rePins) = UninstallInvariantTests.ReShadePayloads("rso-back");
        var before = Directory.GetFiles(game, "*", SearchOption.AllDirectories).Order().ToArray();

        var pre = Work.Preflight(game, reSrc, Preset.Dx12, rePins, proxy: pick);
        Assert.Equal(refused, pre.Failed);
        Assert.Equal(refused, Fixture.HasErr(pre, $"second ReShade in this folder: {theirs}"));
        Assert.Equal(refused, Fixture.HasErr(pre, "uninstall what is here first, then move"));
        Assert.Equal(before, Directory.GetFiles(game, "*", SearchOption.AllDirectories).Order().ToArray());
        Good(Work.Uninstall(game, Preset.OptiScaler, pinned: [rePins.ReShade64Sha]));
        var report = Work.Install(game, reSrc, Preset.Dx12, rePins, proxy: pick);
        Assert.True(refused == report.Failed, report.ToLog("install"));
        var named = pre.Lines.Single(l => l.Text.Contains("is part of this install, as ")).Text.Split(", as ")[1].Split(';')[0];
        if (!refused) Assert.True(Is(game, named, File.ReadAllBytes(Path.Combine(reSrc, "ReShade64.dll"))), named);
    }

    /// <summary>The player updates the ReShade the ReShade route put in: theirs from there on, whatever was there before. A
    /// build this app pins is still taken, whoever copied it there.</summary>
    [Theory]
    [InlineData("versioned", false), InlineData("versioned", true), InlineData("unversioned", false), InlineData("pinned", false)]
    public void PutOverTheReShadeRouteItOutlivesTheRecord(string what, bool before)
    {
        var (game, src, pins) = Set("rso-route", "d3d12.dll", "dxgi.dll", "winmm.dll");
        var (reSrc, rePins) = UninstallInvariantTests.ReShadePayloads("rso-route");
        byte[] other = [9, 9, 9], over = Build("ReShade", "6.9.0"), old = Build("ReShade", "6.7.0");
        if (what == "unversioned") over = ReShade;
        if (what == "pinned") over = old;
        if (before) Put(game, "dxgi.dll", other);
        Good(Work.Install(game, reSrc, Preset.Dx12, rePins, proxy: "dxgi.dll"));
        Put(game, "dxgi.dll", over);
        string[] builds = [rePins.ReShade64Sha, Engine.Sha(old)];
        Good(Work.Uninstall(game, Preset.Dx12, pinned: builds));
        Assert.Null(GameScanner.InstalledAs(game));
        Work.Uninstall(game, Preset.Dx12, removeConfig: true, pinned: builds);
        Assert.Equal(what != "pinned", Is(game, "dxgi.dll", over));
        Kept(game, before ? other : null);
        Good(Work.Install(game, src, Preset.OptiScaler, pins));
    }

    /// <summary>Another mod over the name, on either route and with no update in between: it stays, and nothing counts the
    /// folder as installed. Another OptiScaler over ours is no other mod: the record stays, as it did.</summary>
    [Theory]
    [InlineData("Special K", true, false), InlineData("Special K", true, true), InlineData("Special K", false, false), InlineData("Special K", false, true)]
    [InlineData("", true, false), InlineData("", false, true), InlineData("OptiScaler", true, false), InlineData("OptiScaler", false, false)]
    public void AnotherModPutOverItOutlivesTheRecord(string product, bool opti, bool before)
    {
        var (game, src, pins) = Set("rso-mod", "d3d12.dll", "dxgi.dll", "winmm.dll");
        var (reSrc, rePins) = UninstallInvariantTests.ReShadePayloads("rso-mod");
        byte[] other = [9, 9, 9], mod = product.Length > 0 ? Build(product, "1.0") : Fixture.PeExporting(true, "Other");
        if (before) Put(game, "dxgi.dll", other);
        Report Install(bool o) => o ? Work.Install(game, src, Preset.OptiScaler, pins) : Work.Install(game, reSrc, Preset.Dx12, rePins);
        Good(Install(opti));
        Put(game, "dxgi.dll", mod);
        Good(Work.Uninstall(game, opti ? Preset.OptiScaler : Preset.Dx12, pinned: [rePins.ReShade64Sha]));
        Assert.True(Is(game, "dxgi.dll", mod));
        Assert.Equal(product != "OptiScaler" ? null : opti ? RouteFamily.OptiScaler : RouteFamily.ReShade, GameScanner.InstalledAs(game));
        if (product == "OptiScaler") return;
        Kept(game, before ? other : null);
        Good(Install(!opti));
        Good(Work.Uninstall(game, opti ? Preset.Dx12 : Preset.OptiScaler, pinned: [rePins.ReShade64Sha]));
        Assert.True(Is(game, "dxgi.dll", mod));
    }

    /// <summary>Another API within the ReShade route, refused: by the player's ReShade that comes back under another name, or
    /// since the game has no Vulkan. The install that is there stays whole, also when it is in another folder of the game.</summary>
    [Theory]
    [InlineData(Preset.Dx12, "d3d12.dll", false), InlineData(Preset.Dx12, "d3d12.dll", true), InlineData(Preset.Vulkan, null, false)]
    [InlineData(Preset.Vulkan, null, true)]
    public void ARefusedApiChangeLeavesTheInstallThere(Preset to, string? pick, bool elsewhere)
    {
        var (game, _, _) = Set("rso-api", "d3d11.dll", "d3d12.dll", "dxgi.dll");
        var (src, pins) = UninstallInvariantTests.ReShadePayloads("rso-api");
        var from = elsewhere ? Path.Combine(game, "bin") : game;
        Directory.CreateDirectory(from);
        foreach (var dir in new[] { from, game }.Distinct()) Versioned.Write(Path.Combine(dir, "dxgi.dll"), "ReShade", "6.5.1");
        if (elsewhere) File.Copy(Path.Combine(game, "Game.exe"), Path.Combine(from, "Old.exe"));
        Good(Work.Install(from, src, Preset.Dx11, pins, proxy: "dxgi.dll"));
        ApiChange(game, from, () => Work.Install(Path.Combine(game, "Game.exe"), src, to, pins, proxy: pick, tree: new GameTree(game, [])), refused: true);
        // Under the name that comes back it goes in.
        if (to == Preset.Dx12) ApiChange(game, from, () => Work.Install(game, src, to, pins), refused: false);
    }

    /// <summary>In a 32-bit game each API has a name of its own, so nothing has to be picked for that.</summary>
    [Fact]
    public void ARefusedApiChangeLeavesThe32BitInstallThere()
    {
        var game = Fixture.Temp("rso-api32");
        var exe = Path.Combine(game, "Game.exe");
        File.WriteAllBytes(exe, Fixture.PeWithImports(false, ["d3d9.dll", "d3d11.dll", "dxgi.dll"]));
        Versioned.Write(Path.Combine(game, "dxgi.dll"), "ReShade", "6.5.1");
        var (app, _) = UninstallInvariantTests.X86Release("rso-api32");
        var pins = new PayloadPins
        {
            AddonSha = "", AddonSize = 0, RuntimeSha = app.RuntimeSha, WeightsSha = app.WeightsSha,
            ReShade32Sha = app.ReShadeSha, D3d8To9Sha = app.D3d8To9Sha, BridgeVersion = "0.7.0",
        };
        Good(Work.Install(exe, app.Release, Preset.X86Dx11, pins));
        ApiChange(game, game, () => Work.Install(exe, app.Release, Preset.X86Dx9, pins), refused: true);
    }

    private static void ApiChange(string game, string from, Func<Report> install, bool refused)
    {
        Dictionary<string, string> Files() =>
            Directory.GetFiles(game, "*", SearchOption.AllDirectories).ToDictionary(f => f, Engine.HashFile);
        var before = Files();
        var report = install();
        Assert.True(refused == report.Failed, report.ToLog("install"));
        if (refused) Assert.Equal(before, Files());
        Assert.Equal(RouteFamily.ReShade, GameScanner.InstalledAs(from));
    }

    /// <summary>This project's 32-bit DLL of another version, copied over the one an install wrote or there before it: it has no
    /// version information, and is known by its export. It goes, and what the player had comes back.</summary>
    [Theory]
    [InlineData(true, "over"), InlineData(true, "over theirs"), InlineData(true, "before"), InlineData(true, "both")]
    [InlineData(false, "over"), InlineData(false, "over theirs"), InlineData(false, "before")]
    public void AnotherVersionOfOur32BitDllIsNotThePlayers(bool opti, string how)
    {
        var game = Fixture.Temp("rso-ours32");
        var exe = Path.Combine(game, "Game.exe");
        File.WriteAllBytes(exe, Fixture.PeWithImports(false, ["d3d11.dll", "dxgi.dll"]));
        var (src, pins) = OptiScalerRouteTests.Payloads("rso-ours32", "0.8.0-opennr");
        foreach (var name in new[] { "x86/dxgi.dll", "x86/OptiScalerDx9Host.exe" })
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes("stand-in " + name);
            Directory.CreateDirectory(Path.Combine(src, "x86"));
            File.WriteAllBytes(Path.Combine(src, name), bytes);
            ((Dictionary<string, string>)pins.OptiFiles)[name] = Engine.Sha(bytes);
        }
        var (app, builds) = UninstallInvariantTests.X86Release("rso-ours32");
        var rePins = new PayloadPins
        {
            AddonSha = "", AddonSize = 0, RuntimeSha = app.RuntimeSha, WeightsSha = app.WeightsSha,
            ReShade32Sha = app.ReShadeSha, D3d8To9Sha = app.D3d8To9Sha, BridgeVersion = "0.7.0",
        };
        byte[] older = Fixture.PeExporting(false, "OptiScalerX86Status"), other = [9, 9, 9];
        if (how == "over theirs") Put(game, "dxgi.dll", other);
        if (how is "before" or "both") Put(game, "dxgi.dll", older);
        Good(opti ? Work.Install(exe, src, Preset.OptiScaler, pins, api: GraphicsApi.D3D11) : Work.Install(exe, app.Release, Preset.X86Dx11, rePins));
        if (how != "before") Put(game, "dxgi.dll", [.. older, 0]);
        Good(Work.Uninstall(exe, opti ? Preset.OptiScaler : Preset.X86Dx11, pinned: builds,
            optiBuilds: new HashSet<string> { Engine.Sha(older), Engine.Sha([.. older, 0]) }));
        Assert.Null(GameScanner.InstalledAs(game));
        Assert.Equal(how == "over theirs", File.Exists(Path.Combine(game, "dxgi.dll")));
        if (how == "over theirs") Assert.True(Is(game, "dxgi.dll", other));
        Kept(game, null);
    }

    /// <summary>What a mod's file over ours leaves of the one it displaced: that one, in the backup folder.</summary>
    private static void Kept(string game, byte[]? bytes)
    {
        var dir = Path.Combine(game, Engine.BackupDir);
        var kept = Directory.Exists(dir) ? Directory.GetFiles(dir, "*", SearchOption.AllDirectories) : [];
        Assert.Equal(bytes is null ? 0 : 1, kept.Length);
        if (bytes is not null) Assert.Equal(bytes, File.ReadAllBytes(kept[0]));
    }

    private static byte[] Build(string product, string version)
    {
        var file = Path.Combine(Fixture.Temp("rso-build"), "a.dll");
        Versioned.Write(file, product, version);
        return File.ReadAllBytes(file);
    }

    /// <summary>The file an install wrote as the real one is: with version information, and recorded so.</summary>
    private static void Dress(string game, string name, string product, string version)
    {
        Versioned.Write(Path.Combine(game, name), product, version);
        var m = Manifest.Decode(Engine.Read(Path.Combine(game, Engine.ManifestNameX64)));
        m.Entries.Single(e => e.Name == name).Hash = Engine.HashFile(Path.Combine(game, name));
        Manifest.WriteAtomic(game, m);
    }

    /// <summary>An install clears an earlier one in another folder of the game first: not when it is going to be refused.</summary>
    [Fact]
    public void ARefusedInstallLeavesTheOneInAnotherFolder()
    {
        var (game, src, pins) = Set("rso-tree", "opengl32.dll");
        var bin = Path.Combine(game, "bin");
        Directory.CreateDirectory(bin);
        File.Copy(Path.Combine(game, "Game.exe"), Path.Combine(bin, "Old.exe"));
        Good(Work.Install(bin, src, Preset.OptiScaler, pins, api: GraphicsApi.OpenGL));
        Put(game, "opengl32.dll", ReShade);
        var tree = new GameTree(game, []);
        var exe = Path.Combine(game, "Game.exe");
        Assert.Equal([bin], Work.InstalledElsewhere(exe, Preset.OptiScaler, tree));
        var report = Work.Install(exe, src, Preset.OptiScaler, pins, api: GraphicsApi.OpenGL, tree: tree);
        Assert.True(report.Failed, report.ToLog("install"));
        Assert.Equal(RouteFamily.OptiScaler, GameScanner.InstalledAs(bin));
        // Moved out as the message says, it goes in and the other comes out.
        File.Delete(Path.Combine(game, "opengl32.dll"));
        Good(Work.Install(exe, src, Preset.OptiScaler, pins, api: GraphicsApi.OpenGL, tree: tree));
        Assert.Null(GameScanner.InstalledAs(bin));
    }
}
