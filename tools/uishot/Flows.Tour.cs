// The first-run tour: opens on a first start only (and never again), walks five steps with Next and Back, Esc
// ends it, and Settings plays it again. Every step is captured.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Avalonia.Input;
using AmdNr.App;
using AmdNr.Core;

internal static class TourFlow
{
    public static void Run(Action<bool, string> check, Func<Func<bool>, int, bool> until, Action<Button> click,
        Action<Window, string> save)
    {
        var settings = Settings.Load();
        settings.SeenVersion = null;
        settings.TourDone = false;
        settings.Save();
        MainWindow.TourOnFirstRun = true;
        var main = new MainWindow { Width = 1240, Height = 820 };
        main.Show();
        T Named<T>(string name) where T : Control => main.GetVisualDescendants().OfType<T>().First(c => c.Name == name);
        var tour = Named<TourSheet>("Tour");
        check(until(() => tour.IsOpen, 10) && Settings.Load().TourDone, "a first start opens the tour and remembers it");
        var title = () => Named<TextBlock>("TourTitle").Text;
        var next = Named<Button>("TourNext");
        var back = Named<Button>("TourBack");
        var seen = new List<string?>();
        for (var i = 1; i <= 5; i++)
        {
            until(() => title() is { Length: > 0 }, 5);
            seen.Add(title());
            save(main, $"tour-{i}");
            if (i < 5) click(next);
        }
        check(seen.Distinct().Count() == 5 && seen.All(t => t is not null && !t.StartsWith("Str.")), "five steps, each with its own text");
        check(next.Content as string == "Done" && back.IsVisible, "the last one says Done and has a Back");
        click(back);
        check(title() == seen[3], "Back goes one step back");
        main.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.None, null);
        click(next);
        check(until(() => !tour.IsOpen, 5), "Done closes it");
        MainWindow.TourOnFirstRun = true;

        var again = new MainWindow { Width = 1240, Height = 820 };
        again.Show();
        until(() => false, 1);
        check(!again.GetVisualDescendants().OfType<TourSheet>().First().IsOpen, "the next start does not open it again");
        again.Close();

        main.ShowTour();
        check(until(() => tour.IsOpen && title() == seen[0], 5), "Settings plays it again from the first step");
        main.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.None, null);
        check(until(() => !tour.IsOpen, 5), "Esc ends it");
        main.Close();
    }
}
