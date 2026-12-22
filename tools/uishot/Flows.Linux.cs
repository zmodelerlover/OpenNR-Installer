// `uishot <out> linux`, a run of its own and never part of `flows`: the app under the Linux rules (Host.UseLinux) with
// a home of its own. The window is never left to scan: once, after the other flows, it did so under the Windows rules,
// found the real Cyberpunk 2077, and this installed into it and uninstalled (2026-12-17). The list holds one made-up
// game, the wizard's "no scan" answer is saved, and nothing is clicked unless the card is that game.
//
// The page has one route, Install sets the game's Wine prefix and the launch card says there is nothing to paste, a
// missing prefix turns it into the line to copy, and Uninstall leaves the prefix and the folder as they were.

using Avalonia.Controls;
using Avalonia.VisualTree;
using AmdNr.App;
using AmdNr.Core;
using static Seed;

internal static class LinuxFlow
{
    public static void Run(Action<bool, string> check, Func<Func<bool>, int, bool> until, Action<Button> click, Action<Window, string> save) =>
        ExecutionContext.Run(ExecutionContext.Capture()!, _ => Walk(check, until, click, save), null);

    private static void Walk(Action<bool, string> check, Func<Func<bool>, int, bool> until, Action<Button> click, Action<Window, string> save)
    {
        File.WriteAllText(Path.Combine(AppPaths.Root, "config.json"), """
            { "App": { "Owner": "", "Repo": "" }, "Addon": { "Owner": "", "Repo": "" },
              "Payload": { "ManifestUrl": "https://127.0.0.1:1/payload.json", "ApiDbUrl": "https://127.0.0.1:1/api-db.json" } }
            """);
        SeedPayload("1.0.0", optiRelease: "0.8.0-opennr");
        var home = Path.Combine(AppPaths.Root, "linux-home");
        var proc = Directory.CreateDirectory(Path.Combine(home, "proc")).FullName;
        string Put(string relative, string text)
        {
            var path = Path.Combine([home, .. relative.Split('/')]);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
            return path;
        }
        const string apps = ".local/share/Steam/steamapps/", clean = "WINE REGISTRY Version 2\n\n#arch=win64\n";
        Put(apps + "appmanifest_99.acf", "\"AppState\"\n{\n\t\"appid\"\t\t\"99\"\n\t\"name\"\t\t\"Linux Game\"\n\t\"installdir\"\t\t\"Linux Game\"\n}\n");
        var reg = Put(apps + "compatdata/99/pfx/user.reg", clean);
        var exe = Put(apps + "common/Linux Game/Game.exe", "");
        File.WriteAllBytes(exe, PeImporting(true, "d3d12.dll"));
        var game = Path.GetDirectoryName(exe)!;
        Host.UseLinux(proc, home);
        LinuxProcesses.Forget();
        GameStore.Save([]);

        // The only window of a start without an OpenSSL .NET can load, in every language.
        foreach (var (code, _, _) in App.Languages)
        {
            App.ChangeLanguage(code);
            var notice = LinuxOpenSsl.Notice();
            notice.Show();
            until(() => false, 1);
            save(notice, $"linux-openssl-{code}");
            notice.Close();
        }
        App.ChangeLanguage("en");

        // The wizard has no files step there: nothing to fetch ahead.
        var setup = new SetupWindow { Width = 820, Height = 900 };
        setup.Show();
        var steps = 1;
        for (; !setup.FindControl<Control>("PageGames")!.IsVisible && steps < 6; steps++)
        {
            click(setup.FindControl<Button>("NextButton")!);
            until(() => false, 1);
            if (setup.FindControl<Control>("PageMachine")!.IsVisible) save(setup, "linux-0-machine");
            check(!setup.FindControl<Control>("PageFiles")!.IsVisible, $"Linux: the wizard's step {steps + 1} is not the files");
        }
        check(steps == 4, $"Linux: the wizard has four steps ({steps})");
        save(setup, "linux-0-games");
        setup.Close();
        var saved = Settings.Load();
        saved.ScanDeclined = true;
        saved.Save();
        check(GameScanner.ScanAll() is [{ Name: "Linux Game" }], "Linux: the scan finds the Steam game and nothing else");
        GameStore.Save([new GameEntry { Path = game, Name = "Linux Game", Platform = GamePlatform.Steam, AppId = "99" }]);

        var main = new MainWindow { Width = 1240, Height = 900 };
        main.Show();
        // Not a check to go on after: past here are Install and Uninstall, for real, in the card's folder.
        if (!until(() => main.Library.Cards is [{ Graphics: not null }], 40) || !Host.Linux
            || !Path.GetFullPath(main.Library.Cards[0].Path).Equals(Path.GetFullPath(game), StringComparison.OrdinalIgnoreCase))
        {
            check(false, "Linux: the window lists something other than the made-up game: stopped before touching it");
            main.Close();
            return;
        }
        var card = main.Library.Cards[0];
        var sheet = main.GetVisualDescendants().OfType<GameSheet>().First();
        T Named<T>(string name) where T : Control => sheet.FindControl<T>(name)!;
        var (install, uninstall) = (Named<Button>("InstallButton"), Named<Button>("UninstallButton"));
        var launch = Named<LaunchCard>("LaunchBox");
        TextBlock Title() => launch.FindControl<TextBlock>("Title")!;
        string S(string key) => main.FindResource(key) as string ?? key;
        sheet.Open(card);
        check(until(() => install.IsEnabled, 20) && card.Entry.Preset == Preset.OptiScaler && !Named<RadioButton>("RouteReShade").IsVisible,
            "Linux: the page has the OptiScaler route alone");
        check(!launch.IsVisible, "Linux: nothing about launch options before an install");
        save(main, "linux-1-page");

        click(install);
        check(until(() => !main.Session.Busy && card.InstalledVia == RouteFamily.OptiScaler, 40), $"Linux: Install installs ({Named<TextBlock>("ResultTitle").Text})");
        check(until(() => launch.IsVisible, 10) && Title().Text == S("Str.LaunchDoneTitle"), "Linux: the card says there is nothing to set");
        check(WineRegistry.Get(File.ReadAllText(reg), "Game.exe", "dxgi") == WineRegistry.Ours, "Linux: the game's prefix loads dxgi.dll from its folder");
        sheet.ShowSession(card);
        check(until(() => sheet.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Name == "SessionHint" && t.IsEffectivelyVisible && t.Text == S("Str.SessionNeverLinux")), 10),
            "Linux: played with nothing loaded, the page points at the launch options");
        save(main, "linux-2-installed");
        foreach (var code in new[] { "de", "ar", "pt-BR" })
        {
            App.ChangeLanguage(code);
            main.FlowDirection = App.Flow;
            main.Relabel();
            sheet.ShowSession(card);
            until(() => false, 1);
            save(main, $"linux-2-hint-{code}");
        }
        App.ChangeLanguage("en");
        main.FlowDirection = App.Flow;
        main.Relabel();

        click(uninstall);
        check(until(() => main.OwnedWindows.Count > 0, 10), "Linux: Uninstall asks about the settings");
        if (main.OwnedWindows.Count > 0) click(main.OwnedWindows[0].GetVisualDescendants().OfType<Button>().First(b => b.Tag as string == "remove"));
        check(until(() => !main.Session.Busy && card.InstalledVia is null, 30) && Directory.GetFileSystemEntries(game) is [var only] && Path.GetFileName(only) == "Game.exe",
            $"Linux: the folder holds the game alone again ({string.Join(", ", Directory.GetFileSystemEntries(game).Select(Path.GetFileName))})");
        check(File.ReadAllText(reg) == clean, "Linux: and the prefix is as it was");
        check(until(() => !launch.IsVisible, 10), "Linux: and the launch card is gone");

        // No prefix yet and a name Proton does not load by itself: the line, with where it goes, in two languages.
        File.Delete(reg);
        foreach (var code in new[] { "en", "pt-BR" })
        {
            App.ChangeLanguage(code);
            main.Relabel();
            until(() => false, 2); // the page's own check, which would hide the card again
            launch.Show(LinuxSetup.Look(game, exe, ["winmm.dll"]));
            check(until(() => Title().Text == S("Str.LaunchStepTitle"), 5)
                  && launch.FindControl<TextBox>("Line")!.Text == "WINEDLLOVERRIDES=\"winmm=n,b\" %command%", $"Linux: the line to copy ({code})");
            save(main, $"linux-3-line-{code}");
        }
        App.ChangeLanguage("en");
        main.Close();
        GameStore.Save([]);
    }
}
