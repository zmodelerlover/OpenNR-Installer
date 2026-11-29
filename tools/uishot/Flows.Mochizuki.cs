// mochizuki as a person meets it: on an RX 9000 card a version of OptiScaler that carries it shows its tile in
// the NR runtime row (the ReShade routes keep the section with a word on it), and Install puts the runtime and its dlssnr-amd folder beside OptiScaler
// with no box to tick; from OptiScaler 0.5.2 on a fresh OptiScaler.ini runs mochizuki there. On any other card
// nothing of it goes in. Run by the flows in Program.cs with OptiScaler 1.0.2
// installed from "releases"; it leaves 1.0.3 installed with mochizuki, for the uninstall flow to take back.

using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using AmdNr.App;
using AmdNr.Core;

internal static class MochizukiFlow
{
    public static void Run(MainWindow main, GameSheet sheet, GameCard card, string game,
        Action<bool, string> check, Func<Func<bool>, int, bool> until, Action<Button> click, Action<Window, string> save)
    {
        T Named<T>(string name) where T : Control => sheet.FindControl<T>(name)!;
        var section = Named<StackPanel>("MochizukiSection");
        // The OptiScaler route names its runtimes in the tile row; the section is the ReShade routes'.
        var runtimes = Named<StackPanel>("OptiRuntimes");
        var note = Named<TextBlock>("MochizukiNote");
        var versions = Named<ComboBox>("OptiVersionBox");
        var install = Named<Button>("InstallButton");
        var ini = Path.Combine(game, Work.OptiScalerIni);

        check(string.IsNullOrEmpty(note.Text), "a version of OptiScaler without mochizuki says nothing of it");
        Seed("1.0.2", "1.0.3");
        var reload = main.Session.LoadManifestAsync();
        check(until(() => reload.IsCompleted && versions.ItemCount == 3, 10), $"the menu lists the version that carries it ({versions.ItemCount})");
        versions.SelectedIndex = 0;

        var machine = main.Session.Machine;
        if (machine?.Rdna4 != true)
        {
            check(until(() => string.IsNullOrEmpty(note.Text), 5),
                $"not offered on a card that is not RX 9000 ({machine?.Gpu}, rdna4 {machine?.Rdna4?.ToString() ?? "unknown"})");
            return; // the rest needs a card it goes in on
        }
        check(until(() => runtimes.IsEffectivelyVisible && !section.IsVisible
                          && runtimes.GetVisualDescendants().OfType<CheckBox>().Any(b => b.IsEffectivelyVisible
                              && Avalonia.Automation.AutomationProperties.GetName(b)?.StartsWith("mochizuki") == true && b.IsChecked == true), 5),
            "on RX 9000 the NR runtime row has mochizuki ticked");
        until(() => false, 1); // a second of layout and render ticks before the picture
        if (runtimes.FindAncestorOfType<ScrollViewer>() is { Content: Visual content } scroll
            && runtimes.TranslatePoint(new Point(0, 0), content) is { } at)
            scroll.Offset = new Vector(0, Math.Max(0, at.Y - 160));
        until(() => false, 1);
        // The tiles lower than Fluent's 32 px tick box would make them, the box itself still 20 px.
        foreach (var tile in runtimes.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("runtimeTile") && b.IsEffectivelyVisible))
            check(tile.Bounds.Height <= 40 && tile.GetVisualDescendants().OfType<Border>().First(b => b.Name == "NormalRectangle").Bounds.Height >= 20,
                $"a runtime tile {tile.Bounds.Height:0} px tall, its box as large as before");
        save(main, "flow-2-optiscaler-mochizuki");

        click(install);
        check(until(() => !main.Session.Busy, 30) && card.InstalledVia == RouteFamily.OptiScaler
              && card.Entry.OptiScalerVersion is null, "Install brings OptiScaler 1.0.3, the newest, kept as no pick");
        foreach (var file in new[] { "MochizukiNrRuntime.dll", "dlssnr-amd/dlssnr.bin", "dlssnr-amd/prewarm/manifest.txt",
                     "dlssnr-amd/shaders/g_attn.spv", "dlssnr-amd/shaders/runtime/cascade_blur.spv" })
            check(File.Exists(Path.Combine(game, file)), $"with {file}");
        check(Engine.GetIni(File.ReadAllText(ini), "DlssNr", "NrBackend").Trim() == "mochizuki",
            "and OptiScaler.ini runs mochizuki, the default on RX 9000 from 0.5.2 on");
        check(!card.Outdated, "and the folder is not out of date");

        // On the ReShade route the same section, for the add-on (v0.6.8 on) to run mochizuki by default.
        var route = sheet.FindControl<RadioButton>("RouteReShade")!;
        route.IsChecked = true;
        check(until(() => section.IsEffectivelyVisible, 5), "the ReShade route shows the NR runtime section too");
        until(() => false, 1);
        if (section.FindAncestorOfType<ScrollViewer>() is { Content: Visual reshadeContent } reshadeScroll
            && section.TranslatePoint(new Point(0, 0), reshadeContent) is { } reshadeAt)
            reshadeScroll.Offset = new Vector(0, Math.Max(0, reshadeAt.Y - 160));
        until(() => false, 1);
        save(main, "flow-2-reshade-mochizuki");
        sheet.FindControl<RadioButton>("RouteOpti")!.IsChecked = true;
        check(until(() => runtimes.IsEffectivelyVisible && !section.IsVisible, 5),
            "and back on OptiScaler the tile row takes its place again");
    }

    /// <summary>A newer OptiScaler under "releases" with the same OptiScaler files as <paramref name="from"/>
    /// and the mochizuki runtime and model (and with <paramref name="rdna3"/> its RX 7000 network), every file
    /// already in the cache like the rest of the flows'.</summary>
    internal static void Seed(string from, string to, bool rdna3 = false)
    {
        var path = Path.Combine(AppPaths.Root, "payload.json");
        var root = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        var releases = root["releases"]!["optiscaler"]!.AsArray();
        var previous = releases.First(r => (string?)r!["version"] == from)!;
        var opti = previous["components"]!["optiscaler"]!.DeepClone().AsObject();
        opti["version"] = to;
        var source = PayloadCache.FolderFor(PayloadManifest.OptiScalerComponent, from);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(PayloadCache.FolderFor(PayloadManifest.OptiScalerComponent, to), Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
        releases.Insert(0, new JsonObject
        {
            ["version"] = to,
            ["components"] = new JsonObject
            {
                [PayloadManifest.OptiScalerComponent] = opti,
                [PayloadManifest.MochizukiComponent] = Pinned(PayloadManifest.MochizukiComponent, to,
                    "MochizukiNrRuntime.dll", "dlssnr-amd.prewarm/manifest.txt", "dlssnr-amd.shaders/g_attn.spv",
                    "dlssnr-amd.shaders.runtime/cascade_blur.spv"),
                [PayloadManifest.MochizukiModelComponent] = Pinned(PayloadManifest.MochizukiModelComponent, "1", "dlssnr-amd/dlssnr.bin"),
            },
        });
        if (rdna3)
            releases[0]!["components"]![PayloadManifest.MochizukiRdna3Component] = Pinned(PayloadManifest.MochizukiRdna3Component, to,
                "dlssnr-amd.shaders-rdna3/g_attn.spv", "dlssnr-amd.shaders-rdna3.temporal/temporal_post_fp32.spv");
        File.WriteAllText(path, root.ToJsonString());
    }

    private static JsonObject Pinned(string component, string version, params string[] paths)
    {
        var files = new JsonArray();
        foreach (var p in paths)
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes($"stand-in {p} {version}");
            var full = Path.Combine(PayloadCache.FolderFor(component, version), p);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, bytes);
            files.Add(new JsonObject
            {
                ["name"] = Path.GetFileName(p),
                ["path"] = p,
                ["size"] = bytes.Length,
                ["sha256"] = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)),
                ["url"] = "https://127.0.0.1:1/" + Path.GetFileName(p),
            });
        }
        return new JsonObject { ["version"] = version, ["files"] = files };
    }
}
