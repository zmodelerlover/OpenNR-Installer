// OpenSR and OpenFG on the OptiScaler route: two tiles side by side, off unless ticked, where the OptiScaler version
// chosen carries them, in a 64-bit game (OpenFG in a 32-bit one too, 2X-6X on the finished frame). An RX 9000 card gets them; an RX 7000 or RDNA3 / RDNA 3.5 graphics too, marked
// experimental, with their gfx11 kernels; an RX 6000 graphics card OpenSR alone, preset K only, experimental, with its
// gfx103 kernels, where the OptiScaler version carries them; any other card none at all, as OpenRR. A game on an API they do not run on
// sees them greyed with the reason. The line under each says what the game's nvngx_dlss.dll or nvngx_dlssg.dll means
// for it, and the menu in the title row picks OpenSR's preset, or where OpenFG takes its frames: the game's DLSS-FG, or 2X-6X from the upscaler
// (the only way in a D3D11 game and a 32-bit one). What they install is Work.OpenSrFg.cs.

using Avalonia.Interactivity;
using AmdNr.Core;

namespace AmdNr.App;

public partial class GameSheet
{
    private bool SrFgCard => Rdna4 || Rx7000;

    private bool SrFgRx7000 => !Rdna4 && Rx7000;

    /// <summary>An RX 6000 graphics card (not an RDNA2 APU, which OpenSR refuses): OpenSR there, K only, no OpenFG.</summary>
    private bool SrFgRx6000 => !Rdna4 && !Rx7000 && Session.Machine?.Rx6000Card == true;

    /// <summary>Whether the tile shows for this game (never on a card they do not run on) and what keeps its box greyed.</summary>
    private (bool Shown, SrFgBlock Block) SrFgFor(GameCard card, bool sr)
    {
        var component = !sr ? PayloadManifest.OpenFgComponent
            : SrFgRx6000 ? PayloadManifest.OpenSrGfx103Component : PayloadManifest.OpenSrComponent;
        if (!(SrFgCard || sr && SrFgRx6000) || !card.Entry.Preset.IsOptiScaler() || RouteUndecided(card) || _version?.Opti is not { } opti
            || !opti.Components.ContainsKey(component)) return (false, SrFgBlock.None);
        var block = sr ? Work.OpenSrBlocked(TargetFor(card), OptiApi(card)) : Work.OpenFgBlocked(TargetFor(card), OptiApi(card));
        return (block != SrFgBlock.Width, block);
    }

    private bool OffersSrFg(GameCard card, bool sr) => SrFgFor(card, sr) is (true, SrFgBlock.None);

    /// <summary>0 for the game's DLSS-FG; 2 to 6 from the upscaler, which a D3D11 game always takes.</summary>
    private int OpenFgMultiplier(GameCard card) =>
        card.Entry.OpenFgMultiplier is int m and >= 2 and <= 6 ? m : Work.OpenFgMultiplied(TargetFor(card), OptiApi(card)) ? 2 : 0;

    /// <summary>The pins with the two boxes' answers on them.</summary>
    private void SrFgPins(GameCard card, PayloadPins pins)
    {
        pins.OpenSr = OffersSrFg(card, true) ? card.Entry.OpenSr == true : null;
        pins.OpenSrPreset = Work.OpenSrPresetOn(card.Entry.OpenSrPreset, SrFgRx6000);
        pins.OpenFg = OffersSrFg(card, false) ? card.Entry.OpenFg == true : null;
        pins.OpenFgMultiplier = OpenFgMultiplier(card);
    }

    /// <summary>Their downloads when ticked, the RX 7000 or RX 6000 kernels on such a card, and danielblnc's DLSS-FG download of
    /// nvngx_dlssg.dll for OpenFG in a game without one.</summary>
    private string[] SrFgComponents(GameCard card, PayloadPins pins) =>
    [
        .. pins.OpenSr == true ? [PayloadManifest.OpenSrComponent] : Array.Empty<string>(),
        .. pins.OpenSr == true && SrFgRx7000 ? [PayloadManifest.OpenSrGfx11Component] : Array.Empty<string>(),
        .. pins.OpenSr == true && SrFgRx6000 ? [PayloadManifest.OpenSrGfx103Component] : Array.Empty<string>(),
        .. pins.OpenSr == true && Radv ? [PayloadManifest.OpenSrRadvComponent] : Array.Empty<string>(),
        .. pins.OpenSr == true && OpenSrAco ? [PayloadManifest.OpenSrAcoComponent] : Array.Empty<string>(),
        .. pins.OpenFg == true ? [PayloadManifest.OpenFgComponent] : Array.Empty<string>(),
        .. pins.OpenFg == true && SrFgRx7000 ? [PayloadManifest.OpenFgGfx11Component] : Array.Empty<string>(),
        .. pins.OpenFg == true && Work.OpenFgBringsDlssg(TargetFor(card), pins) ? [PayloadManifest.DlssgComponent] : Array.Empty<string>(),
        .. pins.OpenSr == true && Work.OpenSrBringsDlss(TargetFor(card), pins) ? [PayloadManifest.HostDlssComponent] : Array.Empty<string>(),
    ];

    private string FgModeName(int multiplier) => multiplier >= 2 ? $"{multiplier}X" : Ui.Text("Str.OpenFgModeDlssg");

    private void ShowOpenSrFg()
    {
        if (_card is not { } card) return;
        if (!Looked(card))
        {
            ShowChecking(card);
            return;
        }
        var target = TargetFor(card);
        var multiplier = OpenFgMultiplier(card);
        _setting = true;
        foreach (var sr in new[] { true, false })
        {
            var tile = sr ? OpenSrSection : OpenFgSection;
            var (shown, block) = SrFgFor(card, sr);
            var offered = shown && block == SrFgBlock.None;
            var name = sr ? "OpenSr" : "OpenFg";
            var gpu = SrFgRx7000 ? "Rx7000" : sr && SrFgRx6000 ? "Rx6000" : "";
            tile.IsVisible = shown;
            tile.BoxEnabled = offered;
            tile.IsChecked = offered && (sr ? card.Entry.OpenSr : card.Entry.OpenFg) == true;
            tile.Title = Ui.Text(!sr && Work.IsX86(target) ? "Str.OpenFgToggleX86" : $"Str.{name}Toggle{gpu}");
            tile.Note = Ui.Text($"Str.{name}Note{gpu}");
            var (chip, kind, line, status) = block != SrFgBlock.None ? (Ui.Text("Str.SrFgApiChip"), "err", Ui.Text($"Str.{name}ApiLine"), "")
                : sr ? OpenSrLine(target, _version?.Opti?.Components.ContainsKey(PayloadManifest.HostDlssComponent) == true)
                : OpenFgLine(target, multiplier);
            tile.Chip(chip, kind, status: status);
            tile.Line = line;
        }
        OpenSrSection.Versions(OpenSrSection.IsChecked == true ? Work.OpenSrPresetsOn(SrFgRx6000) : [],
            Work.OpenSrPresetOn(card.Entry.OpenSrPreset, SrFgRx6000),
            Ui.Text("Str.OpenSrPresetTip"), OnOpenSrPreset);
        var modes = (Work.OpenFgMultiplied(target, OptiApi(card)) ? [] : new[] { 0 }).Concat(Enumerable.Range(2, 5)).Select(FgModeName).ToList();
        OpenFgSection.Versions(OpenFgSection.IsChecked == true ? modes : [], FgModeName(multiplier), Ui.Text("Str.OpenFgModeTip"), OnOpenFgMode);
        _setting = false;
        ShowExtras();
    }

    /// <summary>The chip and line for OpenSR; <paramref name="fetch"/>: NVIDIA's nvngx_dlss.dll is downloaded where the
    /// game has no DLSS 310.5 or newer.</summary>
    private static (string Chip, string Kind, string Line, string Status) OpenSrLine(string target, bool fetch)
    {
        var best = Work.OpenSrDlss(target).FirstOrDefault();
        var chip = best is null ? Ui.Text("Str.OpenSrMissingChip") : Ui.Format("Str.OpenSrFoundChip", best.Version?.ToString() ?? "?");
        if (best?.Version >= Work.OpenSrFloor) return (chip, "ok", Ui.Text("Str.OpenSrFoundLine"), Ui.Text("Str.ModuleReady"));
        if (fetch && Work.OpenSrDlssCopied(target)) return (chip, "ok", Ui.Text("Str.OpenSrFetchLine"), Ui.Text("Str.ModuleReady"));
        if (fetch) return (chip, "warn", Ui.Text("Str.OpenSrFetchLine"), Ui.Text("Str.ModuleFetched"));
        if (best is null) return (chip, "warn", Ui.Text("Str.OpenSrMissingLine"), "");
        var version = best.Version?.ToString() ?? "?";
        return best.Version >= Work.OpenSrKFloor ? (chip, "warn", Ui.Format("Str.OpenSrKOnlyLine", best.Path, version), Ui.Text("Str.ModuleKOnly"))
            : (chip, "warn", Ui.Format("Str.OpenSrOldLine", best.Path, version), Ui.Text("Str.ModuleTooOld"));
    }

    private static (string Chip, string Kind, string Line, string Status) OpenFgLine(string target, int multiplier) =>
        Work.OpenFgDlssg(target).FirstOrDefault() is { } dlssg
            ? (Ui.Format("Str.OpenFgFoundChip", dlssg.Version?.ToString() ?? "?"), "ok",
               multiplier >= 2 ? Ui.Format("Str.OpenFgUpscalerLine", multiplier) : Ui.Text("Str.OpenFgFoundLine"), Ui.Text("Str.ModuleReady"))
            : (Ui.Text("Str.OpenFgMissingChip"), "warn", Ui.Text("Str.OpenFgMissingLine"), Ui.Text("Str.ModuleFetched"));

    private void OnOpenSrChanged(object? sender, RoutedEventArgs e)
    {
        if (_setting || _card is not { } card) return;
        card.Entry.OpenSr = OpenSrSection.IsChecked == true;
        SrFgChanged();
    }

    /// <summary>One frame generation per game: OpenFG ticked unticks danielblnc's DLSS-FG, and the other way round
    /// (OnHostFgChanged).</summary>
    private void OnOpenFgChanged(object? sender, RoutedEventArgs e)
    {
        if (_setting || _card is not { } card) return;
        card.Entry.OpenFg = OpenFgSection.IsChecked == true;
        if (card.Entry.OpenFg == true) card.Entry.HostFg = false;
        SrFgChanged();
    }

    private void OnOpenSrPreset(string preset)
    {
        // K is all an RX 6000 offers: the preset saved for another card stays.
        if (_card is not { } card || SrFgRx6000) return;
        card.Entry.OpenSrPreset = preset == Work.OpenSrPresets[0] ? null : preset;
        SrFgChanged();
    }

    private void OnOpenFgMode(string mode)
    {
        if (_card is not { } card) return;
        card.Entry.OpenFgMultiplier = int.TryParse(mode.TrimEnd('X'), out var m) ? m : null;
        SrFgChanged();
    }

    private void SrFgChanged()
    {
        Library.Save();
        ShowHostFg();
        ShowInstallLabel();
        // A different set of files or keys: the pre-flight says so again.
        _ = RefreshAsync();
    }
}
