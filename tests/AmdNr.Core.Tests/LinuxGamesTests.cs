namespace AmdNr.Core.Tests;

/// <summary>The launchers' own files, as each writes them, in a home made for the test; and the games running in a /proc
/// made for it.</summary>
public class LinuxGamesTests
{
    private static string Game(string home, string relative)
    {
        var exe = OnLinux.Write(home, relative, "");
        File.WriteAllBytes(exe, Fixture.PeWithImports(true, ["d3d12.dll"]));
        return exe;
    }

    private static string Json(string path) => path.Replace(@"\", @"\\");

    [Fact]
    public void SteamIsFoundHoweverItWasInstalledAndEachGameOnce()
    {
        var home = Fixture.Temp("linux-steam");
        var flatpak = ".var/app/com.valvesoftware.Steam/.local/share/Steam";
        foreach (var (root, id, name) in new[] { (".local/share/Steam", "10", "Nativo"), (flatpak, "20", "No Flatpak"), ("snap/steam/common/.local/share/Steam", "30", "No Snap") })
        {
            OnLinux.Write(home, $"{root}/steamapps/appmanifest_{id}.acf", $"\"AppState\"\n{{\n\t\"appid\"\t\t\"{id}\"\n\t\"name\"\t\t\"{name}\"\n\t\"installdir\"\t\t\"{name}\"\n}}\n");
            Game(home, $"{root}/steamapps/common/{name}/Game.exe");
            // The Flatpak's list names the folder as the sandbox sees it, which is not there outside.
            OnLinux.Write(home, $"{root}/steamapps/libraryfolders.vdf", "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"/home/nobody/.local/share/Steam\"\n\t}\n}\n");
        }
        Game(home, $"{flatpak}/steamapps/common/Proton - Experimental/proton.exe");
        OnLinux.Write(home, $"{flatpak}/steamapps/compatdata/20/pfx/user.reg", "WINE REGISTRY Version 2\n");
        OnLinux.Run(home, () =>
        {
            Assert.Equal(["Nativo", "No Flatpak", "No Snap"], GameScanner.ScanAll().Select(g => g.Name).Order());
            Assert.EndsWith(Path.Combine("compatdata", "20", "pfx"), LinuxGames.All().Single(g => g.Id == "20").Prefix);
            Assert.Null(LinuxGames.All().Single(g => g.Id == "10").Prefix);
        });
    }

    [Fact]
    public void HeroicsEpicGogAmazonAndOwnGames()
    {
        var home = Fixture.Temp("linux-heroic");
        string Dir(string name) => Json(Path.GetDirectoryName(Game(home, $"Games/Heroic/{name}/Game.exe"))!);
        const string h = ".config/heroic/";
        OnLinux.Write(home, h + "legendaryConfig/legendary/installed.json",
            $$$"""{"Ginger":{"app_name":"Ginger","title":"Cyberpunk 2077","install_path":"{{{Dir("Cyberpunk 2077")}}}","platform":"Windows","is_dlc":false},"Dlc":{"title":"x","install_path":"{{{Dir("Dlc")}}}","is_dlc":true}}""");
        OnLinux.Write(home, h + "gog_store/installed.json",
            $$$"""{"installed":[{"platform":"windows","executable":"","install_path":"{{{Dir("Witcher 3")}}}","appName":"1207664663"},{"platform":"linux","install_path":"{{{Dir("Native")}}}","appName":"1"}]}""");
        OnLinux.Write(home, h + "store_cache/gog_library.json", """{"games":[{"app_name":"1207664663","title":"The Witcher 3"}]}""");
        OnLinux.Write(home, h + "nile_config/nile/installed.json", $$$"""[{"id":"amzn1.x","version":"1","path":"{{{Dir("New World")}}}","size":1}]""");
        OnLinux.Write(home, h + "nile_config/nile/library.json", """[{"id":"amzn1.x","product":{"title":"New World"}}]""");
        var own = Game(home, "Games/Meu Jogo/bin/x64/Meu.exe");
        OnLinux.Write(home, h + "sideload_apps/library.json",
            $$$"""{"games":[{"app_name":"abc","title":"Meu Jogo","install":{"executable":"{{{Json(own)}}}","platform":"Windows"}}]}""");
        var prefix = Path.Combine(home, "Games", "Heroic", "Prefixes", "Cyberpunk 2077");
        OnLinux.Write(prefix, "pfx/user.reg", "WINE REGISTRY Version 2\n");
        OnLinux.Write(home, h + "GamesConfig/Ginger.json", $$$"""{"Ginger":{"winePrefix":"{{{Json(prefix)}}}","wineVersion":{"type":"proton"}},"version":"v0"}""");
        OnLinux.Write(home, h + "config.json", "not json at all");
        OnLinux.Run(home, () =>
        {
            var all = LinuxGames.All();
            Assert.Equal(["Cyberpunk 2077", "Meu Jogo", "New World", "The Witcher 3"], all.Select(g => g.Game.Name).Order());
            Assert.Equal(Path.Combine(prefix, "pfx"), all.Single(g => g.Game.Name == "Cyberpunk 2077").Prefix);
            Assert.Equal("gog/1207664663", all.Single(g => g.Game.Platform == GamePlatform.Gog).Id);
            Assert.Equal(Path.Combine(home, "Games", "Meu Jogo"), all.Single(g => g.Game.Name == "Meu Jogo").Game.InstallPath);
            Assert.Equal("Meu Jogo", LinuxGames.For(Path.GetDirectoryName(own)!)!.Game.Name);
        });
    }

    [Fact]
    public void LutrisAndBottles()
    {
        var home = Fixture.Temp("linux-lutris");
        var lutris = Game(home, "Games/control/drive_c/GOG Games/Control/Game.exe");
        var prefix = Path.Combine(home, "Games", "control");
        OnLinux.Write(prefix, "user.reg", "WINE REGISTRY Version 2\n");
        OnLinux.Write(home, ".config/lutris/games/control-ultimate-edition-1700000000.yml", $"game:\n  exe: {lutris}\n  prefix: {prefix}\n");
        OnLinux.Write(home, ".config/lutris/games/native-1700000001.yml", "game:\n  exe: /usr/bin/native\n");
        var unreal = Game(home, ".var/app/com.usebottles.bottles/data/bottles/bottles/Jogos/drive_c/Games/Jusant/ASC/Binaries/Win64/ASC-Win64-Shipping.exe");
        Directory.CreateDirectory(Path.Combine(home, ".var/app/com.usebottles.bottles/data/bottles/bottles/Jogos/drive_c/Games/Jusant/Engine"));
        OnLinux.Write(home, ".var/app/com.usebottles.bottles/data/bottles/bottles/Jogos/bottle.yml",
            "Name: Jogos\nExternal_Programs:\n  1b2c-3d:\n    executable: ASC-Win64-Shipping.exe\n    name: Jusant\n    path: C:\\Games\\Jusant\\ASC\\Binaries\\Win64\\ASC-Win64-Shipping.exe\n");
        OnLinux.Run(home, () =>
        {
            var all = LinuxGames.All();
            var control = all.Single(g => g.Launcher == LinuxLauncher.Lutris);
            Assert.Equal(("Control Ultimate Edition", Path.GetDirectoryName(lutris), prefix), (control.Game.Name, control.Game.InstallPath, control.Prefix));
            var jusant = all.Single(g => g.Launcher == LinuxLauncher.Bottles);
            Assert.Equal("Jusant", Path.GetFileName(jusant.Game.InstallPath));
            Assert.True(Engine.IsInside(jusant.Game.InstallPath, unreal));
            // A game no launcher names, installed by hand into a prefix.
            var loose = Game(home, "wine/drive_c/Jogos/Solto/Solto.exe");
            Assert.Null(LinuxGames.For(Path.GetDirectoryName(loose)!));
            OnLinux.Write(home, "wine/user.reg", "WINE REGISTRY Version 2\n");
            Assert.Equal(Path.Combine(home, "wine"), LinuxGames.For(Path.GetDirectoryName(loose)!)!.Prefix);
        });
    }

    /// <summary>A /proc with one process in it.</summary>
    private static void Process(string home, int pid, string[] args, string maps = "", string environ = "")
    {
        OnLinux.Write(home, $"proc/{pid}/cmdline", string.Join('\0', args) + "\0");
        OnLinux.Write(home, $"proc/{pid}/maps", maps);
        OnLinux.Write(home, $"proc/{pid}/environ", environ);
    }

    [Fact]
    public void AGameUnderProtonIsSeenByWhatItHasMapped()
    {
        var home = Fixture.Temp("linux-proc");
        var exe = Game(home, "lib/steamapps/common/Jogo A/bin/x64/Game.exe");
        var other = Game(home, "lib/steamapps/common/Jogo B/bin/x64/Game.exe");
        var dll = OnLinux.Write(home, "lib/steamapps/common/Jogo A/bin/x64/dxgi.dll", "x");
        string Line(string path) => $"7f0000000000-7f0000001000 r--p 00000000 00:2a 1234                       {path}\n";
        // Steam's reaper and the Proton script name the game too; the game is what counts when it is there.
        Process(home, 900001, ["/home/me/reaper", "SteamLaunch", "AppId=1", "--", "proton", "waitforexitandrun", exe]);
        Process(home, 900002, [@"Z:\lib\steamapps\common\Jogo A\bin\x64\Game.exe", "-fullscreen"], Line(exe) + Line(dll) + Line("[heap]"), $"WINEPREFIX={home}/pfx\0");
        Process(home, 900003, ["/usr/bin/firefox"], Line(exe));
        OnLinux.Run(home, () =>
        {
            var running = Work.RunningFrom(exe, Preset.OptiScaler);
            Assert.Equal(["Game.exe (PID 900002)"], running.Select(r => r.Name));
            Assert.Empty(Work.RunningFrom(other, Preset.OptiScaler));
            Assert.True(Engine.IsLocked(dll));
            Assert.False(Engine.IsLocked(other));
            Assert.True(LinuxProcesses.InUse(Path.Combine(home, "pfx")));
            Assert.False(LinuxProcesses.InUse(Path.Combine(home, "other")));
        });
    }

    [Fact]
    public void AFlatpakSteamAndANoexecDiskAreSeenToo()
    {
        static LinuxProcesses.Process P(string[] args, string[] files, string? cwd = null) => new(1, args, [.. files], cwd, null);
        const string game = "/home/me/.var/app/com.valvesoftware.Steam/.local/share/Steam/steamapps/common/Game/Game.exe";
        Assert.True(LinuxProcesses.Uses(P([@"S:\x"], ["/home/me/.local/share/Steam/steamapps/common/Game/Game.exe"]), game));
        // Nothing mapped: the command line, whichever way it names the game.
        Assert.True(LinuxProcesses.Uses(P([@"Z:\games\Game\GAME.exe"], []), "/games/Game/Game.exe"));
        Assert.True(LinuxProcesses.Uses(P(["Game.exe"], [], "/games/Game/"), "/games/Game/Game.exe"));
        Assert.False(LinuxProcesses.Uses(P(["Game.exe"], [], "/games/Other"), "/games/Game/Game.exe"));
        Assert.False(LinuxProcesses.Uses(P([@"C:\windows\system32\services.exe"], []), "/games/Game/Game.exe"));
    }

    [Fact]
    public void NothingIsSetInAPrefixThatIsRunningAndTheLineIsGivenInstead()
    {
        var home = Fixture.Temp("linux-busy");
        var exe = Game(home, ".local/share/Steam/steamapps/common/Jogo/Game.exe");
        OnLinux.Write(home, ".local/share/Steam/steamapps/appmanifest_7.acf", "\"AppState\"\n{\n\t\"appid\"\t\t\"7\"\n\t\"name\"\t\t\"Jogo\"\n\t\"installdir\"\t\t\"Jogo\"\n}\n");
        var reg = OnLinux.Write(home, ".local/share/Steam/steamapps/compatdata/7/pfx/user.reg", "WINE REGISTRY Version 2\n\n#arch=win64\n");
        Process(home, 900010, [@"C:\windows\system32\winedevice.exe"], "", $"WINEPREFIX={Path.GetDirectoryName(reg)}\0");
        OnLinux.Run(home, () =>
        {
            var dir = Path.GetDirectoryName(exe)!;
            var busy = LinuxSetup.Install(dir, exe, ["winmm.dll"]);
            Assert.Equal((LaunchNeed.Line, LinuxLauncher.Steam), (busy.Need, busy.Launcher));
            Assert.NotNull(busy.Problem);
            Assert.DoesNotContain("winmm", File.ReadAllText(reg));
            // Proton loads a dxgi.dll beside the game by itself.
            Assert.Equal(LaunchNeed.Nothing, LinuxSetup.Install(dir, exe, ["dxgi.dll"]).Need);

            Directory.Delete(Path.Combine(home, "proc", "900010"), recursive: true);
            Assert.Equal(LaunchNeed.Nothing, LinuxSetup.Install(dir, exe, ["winmm.dll"]).Need);
            Assert.Equal(LaunchNeed.Nothing, LinuxSetup.Look(dir, exe, ["winmm.dll"]).Need);
            Assert.Empty(LinuxSetup.Uninstall(dir));
            Assert.Equal("WINE REGISTRY Version 2\n\n#arch=win64\n", File.ReadAllText(reg));
        });
    }
}
