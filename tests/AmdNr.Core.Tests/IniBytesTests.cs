using System.Runtime.InteropServices;
using System.Text;
using AmdNr.Core;

namespace AmdNr.Core.Tests;

/// <summary>A player's ini saved as ANSI: every byte nobody asked to change stays, through every route that edits one. And
/// an ini is replaced in one step, never written over a piece at a time.</summary>
public class IniBytesTests
{
    /// <summary>"; configuração" and a preset with an accent, one byte a letter.</summary>
    private static readonly byte[] Ansi = Encoding.Latin1.GetBytes("; configuração\r\n[GENERAL]\r\nPresetPath=.\\Ação.ini\r\n");

    private static void Kept(string ini) => Assert.True(File.ReadAllBytes(ini).AsSpan().IndexOf(Ansi) >= 0, Encoding.Latin1.GetString(File.ReadAllBytes(ini)));

    private static void Good(Report report) => Assert.False(report.Failed, report.ToLog("report"));

    [Fact]
    public void AnyBytesComeBackAsTheyWere()
    {
        foreach (var bytes in new byte[][] { [], Ansi, [0xEF, 0xBB, 0xBF, (byte)'[', (byte)'A', (byte)']'], [0xC3], [0xE2, 0x82], [0xED, 0xB0, 0x80], [0xF0, 0x9F, 0x98, 0x80, 0xFF],
                     Encoding.UTF8.GetBytes("ação 日本 😀"), [.. Encoding.UTF8.GetBytes("ação"), 0xE7, 0xE3] })
            Assert.Equal(bytes, Engine.IniBytes(Engine.IniText(bytes)));
        var random = new Random(3);
        for (var i = 0; i < 2000; i++)
        {
            var bytes = new byte[random.Next(40)];
            random.NextBytes(bytes);
            if (bytes is [0xFF, 0xFE, ..]) continue;
            Assert.Equal(bytes, Engine.IniBytes(Engine.IniText(bytes)));
        }
        // A key set in one is UTF-8, as the programs that read these files take it.
        Assert.Equal([.. Encoding.Latin1.GetBytes("; ç\n\n[A]\n"), .. Encoding.UTF8.GetBytes("k=é\n")],
            Engine.IniBytes(Engine.SetIni(Engine.IniText([(byte)';', (byte)' ', 0xE7, (byte)'\n']), "A", "k", "é")));
    }

    [Fact]
    public void In64BitAnd32BitGames()
    {
        var game = Fixture.Temp("ansi-x64");
        File.WriteAllBytes(Path.Combine(game, "Game.exe"), Fixture.PeWithImports(true, ["d3d11.dll", "dxgi.dll"]));
        File.WriteAllBytes(Path.Combine(game, "ReShade.ini"), Ansi);
        var (src, pins) = UninstallInvariantTests.ReShadePayloads("ansi-x64");
        Good(Work.Install(game, src, Preset.Dx11, pins, proxy: "dxgi.dll"));
        Kept(Path.Combine(game, "ReShade.ini"));

        var x86 = Fixture.Temp("ansi-x86");
        File.WriteAllBytes(Path.Combine(x86, "Game.exe"), Fixture.Pe(false));
        File.WriteAllBytes(Path.Combine(x86, "ReShade.ini"), Ansi);
        var (installer, _) = UninstallInvariantTests.X86Release("ansi-x86");
        installer.Install(Path.Combine(x86, "Game.exe"), "D3D9");
        Kept(Path.Combine(x86, "ReShade.ini"));
    }

    [Fact]
    public void InFiveM()
    {
        var app = Path.Combine(Fixture.Temp("ansi-fivem"), "FiveM", "FiveM.app");
        foreach (var file in new[] { @"plugins\x.txt", @"data\cache\subprocess\FiveM_b3751_GTAProcess.exe", "CitizenFX.ini" })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(app, file))!);
            File.WriteAllBytes(Path.Combine(app, file), Fixture.Pe(true));
        }
        File.WriteAllBytes(Path.Combine(app, "plugins", "ReShade.ini"), Ansi);
        var (src, pins) = UninstallInvariantTests.ReShadePayloads("ansi-fivem");
        Good(Work.Install(app, src, Preset.FiveM, pins));
        Kept(Path.Combine(app, "plugins", "ReShade.ini"));
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateHardLinkW(string link, string existing, IntPtr security);

    /// <summary>The OptiScaler.ini the player changed, given a key by a reinstall. A second name for the old file sees a write
    /// over it.</summary>
    [Fact]
    public void AKeptOptiScalerIniInOneStep()
    {
        var game = Fixture.Temp("ansi-opti");
        File.WriteAllBytes(Path.Combine(game, "Game.exe"), Fixture.PeWithImports(true, ["d3d12.dll"]));
        var (src, pins) = OptiScalerRouteTests.Payloads("ansi-opti");
        Good(Work.Install(game, src, Preset.OptiScaler, pins));
        var ini = Path.Combine(game, Work.OptiScalerIni);
        byte[] theirs = [.. File.ReadAllBytes(ini), .. Ansi];
        File.WriteAllBytes(ini, theirs);
        var link = Path.Combine(Fixture.Temp("ansi-link"), "link.ini");
        Assert.True(CreateHardLinkW(link, ini, IntPtr.Zero));

        pins.OpenRr = false;
        Good(Work.Install(game, src, Preset.OptiScaler, pins));
        Assert.Equal("false", Engine.Trim(Engine.GetIni(Engine.ReadIni(ini), "OpenNR-RR", "Enabled")));
        Kept(ini);
        Assert.Equal(theirs, File.ReadAllBytes(link));
        Assert.False(File.Exists(ini + ".tmp"));
    }

    /// <summary>The settings taken out of one game and put into another.</summary>
    [Fact]
    public void ThroughAnExport()
    {
        var (from, to) = (Fixture.Temp("ansi-from"), Fixture.Temp("ansi-to"));
        File.WriteAllBytes(Path.Combine(from, "amd-nr.ini"), Ansi);
        var zip = Path.Combine(from, "x" + SettingsTransfer.Extension);
        Assert.True(SettingsTransfer.Export(from, RouteFamily.ReShade, "Game", "1", zip));
        SettingsTransfer.Import(zip, to, RouteFamily.ReShade, Path.Combine(to, "backup"));
        Assert.Equal(Ansi, File.ReadAllBytes(Path.Combine(to, "amd-nr.ini")));
    }
}
