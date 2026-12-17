using System.Diagnostics;
using System.Text;

namespace AmdNr.Core.Tests;

/// <summary>The Linux rules that are plain functions of text and names, with what the programs there really write.</summary>
public class LinuxRulesTests
{
    private static string J(string s) => s.Replace(@"\", "/");

    [Fact]
    public void ANameIsFoundInAnyCaseAndTheExactOneWins()
    {
        var disk = new Dictionary<string, string[]>
        {
            ["/g"] = ["binaries", "Binaries", "engine"], ["/g/Binaries"] = ["win64"], ["/g/Binaries/win64"] = ["Game.EXE", "game.exe"],
            ["/g/binaries"] = [], ["/g/engine"] = ["PLUGINS"],
        };
        IEnumerable<string> Names(string dir) => disk.GetValueOrDefault(J(dir), []);
        Assert.Equal("/g/Binaries/win64/game.exe", J(Disk.Spelled("/g", @"Binaries\Win64\game.exe", Names)!));
        Assert.Equal("/g/Binaries/win64/Game.EXE", J(Disk.Spelled("/g", "Binaries/WIN64/GAME.exe", Names)!));
        Assert.Equal("/g/engine/PLUGINS", J(Disk.Spelled("/g", @"Engine\Plugins", Names)!));
        Assert.Null(Disk.Spelled("/g", @"bin\x64", Names));
        Assert.Equal(["DXGI.dll"], Disk.OtherSpellings(["DXGI.dll", "winmm.dll", "Game.exe"], ["dxgi.dll", "winmm.dll"]));
    }

    [Fact]
    public void LinksAreFollowedToTheRealFolderAndARingEnds()
    {
        var links = new Dictionary<string, string>
        {
            ["/home"] = "var/home", ["/var/home/me/.steam/steam"] = "/home/me/.local/share/Steam", ["/ring"] = "/ring",
        };
        string? Target(string p) => links.GetValueOrDefault(J(p[(Path.GetPathRoot(p)!.Length - 1)..]));
        string Follow(string p) => J(Disk.Follow(p, Target)[2..]);
        Assert.Equal("/var/home/me/.local/share/Steam/steamapps", Follow("/home/me/.steam/steam/steamapps"));
        Assert.Equal("/ring/x", Follow("/ring/x"));
        Assert.Equal("/games/A b", Follow("/games/A b"));
    }

    [Fact]
    public void TheMountOfAFolderSaysReadOnlyAndNtfs()
    {
        string[] mounts =
        [
            "/dev/nvme0n1p2 / btrfs rw,relatime,compress=zstd:3 0 0", "tmpfs /run tmpfs rw,nosuid 0 0",
            @"/dev/sda1 /run/media/me/Jogos\040do\040PC ntfs3 ro,nosuid,nodev,uid=1000 0 0", "/dev/sdb1 /run/media/me/Jogos ext4 rw 0 0",
        ];
        var windows = Mounts.Find(mounts, "/run/media/me/Jogos do PC/Game/bin")!;
        Assert.True(windows is { ReadOnly: true, Ntfs: true, Point: "/run/media/me/Jogos do PC" });
        Assert.True(Mounts.Find(mounts, "/run/media/me/Jogos/Game") is { ReadOnly: false, Type: "ext4" });
        Assert.Equal("/", Mounts.Find(mounts, "/home/me")!.Point);
    }

    /// <summary>A prefix's registry as the wineserver writes it.</summary>
    private const string Reg = "WINE REGISTRY Version 2\n;; All keys relative to \\\\User\\\\S-1-5-21-0-0-0-1000\n\n#arch=win64\n\n"
        + "[Software\\\\Wine\\\\AppDefaults\\\\other.exe\\\\DllOverrides] 1700000000\n#time=1da1766e7a2c000\n\"dxgi\"=\"builtin\"\n\n"
        + "[Volatile Environment] 1700000000\n\"NAME\"=\"Jo\\xe3o\"\n";

    [Fact]
    public void TheRegistryGetsOneSettingForOneExecutableAndGivesItBackByteForByte()
    {
        var set = WineRegistry.Set(Reg, "Game.exe", "winmm", WineRegistry.Ours);
        Assert.StartsWith(Reg, set);
        Assert.Equal("native,builtin", WineRegistry.Get(set, "game.EXE", "WINMM"));
        Assert.Null(WineRegistry.Get(set, "other.exe", "winmm"));
        Assert.Contains("[Software\\\\Wine\\\\AppDefaults\\\\Game.exe\\\\DllOverrides] ", set);
        Assert.Equal(Reg, WineRegistry.Set(set, "Game.exe", "winmm", null));

        // Two names in one section, one out, then the other; and the person's own value put back.
        var two = WineRegistry.Set(set, "Game.exe", "dinput8", WineRegistry.Ours);
        Assert.Equal(set, WineRegistry.Set(two, "Game.exe", "dinput8", null));
        var changed = WineRegistry.Set(Reg, "other.exe", "dxgi", WineRegistry.Ours);
        Assert.Equal(Reg, WineRegistry.Set(changed, "other.exe", "dxgi", "builtin"));
        // The wineserver adds its #time line when it writes the file again: the section still goes whole.
        var rewritten = set.Replace("\"winmm\"", "#time=1dc0000000000000\n\"winmm\"");
        Assert.Equal(Reg, WineRegistry.Set(rewritten, "Game.exe", "winmm", null));
        // Windows line ends stay Windows line ends.
        var crlf = Reg.Replace("\n", "\r\n");
        Assert.DoesNotContain("[^\r]\n", WineRegistry.Set(crlf, "Game.exe", "winmm", WineRegistry.Ours));
        Assert.Equal(crlf, WineRegistry.Set(WineRegistry.Set(crlf, "Game.exe", "winmm", WineRegistry.Ours), "Game.exe", "winmm", null));
    }

    [Fact]
    public void ANameWithAccentsIsWrittenTheWayWineReadsIt()
    {
        // server/unicode.c: \x and as few digits as will do, all four before another hex digit.
        Assert.Equal(@"A\x00e7a\x00e3o.exe", WineRegistry.Escape("Açaão.exe").Replace(@"\xe3o", @"\x00e3o"));
        Assert.Equal(@"\x00e9a \xe9z [x]\\".Replace("[x]", @"\[x\]"), WineRegistry.Escape(@"éa éz [x]\", '[', ']'));
        var set = WineRegistry.Set(Reg, "Ação.exe", "dxgi", WineRegistry.Ours);
        Assert.Equal(WineRegistry.Ours, WineRegistry.Get(set, "Ação.exe", "dxgi"));
        Assert.True(set.All(c => c < 128));
    }

    [Fact]
    public void YamlAsLutrisAndBottlesWriteIt()
    {
        var y = Yaml.Parse("""
            game:
              args: ''
              exe: /home/me/Games/a-very-long-prefix-name/drive_c/Program Files (x86)/Some Publisher/The
                Game That Has A Long Name/Game.exe
              prefix: '/home/me/it''s'
            game_slug: the-game
            wine:
              overrides:
                dxgi: n,b
            list:
            - one: 1
            External_Programs:
              0c3a-11:
                name: "Jogo: A\xE7\xE3o"
                path: C:\Games\Jogo\Jogo.exe
                removed: false
            """);
        Assert.Equal("/home/me/Games/a-very-long-prefix-name/drive_c/Program Files (x86)/Some Publisher/The Game That Has A Long Name/Game.exe", y["game"]!["exe"]!.Value);
        Assert.Equal("/home/me/it's", y["game"]!["prefix"]!.Value);
        Assert.Equal("the-game", y["game_slug"]!.Value);
        Assert.Equal("n,b", y["wine"]!["overrides"]!["dxgi"]!.Value);
        var program = y["External_Programs"]!.Children.Values.Single();
        Assert.Equal("Jogo: Ação", program["name"]!.Value);
        Assert.Equal(@"C:\Games\Jogo\Jogo.exe", program["path"]!.Value);
    }

    [Fact]
    public void TheLaunchLineNamesWhatWentIn()
    {
        Assert.Equal("WINEDLLOVERRIDES=\"winmm=n,b;dinput8=n,b\" %command%", LinuxSetup.LineFor(["winmm.dll", "dinput8.dll"]));
        Assert.Equal("dxgi=n,b", LinuxSetup.ValueFor(["dxgi.dll"]));
    }

    /// <summary>The version resource read off the file says what Windows says, on every DLL of this Windows' first hundred.</summary>
    [Fact]
    public void TheVersionOfADllIsWhatWindowsReads()
    {
        var compared = 0;
        foreach (var dll in Directory.EnumerateFiles(Environment.SystemDirectory, "*.dll").Take(400))
        {
            PeVersion read;
            FileVersionInfo w;
            try { (read, w) = (PeVersion.Read(dll), FileVersionInfo.GetVersionInfo(dll)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            // A DLL without numbers of its own may have them in a .mui beside it, which is not read here.
            if (read.File is null) continue;
            Assert.Equal((dll, new Version(w.FileMajorPart, w.FileMinorPart, w.FileBuildPart)), (dll, read.File));
            compared++;
        }
        Assert.True(compared > 100, $"{compared}");
        var ours = Path.Combine(Fixture.Temp("pe-version"), "dxgi.dll");
        Versioned.Write(ours, "OptiScaler", "v0.8.0-opennr");
        Assert.True(PeVersion.Read(ours) is { Product: "OptiScaler", ProductVersion: "v0.8.0-opennr" }, $"{PeVersion.Read(ours)}");
        File.WriteAllText(ours, "not a DLL");
        Assert.Null(PeVersion.Read(ours).Product);
    }

    [Fact]
    public void WhatTheMachineIsMissingIsSaidAndWhatIsUnknownIsNot()
    {
        string Said(string? driver, bool? radeon, string[]? drivers)
        {
            var r = new Report();
            LinuxChecks.Machine(r, driver, radeon, drivers);
            Assert.False(r.Failed);
            return r.ToLog("");
        }
        Assert.Contains("vulkan-radeon", Said("Linux 7.1", true, ["nvidia_icd.json"]));
        Assert.Contains("older than 26.2", Said("Mesa 25.3.4-1", true, ["radeon_icd.x86_64.json"]));
        Assert.DoesNotContain("warn", Said("Mesa 26.3.1-arch3.5", true, ["radeon_icd.x86_64.json"]));
        Assert.DoesNotContain("warn", Said("Linux 7.1", null, null));
        Assert.Contains("No AMD Radeon", Said("Mesa 26.3.1", false, null));
    }

    [Fact]
    public void AProtonIsJudgedByItsVkd3dNotItsName()
    {
        var prefix = Fixture.Temp("proton-interop");
        Assert.Null(LinuxChecks.HasInterop(prefix));
        var core = OnLinux.Write(prefix, "drive_c/windows/system32/d3d12core.dll", "an old one");
        Assert.False(LinuxChecks.HasInterop(prefix));
        File.WriteAllBytes(core, [.. Encoding.ASCII.GetBytes(new string('x', 1_100_000)), .. LinuxChecks.Interop, 1, 2]);
        Assert.True(LinuxChecks.HasInterop(prefix));
    }

    [Fact]
    public void TheDownloadsFolderIsInTheLanguageOfTheSystem()
    {
        var home = Fixture.Temp("xdg");
        OnLinux.Write(home, ".config/user-dirs.dirs", "# a comment\nXDG_DESKTOP_DIR=\"$HOME/Área de Trabalho\"\nXDG_DOWNLOAD_DIR=\"$HOME/Transferências\"\n");
        OnLinux.Run(home, () => Assert.Equal(home + "/Transferências", PayloadCache.XdgDownloads()));
    }
}
