// Trading ReShade for OptiScaler when OptiScaler cannot go in: its download fails, or a ReShade of the player's has the
// only name it could take. Either way the ReShade route is still installed after. When only the writing fails, the result
// says the ReShade route is out. Runs with that route in the folder.

using Avalonia.Controls;
using Avalonia.VisualTree;
using AmdNr.App;
using AmdNr.Core;
using AmdNr.Core.Tests;

internal static class SwitchFlow
{
    public static void Run(MainWindow main, GameSheet sheet, GameCard card, Action<bool, string> check,
        Func<Func<bool>, int, bool> until, Action<Button> click, Action<Window, string> save)
    {
        T Named<T>(string name) where T : Control => sheet.GetVisualDescendants().OfType<T>().First(c => c.Name == name);
        string[] Files() => Directory.GetFiles(card.Path, "*", SearchOption.AllDirectories).Order().ToArray();
        void Switch()
        {
            until(() => !main.Session.Busy && Named<Button>("InstallButton").IsEnabled, 10);
            click(Named<Button>("InstallButton"));
            check(until(() => main.OwnedWindows.Count > 0, 10), "the switch asks first");
            click(main.OwnedWindows[0].GetVisualDescendants().OfType<Button>().First(b => b.Tag as string == "switch"));
            until(() => main.OwnedWindows.Count == 0, 10);
            check(until(() => !main.Session.Busy && Named<Border>("ResultBanner").IsVisible, 60), $"and ends ({Named<TextBlock>("ResultTitle").Text})");
        }

        Named<RadioButton>("RouteOpti").IsChecked = true;
        var before = Files();
        var cached = Path.Combine(PayloadCache.FolderFor("optiscaler", "1.0.0"), "OptiScaler.dll");
        var bytes = File.ReadAllBytes(cached);
        // The check that picking the route starts reads it.
        until(() =>
        {
            try { File.Delete(cached); }
            catch (IOException) { }
            return !File.Exists(cached);
        }, 10);
        Switch();
        check(card.InstalledVia == RouteFamily.ReShade && Files().SequenceEqual(before), "OptiScaler not downloaded: ReShade is still in, untouched");
        File.WriteAllBytes(cached, bytes);

        var theirs = Path.Combine(card.Path, "d3d9.dll");
        File.WriteAllBytes(theirs, Fixture.PeExporting(true, "ReShadeVersion"));
        var names = Named<ComboBox>("OptiProxyBox");
        names.SelectedItem = "d3d9.dll";
        before = Files();
        Switch();
        save(main, "flow-1-switch-refused");
        check(card.InstalledVia == RouteFamily.ReShade && Files().SequenceEqual(before), "OptiScaler refused for its name: ReShade is still in, untouched");
        File.Delete(theirs);
        names.SelectedIndex = 0;

        // A file where the install makes a folder: only the writing finds it, with ReShade out by then.
        var inTheWay = Path.Combine(card.Path, "OptiScaler");
        File.WriteAllText(inTheWay, "");
        Switch();
        // The page takes a new look at the folder after it, which used to put its check over the result.
        check(!until(() => !Named<Border>("ResultBanner").IsVisible, 2), "the result stays");
        save(main, "flow-1-switch-half");
        var detail = Named<TextBlock>("ResultDetail");
        check(card.InstalledVia is null && detail.IsVisible && detail.Text == string.Format((string)main.FindResource("Str.SwitchedOut")!, "ReShade"),
            $"OptiScaler not written: the result says ReShade is out already ({detail.Text})");
        File.Delete(inTheWay);
        Named<RadioButton>("RouteReShade").IsChecked = true;
        until(() => !main.Session.Busy && Named<Button>("InstallButton").IsEnabled, 10);
        click(Named<Button>("InstallButton"));
        check(until(() => !main.Session.Busy && card.InstalledVia == RouteFamily.ReShade, 60), "and installing again puts it back");
        until(() => !main.Session.Busy && Named<Button>("InstallButton").IsEnabled, 10);
    }
}
