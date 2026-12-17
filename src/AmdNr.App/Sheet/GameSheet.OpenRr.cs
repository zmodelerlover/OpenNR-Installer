// OpenRR on the OptiScaler route, on an RX 9000 card: a box, ticked unless unticked, in a 64-bit D3D12 or Vulkan game
// (on an RX 7000 or RDNA3 / RDNA 3.5 graphics, experimental and off unless ticked, where the version has their kernels)
// NVIDIA lists with Ray Reconstruction (api-db.json's "rr", RrGames.cs) or a D3D12 one with an nvngx_dlssd.dll; a
// listed game marked not compatible or on RTX Remix gets the line saying why it cannot have it, every other game no
// card at all. The line under the box says what the game's nvngx_dlssd.dll means for it. What it installs is
// Work.OpenRr.cs.

using Avalonia.Interactivity;
using AmdNr.Core;

namespace AmdNr.App;

public partial class GameSheet
{
    private static bool CarriesOpenRr(ComponentRelease opti) => opti.Components.ContainsKey(PayloadManifest.OpenRrComponent);

    private bool Rx7000 => Session.Machine?.Rx7000 == true;

    /// <summary>An RX 7000 card where the version chosen carries OpenRR's kernels for it.</summary>
    private bool OpenRrRx7000 => !Rdna4 && Rx7000 && _version?.Opti is { } opti && opti.Components.ContainsKey(PayloadManifest.OpenRrGfx11Component);

    private bool OffersOpenRr(GameCard card) => OpenRrCardFor(card) == OpenRrCard.Offered;

    /// <summary>The listed Ray Reconstruction game this is, or null.</summary>
    private RrGame? ListedRr(GameCard card) =>
        Session.ApiDb?.RrGameFor(card.Entry.AppId, card.Graphics?.Executable ?? card.Entry.Executable, card.Entry.CustomName,
            card.Entry.Name, Path.GetFileName(card.Path.TrimEnd('\\', '/')));

    private OpenRrCard OpenRrCardFor(GameCard card)
    {
        if (!card.Entry.Preset.IsOptiScaler() || RouteUndecided(card) || !Rdna4 && !OpenRrRx7000) return OpenRrCard.Hidden;
        var listed = ListedRr(card);
        // The lines saying why a listed game cannot have it do not depend on the version chosen.
        if (Work.OpenRrRefusal(listed) is { } refused) return refused;
        if (_version?.Opti is not { } opti || !CarriesOpenRr(opti)) return OpenRrCard.Hidden;
        var target = TargetFor(card);
        var block = Work.OpenRrBlocked(target, OptiApi(card));
        // The dlssd scan only decides an unlisted game.
        var hasDlssd = listed is null && block == OpenRrBlock.None && Work.OpenRrDlssd(target).Count > 0;
        return Work.OpenRrCardFor(listed, block, hasDlssd, (card.Graphics ?? GraphicsDetector.Detect(card.Path)).All.Contains(GraphicsApi.D3D12));
    }

    /// <summary>The box's answer for an install, null where it is not offered (OptiScaler.ini is then left alone).</summary>
    private bool? WantsOpenRr(GameCard card) =>
        OffersOpenRr(card) ? !WantsWrongGpuRr(card) && (card.Entry.OpenRr ?? !OpenRrRx7000) : null;

    /// <summary>OpenRR's download when ticked, and NVIDIA's nvngx_dlssd.dll 310.9.1 when the game needs it.</summary>
    private string[] OpenRrComponents(GameCard card, PayloadPins pins) =>
        pins.OpenRr != true ? []
        : [PayloadManifest.OpenRrComponent,
           .. Work.OpenRrNeedsDlssd(TargetFor(card), OptiApi(card)) ? [PayloadManifest.OpenRrDlssdComponent] : Array.Empty<string>(),
           .. OpenRrRx7000 ? [PayloadManifest.OpenRrGfx11Component] : Array.Empty<string>(),
           .. Radv ? [PayloadManifest.OpenRrRadvComponent] : Array.Empty<string>()];

    private void ShowOpenRr()
    {
        if (_card is not { } card) return;
        if (!Looked(card))
        {
            ShowChecking(card);
            return;
        }
        var shown = OpenRrCardFor(card);
        var offered = shown == OpenRrCard.Offered;
        var listed = ListedRr(card);
        var (chip, kind, line, status) = shown switch
        {
            OpenRrCard.Vulkan or OpenRrCard.NotCompatible => (Ui.Text("Str.OpenRrBlockedChip"), "err", Ui.Format("Str.OpenRrNotCompatible", listed!.Title), ""),
            OpenRrCard.Remix => (Ui.Text("Str.OpenRrBlockedChip"), "err", Ui.Format("Str.OpenRrRemix", listed!.Title), ""),
            OpenRrCard.Offered => OpenRrLineFor(TargetFor(card), OptiApi(card)),
            _ => ("", "", "", ""),
        };
        _setting = true;
        OpenRrSection.IsVisible = shown != OpenRrCard.Hidden;
        OpenRrSection.BoxEnabled = offered;
        OpenRrSection.IsChecked = offered && WantsOpenRr(card) == true;
        OpenRrSection.Title = Ui.Text(OpenRrRx7000 ? "Str.OpenRrToggleRx7000" : "Str.OpenRrToggle");
        OpenRrSection.Note = Ui.Text(OpenRrRx7000 ? "Str.OpenRrNoteRx7000" : "Str.OpenRrNote");
        // A listed game says so on the chip's tooltip.
        OpenRrSection.Chip(chip, kind, offered && listed is not null ? Ui.Format("Str.OpenRrListed", listed.Title) : null, status);
        OpenRrSection.Line = line;
        // Older OpenRR versions have no RX 7000 kernels
        OpenRrSection.Versions(offered && !OpenRrRx7000 ? Session.Manifest?.OpenRrVersions().Select(c => c.Version).ToList() ?? [] : [],
            Pins().OpenRrVersion, Ui.Text("Str.OpenRrVersionTip"), OnOpenRrVersion);
        _setting = false;
        ShowExtras();
    }

    /// <summary>A version picked in the tile's menu. The newest is the same as no choice, so the game follows new releases.</summary>
    private void OnOpenRrVersion(string version)
    {
        if (_card is not { } card) return;
        card.Entry.OpenRrVersion = Session.Manifest?.OpenRrVersions().FirstOrDefault()?.Version == version ? null : version;
        Library.Save();
        ShowInstallLabel();
        _ = RefreshAsync();
    }

    /// <summary>The opt-ins' divider and the row of three show while any tile in them does.</summary>
    private void ShowExtras()
    {
        SrFgPair.IsVisible = OpenSrSection.IsVisible || OpenRrSection.IsVisible || OpenFgSection.IsVisible;
        OptiExtras.IsVisible = SrFgPair.IsVisible || WrongGpuSection.IsVisible || WrongGpuRrSection.IsVisible || HostFgSection.IsVisible;
        CountModules();
        FitModules();
    }

    /// <summary>As many cards side by side as fit at about 230 px each: three on a wide sheet, fewer on a narrow window.</summary>
    private void OnModulesSized(object? sender, Avalonia.Controls.SizeChangedEventArgs e) => FitModules();

    private void FitModules()
    {
        var shown = new[] { OpenSrSection, OpenRrSection, OpenFgSection }.Count(t => t.IsVisible);
        var columns = Math.Clamp((int)(SrFgPair.Bounds.Width / 230), 1, Math.Max(1, shown));
        if (SrFgPair.Columns == columns) return;
        SrFgPair.Columns = columns;
        SrFgPair.Rows = 0;
    }

    /// <summary>"2 of 3 on" over the row: the ticked ones of those shown.</summary>
    private void CountModules()
    {
        var shown = new[] { OpenSrSection, OpenRrSection, OpenFgSection }.Where(t => t.IsVisible).ToList();
        ModulesCount.Text = Ui.Format("Str.ModulesCount", shown.Count(t => t.IsChecked == true), shown.Count);
    }

    /// <summary>What the game's nvngx_dlssd.dll means for OpenRR, as the chip, its colour and the line beside it. None
    /// is a listed game: 310.9.1 is supplied.</summary>
    private static (string Chip, string Kind, string Line, string Status) OpenRrLineFor(string target, GraphicsApi? api)
    {
        var found = Work.OpenRrDlssd(target);
        if (found.Count == 0) return (Ui.Text("Str.OpenRrMissingChip"), "", Ui.Text("Str.OpenRrHint"), Ui.Text("Str.ModuleFetched"));
        // A Vulkan game: opennr-rr\'s copy is read first and the game keeps its own
        var vulkan = Work.OpenRrVulkan(target, api);
        if (vulkan && found[0].Works || found.FirstOrDefault(d => !d.Works) is not { } off)
            return (Ui.Text("Str.OpenRrFoundChip"), "ok", Ui.Text("Str.OpenRrFoundLine"), Ui.Text("Str.ModuleReady"));
        var version = off.Version?.ToString() ?? "?";
        return (Ui.Format("Str.OpenRrVersionChip", version), "warn",
            Ui.Format(!Work.SupplyOpenRrDlssd ? "Str.OpenRrOtherDlssd" : vulkan ? "Str.OpenRrSuppliedVulkan" : "Str.OpenRrSupplied",
                off.Path, version), Work.SupplyOpenRrDlssd ? Ui.Format("Str.ModuleUpdates", "310.9.1") : "");
    }

    private void OnOpenRrChanged(object? sender, RoutedEventArgs e)
    {
        if (_setting || _card is not { } card) return;
        card.Entry.OpenRr = OpenRrSection.IsChecked == true;
        // One Ray Reconstruction per game: OpenRR ticked unticks WrongGPU's.
        if (card.Entry.OpenRr == true && WrongGpuRrSection.IsChecked == true) card.Entry.WrongGpuRr = false;
        Library.Save();
        ShowWrongGpu();
        ShowInstallLabel();
        // A different set of files: the pre-flight says so again.
        _ = RefreshAsync();
    }
}
