using AmdNr.Core;

namespace AmdNr.Core.Tests;

/// <summary>OpenSR's ACO runtime for an RX 9000 on Windows: OpenSrRuntimeAco.dll beside OpenSrRuntime.dll, its kernels in
/// opensr-aco\ and their records two folders below.</summary>
public class OpenSrAcoTests
{
    private static readonly string[] Stand =
        [Work.OpenSrRuntimeName, "opensr/osr_pack.spv", Work.OpenSrAcoRuntimeName, "opensr-aco/rrl_blk.spv",
         "opensr-aco.aco.gfx1200/001dd42248468e76.osra", "opensr-aco.aco.gfx1201/001dd42248468e76.osra"];

    [Fact]
    public void ItsFilesAreOursAndDownloadedOnDemand()
    {
        Assert.Contains(PayloadManifest.OpenSrAcoComponent, PayloadManifest.OpenSrFgComponents);
        Assert.Contains(PayloadManifest.OpenSrAcoComponent, PayloadManifest.OnDemand);
        foreach (var path in Stand) Assert.True(Engine.IsAllowed(Work.OpenSrFgDestination(path)!), path);
        Assert.Equal("opensr-aco/aco/gfx1201/x.osra", Work.OpenSrFgDestination("opensr-aco.aco.gfx1201/x.osra"));
        Assert.Null(Work.OpenSrFgDestination("opensr-aco.aco.gfx1100/x.osra"));
        Assert.False(Engine.IsAllowed("opensr-aco/aco/gfx1100/x.osra"));
    }

    /// <summary>With AMDNR_TEST_OPENSR_ACO_DIR set to a folder holding the real OpenSrRuntimeAco.dll and opensr-aco\, with
    /// those in place of the stand-ins.</summary>
    [Fact]
    public void ItGoesInWithOpenSrAndComesOutWithoutItOrOnUninstall()
    {
        var (src, pins) = OptiScalerRouteTests.Payloads("sf-aco", "0.7.0-opennr");
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        void Stage(string path, byte[] bytes)
        {
            var to = Path.Combine(src, path);
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.WriteAllBytes(to, bytes);
            files[path] = Engine.Sha(bytes);
        }
        foreach (var path in Stand) Stage(path, System.Text.Encoding.UTF8.GetBytes($"stand-in {path}"));
        if (Environment.GetEnvironmentVariable("AMDNR_TEST_OPENSR_ACO_DIR") is { Length: > 0 } real)
        {
            foreach (var path in Stand.Where(p => p.StartsWith("opensr-aco", StringComparison.Ordinal))) files.Remove(path);
            Stage(Work.OpenSrAcoRuntimeName, File.ReadAllBytes(Path.Combine(real, Work.OpenSrAcoRuntimeName)));
            foreach (var file in Directory.GetFiles(Path.Combine(real, "opensr-aco"), "*", SearchOption.AllDirectories))
                Stage(Path.GetDirectoryName(Path.GetRelativePath(real, file))!.Replace('\\', '.').Replace('/', '.') + "/" + Path.GetFileName(file), File.ReadAllBytes(file));
            Assert.True(files.Count > 356);
        }
        (pins.OpenSrFiles, pins.OpenSrVersion) = (files, "0.1.6");

        var game = Fixture.Temp("sf-aco");
        File.WriteAllBytes(Path.Combine(game, "Game.exe"), Fixture.PeWithImports(true, ["d3d12.dll"]));
        bool Here(string name) => Path.Exists(Path.Combine(game, name));
        void Gone()
        {
            Assert.False(Here(Work.OpenSrRuntimeName));
            Assert.False(Here(Work.OpenSrAcoRuntimeName));
            Assert.False(Here("opensr-aco"));
        }

        pins.OpenSr = true;
        var report = Work.Install(game, src, Preset.OptiScaler, pins);
        Assert.False(report.Failed, report.ToLog("install"));
        foreach (var (path, sha) in files)
            Assert.Equal(sha, Engine.HashFile(Path.Combine(game, Work.OpenSrFgDestination(path)!)));

        pins.OpenSr = false;
        Assert.False(Work.Install(game, src, Preset.OptiScaler, pins).Failed);
        Gone();

        pins.OpenSr = true;
        Assert.False(Work.Install(game, src, Preset.OptiScaler, pins).Failed);
        Assert.True(Here("opensr-aco/aco/gfx1201"));
        var gone = Work.Uninstall(game, Preset.OptiScaler);
        Assert.False(gone.Failed, gone.ToLog("uninstall"));
        Gone();
    }
}
