// `uishot <out> pagetime <payload folder> [game folder...]`: how long a game's page holds the window when it opens, on
// an RX 9000 with the OptiScaler route, for a made-up Unreal game of about 30,000 files (made once under the out
// folder) and any real game folder given, which is only read. Open is the click itself; longest is the longest the
// window then waits on one batch of work until the pre-flight has answered; ready is the click to that answer.
// Then what the tiles ask of the folder, one call at a time, without the look and read from it.

using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AmdNr.App;
using AmdNr.Core;
using AmdNr.Core.Tests;
using static Seed;

internal static class PageTime
{
    public static void Run(string outDir, string from, IEnumerable<string> real)
    {
        File.WriteAllText(Path.Combine(AppPaths.Root, "config.json"), """
            { "App": { "Owner": "", "Repo": "" }, "Addon": { "Owner": "", "Repo": "" },
              "Payload": { "ManifestUrl": "https://127.0.0.1:1/payload.json",
                           "ApiDbUrl": "https://127.0.0.1:1/api-db.json" } }
            """);
        File.Copy(Path.Combine(from, "payload.json"), Path.Combine(AppPaths.Root, "payload.json"), true);
        File.Copy(Path.Combine(from, "api-db.json"), Path.Combine(AppPaths.Root, "api-db.json"), true);
        var synth = Synthetic(Path.Combine(Path.GetFullPath(outDir), "synthetic-unreal"));
        var folders = new[] { synth }.Concat(real).ToList();
        GameStore.Save(folders.Select(f => new GameEntry
        {
            Path = f, Name = Path.GetFileName(f.TrimEnd('\\')), Preset = Preset.OptiScaler, PresetChosen = true,
        }).ToList());

        var main = new MainWindow { Width = 1240, Height = 900 };
        main.Show();
        Pump(() => main.Session.Manifest is not null && main.Session.Machine is not null
                   && main.Library.Cards.All(c => c.Graphics is not null) && !main.Session.Busy, 60);
        typeof(Session).GetProperty(nameof(Session.Machine))!.GetSetMethod(nonPublic: true)!
            .Invoke(main.Session, [new SystemState("AMD Radeon RX 9070 XT", "test", true, true, Rdna4: true, Rx7000: false)]);
        var sheet = main.GetVisualDescendants().OfType<GameSheet>().First();
        var verdict = sheet.FindControl<TextBlock>("VerdictTitle")!;
        var checking = main.FindResource("Str.Checking") as string;
        foreach (var round in new[] { 1, 2, 3 })
            foreach (var card in main.Library.Cards.ToList())
            {
                verdict.Text = "";
                var clock = Stopwatch.StartNew();
                sheet.Open(card);
                var open = clock.Elapsed.TotalMilliseconds;
                var longest = 0.0;
                while ((verdict.Text is null or "" || verdict.Text == checking || main.Session.Busy) && clock.Elapsed < TimeSpan.FromSeconds(60))
                {
                    var batch = Stopwatch.StartNew();
                    Dispatcher.UIThread.RunJobs();
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
                    longest = Math.Max(longest, batch.Elapsed.TotalMilliseconds);
                    Thread.Sleep(1);
                }
                Console.WriteLine($"round {round} {card.Name}: open {open:0} ms, longest after {longest:0} ms, ready {clock.Elapsed.TotalMilliseconds:0} ms ({verdict.Text})");
                sheet.Close();
                Pump(() => false, 1);
            }
        foreach (var card in main.Library.Cards.ToList()) Scans(card.Graphics?.Target is { } t && File.Exists(t) ? t : card.Path, card.Name);
        main.Close();
    }

    private static void Scans(string target, string name)
    {
        void Time(string what, Action run)
        {
            var clock = Stopwatch.StartNew();
            run();
            Console.WriteLine($"  {name} {what}: {clock.Elapsed.TotalMilliseconds:0.0} ms");
        }
        // Each call as it ran before the look (nothing kept), then the look itself, then each call read from it.
        void All(string how)
        {
            Time($"{how} GraphicsDetector.Detect", () => GraphicsDetector.Detect(Path.GetDirectoryName(target) ?? target));
            Time($"{how} OpenSrDlss", () => Work.OpenSrDlss(target));
            Time($"{how} OpenFgDlssg", () => Work.OpenFgDlssg(target));
            Time($"{how} OpenRrDlssd", () => Work.OpenRrDlssd(target));
            Time($"{how} HostFgBlocked", () => Work.HostFgBlocked(target, "0.9.0"));
            Time($"{how} OpenSrBlocked", () => Work.OpenSrBlocked(target));
            Time($"{how} OpenFgMultiplied", () => Work.OpenFgMultiplied(target));
        }
        Work.Forget();
        All("walked");
        Time("Work.Remember (the one look)", () => Work.Remember(target));
        All("looked");
        Work.Forget();
    }
    private static void Pump(Func<bool> done, int seconds)
    {
        var clock = Stopwatch.StartNew();
        while (!done() && clock.Elapsed < TimeSpan.FromSeconds(seconds))
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            Thread.Sleep(10);
        }
    }

    /// <summary>An Unreal game: the shipping executable in Game\Binaries\Win64, DLSS and Streamline in the engine's
    /// plugins above it, and about 30,000 files around them, 8,000 of them DLLs.</summary>
    private static string Synthetic(string root)
    {
        var exe = Path.Combine(root, "Game", "Binaries", "Win64", "Game-Win64-Shipping.exe");
        if (File.Exists(exe)) return root;
        Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
        File.WriteAllBytes(exe, PeImporting(true, "d3d12.dll"));
        var dlss = Path.Combine(root, "Engine", "Plugins", "Runtime", "Nvidia", "DLSS", "Binaries", "ThirdParty", "Win64");
        Directory.CreateDirectory(dlss);
        Versioned.Write(Path.Combine(dlss, "nvngx_dlss.dll"), "NVIDIA DLSS", "310.3.0.0");
        var sl = Path.Combine(root, "Engine", "Plugins", "Runtime", "Nvidia", "Streamline", "Binaries", "ThirdParty", "Win64");
        Directory.CreateDirectory(sl);
        Versioned.Write(Path.Combine(sl, "nvngx_dlssg.dll"), "NVIDIA DLSS-G", "310.9.16.0");
        File.WriteAllBytes(Path.Combine(sl, "sl.dlss_g.dll"), []);
        for (var lib = 0; lib < 400; lib++)
        {
            var dir = Path.Combine(root, "Engine", "Binaries", "ThirdParty", $"Lib{lib}", "Win64");
            Directory.CreateDirectory(dir);
            for (var i = 0; i < 20; i++) File.WriteAllBytes(Path.Combine(dir, $"lib{lib}_{i}.dll"), []);
        }
        for (var pack = 0; pack < 220; pack++)
        {
            var dir = Path.Combine(root, "Game", "Content", "Paks", $"Pack{pack}", "Data");
            Directory.CreateDirectory(dir);
            for (var i = 0; i < 100; i++) File.WriteAllBytes(Path.Combine(dir, $"asset{i}.uasset"), []);
        }
        return root;
    }
}
