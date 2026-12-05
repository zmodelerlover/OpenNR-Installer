// Which runtime the add-on runs, picked per game on a ReShade route: tiles like the OptiScaler route's, one ticked, for
// danielblnc and mochizuki where the card and the add-on version run mochizuki. The pick goes into amd-nr.ini at install
// (Work.AddonBackend.cs); the page opens on what that ini names, or on the add-on's default when it names none. On an
// RX 7000 or RX 6000 picking mochizuki is also the opt-in to its network (GameSheet.Rdna3.cs), and danielblnc the
// opt-out.

using Avalonia.Controls;
using Avalonia.Interactivity;
using AmdNr.Core;

namespace AmdNr.App;

public partial class GameSheet
{
    private CheckBox? _addonMochizuki, _addonDaniel;
    private Grid? _addonRow;
    // The pick made on this page since it opened, written at the next install; null keeps the ini as it is.
    private string? _addonPick;
    // What amd-nr.ini named when this game's page was opened on this route.
    private (GameCard Card, Preset Preset)? _addonIniFor;
    private string? _addonIni;

    /// <summary>Forgets the pick and the ini read: the page opened, or an install wrote it.</summary>
    private void ForgetAddonPick()
    {
        _addonPick = null;
        _addonIniFor = null;
    }

    /// <summary>Whether this ReShade-route page offers the choice: mochizuki runs here (RX 9000, or an RX 7000 / RX 6000
    /// with an add-on that runs its network).</summary>
    private bool OffersAddonPick(GameCard card) =>
        !card.Entry.Preset.IsOptiScaler() && card.Entry.Preset != Preset.FiveM
        && (Rdna4 && OffersMochizuki(card) || OffersMochizukiRdna3(card) || OffersMochizukiRdna2(card));

    /// <summary>The runtime the tiles show: the pick, else what the ini names, else the add-on's default; mochizuki only
    /// where an install brings it.</summary>
    private string AddonRuns(GameCard card)
    {
        if (_addonIniFor != (card, card.Entry.Preset))
        {
            _addonIni = Work.AddonBackend(TargetFor(card), card.Entry.Preset);
            _addonIniFor = (card, card.Entry.Preset);
        }
        var mochizuki = WantsMochizuki(card);
        var runs = _addonPick ?? _addonIni ?? (mochizuki ? MochizukiRuntime : Work.DanielBackend);
        return runs == MochizukiRuntime && mochizuki ? MochizukiRuntime : Work.DanielBackend;
    }

    /// <summary>What the install writes into amd-nr.ini: the pick, where this page offers one.</summary>
    private string? AddonBackendPick(GameCard card) =>
        _addonPick is { } pick && OffersAddonPick(card) && (pick != MochizukiRuntime || WantsMochizuki(card)) ? pick : null;

    /// <summary>Called from ShowMochizuki on every route; the OptiScaler route hides it.</summary>
    private void ShowAddonRuntimes(GameCard card)
    {
        var offered = OffersAddonPick(card);
        if (_addonRow is null)
        {
            if (!offered) return;
            _addonRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), Margin = new Avalonia.Thickness(-4, 0) };
            _addonMochizuki = AddonTile(0);
            _addonDaniel = AddonTile(1);
            Label(_addonDaniel, "danielblnc", "205 MB");
            MochizukiSection.Children.Insert(1, _addonRow);
        }
        _addonRow.IsVisible = offered;
        if (!offered) return;
        var fp16 = !Rdna4;
        Label(_addonMochizuki!, fp16 ? "mochizuki, experimental" : "mochizuki", fp16 ? "380 MB" : "350 MB");
        var runs = AddonRuns(card);
        _setting = true;
        _addonMochizuki!.IsChecked = runs == MochizukiRuntime;
        _addonDaniel!.IsChecked = runs == Work.DanielBackend;
        _setting = false;
    }

    private CheckBox AddonTile(int column)
    {
        var box = new CheckBox { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        box.Click += OnAddonRuntimeClicked;
        var tile = new Border { Child = box, Margin = new Avalonia.Thickness(4, 0) };
        tile.Classes.Add("runtimeTile");
        box.IsCheckedChanged += (_, _) => tile.Classes.Set("on", box.IsChecked == true);
        Grid.SetColumn(tile, column);
        _addonRow!.Children.Add(tile);
        return box;
    }

    /// <summary>A tile picks its runtime; clicking the one already ticked keeps it.</summary>
    private void OnAddonRuntimeClicked(object? sender, RoutedEventArgs e)
    {
        if (_setting || _card is not { } card) return;
        _addonPick = sender == _addonMochizuki ? MochizukiRuntime : Work.DanielBackend;
        var mochizuki = _addonPick == MochizukiRuntime;
        if (OffersMochizukiRdna3(card)) card.Entry.MochizukiRdna3 = mochizuki;
        if (OffersMochizukiRdna2(card)) card.Entry.MochizukiRdna2 = mochizuki;
        Library.Save();
        ShowMochizuki();
        ShowInstallLabel();
        // On an RX 7000 or RX 6000 a different set of files: the pre-flight says so again.
        _ = RefreshAsync();
    }
}
