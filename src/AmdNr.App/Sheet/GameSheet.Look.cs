// The look at the game's folder the module tiles and the pre-flight read (Work.Look.cs), taken off the UI thread each
// time the page opens. Until it is there the page shows at once, OpenSR, OpenRR and OpenFG say they are checking with
// their boxes greyed, the tiles that only some games get wait out of sight, and Install waits; then they are drawn
// from it.

using AmdNr.Core;

namespace AmdNr.App;

public partial class GameSheet
{
    private Task? _look;
    private string? _lookTarget;

    /// <summary>Whether the look at this game's folder is there; if not, it is started, and what waited for it is drawn
    /// once it is there.</summary>
    private bool Looked(GameCard card)
    {
        var target = TargetFor(card);
        if (Work.Remembers(target)) return true;
        if (_look is not { IsCompleted: false } || _lookTarget != target)
        {
            _lookTarget = target;
            _look = LookAsync(card, target);
        }
        return false;
    }

    private async Task LookAsync(GameCard card, string target)
    {
        await Task.Run(() => Work.Remember(target));
        if (_card != card || TargetFor(card) != target) return;
        // What waited for it: the tiles, Install and the pre-flight
        ShowWrongGpu();
        Lock(Session.Busy);
        ShowInstallLabel();
        // Not over the result of the install or uninstall that made the look necessary.
        if (!ResultBanner.IsVisible) _ = RefreshAsync();
    }

    /// <summary>The pre-flight while the look is taken: it says it is checking, and runs once the look is there (LookAsync).</summary>
    private bool WaitsForLook(GameCard card)
    {
        if (Looked(card)) return false;
        Steps.IsVisible = false;
        _report.Clear();
        ShowPill(null, Ui.Text("Str.Checking"));
        return true;
    }

    /// <summary>The tile's own Install comes right after the page opened, before the look is there: it waits for it.</summary>
    private static async Task LookFirstAsync(GameCard card)
    {
        var target = TargetFor(card);
        if (!Work.Remembers(target)) await Task.Run(() => Work.Remember(target));
    }

    /// <summary>OpenSR, OpenRR and OpenFG while the look is taken: where they may show, greyed, checking.</summary>
    private void ShowChecking(GameCard card)
    {
        var route = card.Entry.Preset.IsOptiScaler() && !RouteUndecided(card) && _version?.Opti is { } opti ? opti : null;
        _setting = true;
        var x86 = card.Graphics?.Width == Route.X86;
        foreach (var (tile, name, component, on) in new[]
                 {
                     (OpenSrSection, "OpenSr", PayloadManifest.OpenSrComponent, card.Entry.OpenSr == true),
                     (OpenFgSection, "OpenFg", PayloadManifest.OpenFgComponent, card.Entry.OpenFg == true),
                     (OpenRrSection, "OpenRr", PayloadManifest.OpenRrComponent, card.Entry.OpenRr ?? !OpenRrRx7000),
                 })
        {
            var rr = tile == OpenRrSection;
            tile.IsVisible = route is not null && route.Components.ContainsKey(component)
                             && (rr ? (Rdna4 || OpenRrRx7000) && ListedRr(card) is not null : SrFgCard && !(tile == OpenSrSection && x86));
            var rx7000 = rr ? OpenRrRx7000 : SrFgRx7000;
            tile.Title = Ui.Text(tile == OpenFgSection && x86 ? "Str.OpenFgToggleX86" : rx7000 ? $"Str.{name}ToggleRx7000" : $"Str.{name}Toggle");
            tile.Note = Ui.Text(rx7000 ? $"Str.{name}NoteRx7000" : $"Str.{name}Note");
            tile.BoxEnabled = false;
            tile.IsChecked = on;
            tile.Chip("", "", status: Ui.Text("Str.Checking"));
            tile.Line = "";
            tile.Versions([], "", "", _ => { });
        }
        _setting = false;
        ShowExtras();
    }
}
