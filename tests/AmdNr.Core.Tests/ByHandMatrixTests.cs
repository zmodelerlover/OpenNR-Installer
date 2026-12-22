using AmdNr.Core;

namespace AmdNr.Core.Tests;

/// <summary>What was in the folder before the first install, what was copied over ours, and what came next, in every
/// combination, then an uninstall: no file of the player's is lost, and nothing of this app's is left.
/// One class for each thing that can come next, so that they run side by side.</summary>
public abstract class ByHandMatrix(string next)
{
    private const string Old = "0.8.0-opennr", New = "0.8.1-opennr";

    private static readonly Lazy<Dictionary<(string Kind, bool X64), string>> Files = new(() =>
    {
        var files = new Dictionary<(string, bool), string>();
        var dir = Fixture.Temp("matrix-files");
        foreach (var x64 in new[] { true, false })
        foreach (var kind in new[] { "mod", "reshade", "official", "mine", "test", Old, New })
        {
            var file = files[(kind, x64)] = Path.Combine(dir, $"{kind}-{x64}.dll");
            if (kind == "mod") File.WriteAllBytes(file, ByHandTests.Mod);
            else if (kind == "reshade") Versioned.Write(file, "ReShade", "6.5.1");
            else if (kind == "official") Versioned.Write(file, "OptiScaler", "0.9.4-final");
            else if (x64) Versioned.Write(file, "OptiScaler", kind switch { "mine" => "0.7.9-opennr (mine)", "test" => "0.8.0.7-opennr (mine)", _ => kind });
            else File.WriteAllBytes(file, [.. Fixture.PeExporting(false, "OptiScalerX86Status"), .. System.Text.Encoding.ASCII.GetBytes(kind)]);
        }
        return files;
    });

    private static string Of(string kind, bool x64) => Files.Value[(kind, x64)];

    private static (string Src, PayloadPins Pins) Release(string version, bool x64)
    {
        var (src, pins) = OptiScalerRouteTests.Payloads("matrix", version);
        Directory.CreateDirectory(Path.Combine(src, "x86"));
        foreach (var (name, from) in new[] { ("OptiScaler.dll", Of(version, true)), ("x86/dxgi.dll", Of(version, false)), ("x86/OptiScalerDx9Host.exe", Of(version, false)) })
        {
            File.Copy(from, Path.Combine(src, name), overwrite: true);
            ((Dictionary<string, string>)pins.OptiFiles)[name] = Engine.HashFile(from);
        }
        ((HashSet<string>)pins.OptiScalerBuilds).UnionWith([Engine.HashFile(Of(Old, x64)), Engine.HashFile(Of(New, x64))]);
        return (src, pins);
    }

    [Theory]
    [InlineData(true), InlineData(false)]
    public void NothingOfThePlayersIsLost(bool x64)
    {
        if (!x64 && next == "winmm.dll") return; // a 32-bit game's name is its API's
        var (src1, pins1) = Release(Old, x64);
        var (src2, pins2) = Release(New, x64);
        var wrong = new List<string>();
        foreach (var before in new[] { "none", "mod", "reshade", "official", "mine", Old, New })
        foreach (var over in new[] { "none", "mod", "reshade", "official", "test", New, "before" })
        {
            if (before == "none" && over == "before") continue;
            var game = Fixture.Temp("matrix-game");
            var exe = Path.Combine(game, "Game.exe");
            File.WriteAllBytes(exe, Fixture.PeWithImports(x64, x64 ? ["d3d12.dll", "dxgi.dll"] : ["d3d11.dll", "dxgi.dll"]));
            var dxgi = Path.Combine(game, "dxgi.dll");
            Report Install(string src, PayloadPins pins, string name) =>
                Work.Install(exe, src, Preset.OptiScaler, pins, proxy: x64 ? name : null, api: GraphicsApi.D3D11);
            var put = over == "before" ? before : over;
            if (before != "none") File.Copy(Of(before, x64), dxgi);
            var reports = new List<Report> { Install(src1, pins1, "dxgi.dll") };
            // Refused, and said: the player's ReShade in a 32-bit game has the only name there is.
            if (reports[0].Failed) { if (x64 || before != "reshade") wrong.Add($"{before}: refused"); continue; }
            if (put != "none") File.Copy(Of(put, x64), dxgi, overwrite: true);
            if (next == "crash")
            {
                // The journal of an update cut off before it wrote anything, rebuilt from a finished one.
                var disk = File.ReadAllBytes(dxgi);
                if (Install(src2, pins2, "dxgi.dll").Failed) continue;
                File.WriteAllBytes(dxgi, disk);
                var m = Manifest.Decode(Engine.Read(Path.Combine(game, (x64 ? Route.X64 : Route.X86).ManifestFileName())));
                m.State = "installing";
                Manifest.WriteAtomic(game, m);
            }
            else if (next != "none")
            {
                Install(src2, pins2, next.StartsWith("same") ? "dxgi.dll" : next);
                if (next.EndsWith("back")) Install(src1, pins1, "dxgi.dll");
            }
            reports.Add(Work.Uninstall(exe, Preset.OptiScaler, optiBuilds: pins2.OptiScalerBuilds));

            var left = Directory.GetFiles(game, "*", SearchOption.AllDirectories).Select(Engine.HashFile).ToHashSet();
            // A published build can be downloaded again; the 64-bit one that was there first comes back all the same,
            // unless it was the very one installed (nothing to back up) and the player then wrote over it.
            bool Lost(string kind, bool first) => kind != "none" && !(kind is Old or New && !(first && x64 && (kind != Old || put is "none" or Old))) && !left.Contains(Engine.HashFile(Of(kind, x64)));
            if (Lost(before, true)) wrong.Add($"before={before} over={over}: what was there first is gone");
            if (Lost(put, false)) wrong.Add($"before={before} over={over}: what was put over is gone");
            // The official OptiScaler over ours, with no update since, stays with the record, as it always did.
            if (GameScanner.InstalledAs(game) is not null && !(put == "official" && next == "none")) wrong.Add($"before={before} over={over}: still installed");
            if (reports.Any(r => r.Failed)) wrong.Add($"before={before} over={over}: failed");
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }
}

public class ByHandThenUpdateTests() : ByHandMatrix("same");
public class ByHandThenAnotherNameTests() : ByHandMatrix("winmm.dll");
public class ByHandThenCutOffTests() : ByHandMatrix("crash");
public class ByHandThenOutTests() : ByHandMatrix("none");
public class ByHandThenBackTests() : ByHandMatrix("same,back");
