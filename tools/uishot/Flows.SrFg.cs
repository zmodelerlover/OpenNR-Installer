// `uishot <out> srfg <payload folder>`: OpenSR's and OpenFG's tiles on the OptiScaler route, as an RX 9000, an RX 7000
// and an RX 6000 meet them, on a D3D12 game with DLSS 310.9.16 and DLSS-G, one whose DLSS is 310.3 and has no DLSS-G,
// a D3D11 game and a 32-bit D3D9 one (OpenFG only, 2X-6X); then both ticked with their menus, in English and Portuguese. The payload folder holds a
// payload.json whose newest OptiScaler carries them and an api-db.json; they are copied into AMDNR_HOME, which has to be
// a folder of its own like the rest.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using AmdNr.App;
using AmdNr.Core;
using AmdNr.Core.Tests;
using static Seed;

internal static class SrFgShots
{
    public static void Run(string from, Func<Func<bool>, int, bool> until, Action<Window, string> save)
    {
        File.WriteAllText(Path.Combine(AppPaths.Root, "config.json"), """
            { "App": { "Owner": "", "Repo": "" }, "Addon": { "Owner": "", "Repo": "" },
              "Payload": { "ManifestUrl": "https://127.0.0.1:1/payload.json",
                           "ApiDbUrl": "https://127.0.0.1:1/api-db.json" } }
            """);
        File.Copy(Path.Combine(from, "payload.json"), Path.Combine(AppPaths.Root, "payload.json"), true);
        File.Copy(Path.Combine(from, "api-db.json"), Path.Combine(AppPaths.Root, "api-db.json"), true);
        var root = Path.Combine(AppPaths.Root, "srfg-games");
        var games = new List<GameEntry>();
        foreach (var (name, api, dlss, dlssg) in new[]
                 {
                     ("D3D12 Game", "d3d12.dll", "310.9.16.0", "310.9.16.0"), ("Old DLSS Game", "d3d12.dll", "310.3.0.0", null),
                     ("D3D11 Game", "d3d11.dll", null, "310.9.16.0"), ("32-bit Game", "d3d9.dll", null, null),
                 })
        {
            var dir = Path.Combine(root, name);
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "Game.exe"), PeImporting(api != "d3d9.dll", api));
            if (dlss is not null) Versioned.Write(Path.Combine(dir, "nvngx_dlss.dll"), "NVIDIA DLSS", dlss);
            if (dlssg is not null) Versioned.Write(Path.Combine(dir, "nvngx_dlssg.dll"), "NVIDIA DLSS-G", dlssg);
            // An older Ray Reconstruction than OpenRR runs on, so its card shows the third with an update to offer
            if (name == "D3D12 Game") Versioned.Write(Path.Combine(dir, "nvngx_dlssd.dll"), "NVIDIA DLSS-D", "310.7.128.0");
            games.Add(new GameEntry { Path = dir, Name = name, Preset = Preset.OptiScaler, PresetChosen = true });
        }
        GameStore.Save(games);

        var setMachine = typeof(Session).GetProperty(nameof(Session.Machine))!.GetSetMethod(nonPublic: true)!;
        var cards = new[]
        {
            ("rx9000", new SystemState("AMD Radeon RX 9070 XT", "test", true, true, Rdna4: true, Rx7000: false)),
            ("rx7000", new SystemState("AMD Radeon RX 7900 XTX", "test", true, true, Rdna4: false, Rx7000: true)),
            ("rx6000", new SystemState("AMD Radeon RX 6800", "test", true, true, Rdna4: false, Rx7000: false, Rx6000: true, Rx6000Card: true)),
        };
        foreach (var lang in new[] { "en", "pt-BR" })
        {
            App.ChangeLanguage(lang);
            var main = new MainWindow { Width = 1240, Height = 900 };
            main.Show();
            until(() => main.Session.Manifest is not null && main.Session.Machine is not null
                        && main.Library.Cards.All(c => c.Graphics is not null), 30);
            var sheet = main.GetVisualDescendants().OfType<GameSheet>().First();
            foreach (var (cardName, state) in cards)
            {
                if (lang != "en" && cardName != "rx9000") continue;
                setMachine.Invoke(main.Session, [state]);
                foreach (var card in main.Library.Cards.ToList())
                {
                    if (lang != "en" && card.Name != "D3D12 Game") continue;
                    sheet.Open(card);
                    until(() => false, 2);
                    var tag = $"srfg-{cardName}-{card.Name.Replace(' ', '-')}{(lang == "en" ? "" : "-" + lang)}";
                    Show(main, sheet, until, save, tag);
                    if (card.Name is not ("D3D12 Game" or "32-bit Game") || cardName == "rx6000") continue;
                    // Both ticked: lit, with the preset and the source menus in their title rows.
                    foreach (var tile in new[] { "OpenSrSection", "OpenFgSection" })
                    {
                        // The 32-bit game has no OpenSR tile.
                        if (sheet.FindControl<OptionTile>(tile)!.GetVisualDescendants().OfType<CheckBox>().FirstOrDefault() is not { IsEnabled: true } box)
                            continue;
                        box.IsChecked = true;
                        box.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                        until(() => false, 2);
                    }
                    Show(main, sheet, until, save, tag + "-ticked");
                    // A window not maximised: the cards go two or one a row instead of squeezing three
                    main.Width = 820;
                    until(() => false, 2);
                    Show(main, sheet, until, save, tag + "-narrow");
                    main.Width = 1240;
                    Console.WriteLine($"{tag}: OpenSr {card.Entry.OpenSr}, OpenFg {card.Entry.OpenFg}");
                    card.Entry.OpenSr = card.Entry.OpenFg = null;
                }
            }
            // The question before an install over a ReShade beside the game.
            var (question, _) = GameSheet.ReShadeQuestion(main, "d3d12.dll");
            question.Show();
            until(() => false, 2);
            save(question, $"reshade-question{(lang == "en" ? "" : "-" + lang)}");
            question.Close();
            main.Close();
        }
    }

    private static void Show(MainWindow main, GameSheet sheet, Func<Func<bool>, int, bool> until, Action<Window, string> save, string tag)
    {
        var pair = sheet.FindControl<Control>("SrFgPair")!;
        if (pair.FindAncestorOfType<ScrollViewer>() is { Content: Visual content } scroll
            && pair.TranslatePoint(new Point(0, 0), content) is { } at)
            scroll.Offset = new Vector(0, Math.Max(0, at.Y - 300));
        until(() => false, 1);
        save(main, tag);
        Console.WriteLine($"{tag}: pair {pair.IsVisible}");
    }
}
