// The runtime the add-on runs, picked on the ReShade route's page: on an RX 9000 mochizuki is ticked with no pick (the
// add-on's default), danielblnc picked goes into amd-nr.ini at install and the page opens on it again; on an RX 7000
// the mochizuki tile is the experimental one and picking it brings the RX 7000 network. Run on the ReShade route with
// the newest OptiScaler release carrying mochizuki and its RX 7000 network (after the RX 7000 flow); it leaves the
// folder as it found it, amd-nr.ini gone and the network out.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using AmdNr.App;
using AmdNr.Core;

internal static class AddonRuntimeFlow
{
    public static void Run(MainWindow main, GameSheet sheet, GameCard card, string game,
        Action<bool, string> check, Func<Func<bool>, int, bool> until, Action<Button> click, Action<Window, string> save)
    {
        T Named<T>(string name) where T : Control => sheet.FindControl<T>(name)!;
        var section = Named<StackPanel>("MochizukiSection");
        var install = Named<Button>("InstallButton");
        var ini = Path.Combine(game, "amd-nr.ini");
        var rdna3 = Path.Combine(game, "dlssnr-amd", "shaders-rdna3", "g_attn.spv");
        CheckBox? Tile(string name) => section.GetVisualDescendants().OfType<CheckBox>()
            .FirstOrDefault(b => b.IsEffectivelyVisible && Avalonia.Automation.AutomationProperties.GetName(b)?.StartsWith(name) == true);
        string? Backend() => File.Exists(ini) ? Engine.GetIni(File.ReadAllText(ini), "amd-nr", "NrBackend").Trim() : null;
        void Show() => typeof(GameSheet).GetMethod("ShowMochizuki", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(sheet, null);
        void Click(CheckBox box)
        {
            box.IsChecked = !box.IsChecked;
            box.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        }
        void Scroll()
        {
            until(() => false, 1);
            if (section.FindAncestorOfType<ScrollViewer>() is { Content: Visual content } scroll
                && section.TranslatePoint(new Point(0, 0), content) is { } at)
                scroll.Offset = new Vector(0, Math.Max(0, at.Y - 160));
            until(() => false, 1);
        }

        var machineProperty = typeof(Session).GetProperty(nameof(Session.Machine))!;
        var real = main.Session.Machine;
        void Machine(SystemState? state) => machineProperty.GetSetMethod(nonPublic: true)!.Invoke(main.Session, [state]);

        if (real?.Rdna4 == true)
        {
            check(until(() => section.IsVisible && Tile("mochizuki")?.IsChecked == true && Tile("danielblnc")?.IsChecked == false, 5),
                "on RX 9000 the ReShade page has the runtime tiles, mochizuki ticked with no pick");
            Scroll();
            save(main, "flow-3-reshade-runtime");
            Click(Tile("danielblnc")!);
            check(until(() => Tile("danielblnc")?.IsChecked == true && Tile("mochizuki")?.IsChecked == false, 5), "picking danielblnc ticks it alone");
            click(install);
            check(until(() => !main.Session.Busy, 30) && Backend() == "danielblnc", $"Install writes NrBackend=danielblnc into amd-nr.ini ({Backend()})");
            check(until(() => Tile("danielblnc")?.IsChecked == true, 5), "and the page shows what the ini names");
            check(File.Exists(Path.Combine(game, "MochizukiNrRuntime.dll")), "mochizuki stays in beside it on an RX 9000");
        }
        else
        {
            File.WriteAllText(ini, "[amd-nr]\r\nNrBackend=danielblnc\r\n");
        }

        Machine(new SystemState("AMD Radeon RX 7900 XTX", real?.Driver ?? "unknown", true, true, Rdna4: false, Rx7000: true));
        Show();
        check(until(() => Tile("mochizuki") is { } m && Avalonia.Automation.AutomationProperties.GetName(m)!.Contains("experimental")
                          && m.IsChecked == false && Tile("danielblnc")?.IsChecked == true, 5),
            "on an RX 7000 the mochizuki tile is the experimental one, danielblnc ticked as the ini names it");
        Scroll();
        save(main, "flow-3-reshade-rx7000");
        Click(Tile("mochizuki")!);
        check(card.Entry.MochizukiRdna3 == true, "picking mochizuki there is the opt-in to its RX 7000 network");
        until(() => false, 1);
        save(main, "flow-3-reshade-rx7000-picked");
        click(install);
        check(until(() => !main.Session.Busy, 30) && File.Exists(rdna3) && Backend() == "mochizuki",
            $"Install brings dlssnr-amd\\shaders-rdna3 and amd-nr.ini runs mochizuki ({Backend()})");

        // Back as it was.
        Machine(real);
        card.Entry.MochizukiRdna3 = null;
        File.Delete(ini);
        Show();
        click(install);
        check(until(() => !main.Session.Busy, 30) && !File.Exists(rdna3), "on the real card an install takes the RX 7000 network out again");
    }
}
