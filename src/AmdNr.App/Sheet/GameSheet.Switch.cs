// Trading one route for the other: asked first, and the one in the folder comes out only once everything the other
// needs is downloaded and nothing refuses it, so a switch that cannot be finished leaves the game as it was.

using AmdNr.Core;

namespace AmdNr.App;

public partial class GameSheet
{
    private async Task<bool> AskSwitchAsync(GameCard card)
    {
        var to = card.Entry.Preset.Family();
        var from = to == RouteFamily.OptiScaler ? RouteFamily.ReShade : RouteFamily.OptiScaler;
        return await ChoiceDialog.ShowAsync(_shell, Ui.Format("Str.SwitchTitle", to),
            Ui.Format("Str.SwitchBody", card.Name, from, to),
            [
                ("switch", Ui.Format("Str.SwitchYes", from, to), Ui.Text("Str.SwitchYesBody")),
                ("keep", Ui.Text("Str.Dismiss"), Ui.Format("Str.SwitchNoBody", from)),
            ]) == "switch";
    }

    /// <summary>Whether the other route is out and this one can go in. <paramref name="check"/> is this one's pre-flight.</summary>
    private async Task<bool> TakeOtherRouteOutAsync(GameCard card, Func<Report> check)
    {
        Report report;
        try { report = await Task.Run(check); }
        catch (Exception e) { report = Failure(e); }
        if (report.Failed)
        {
            Show(report);
            WriteLog(report, $"switch refused, nothing changed -> {card.Path}");
            ShowStep(StepInstall, failed: true);
            ShowOutcome(report, "Str.Install", card.Name);
            await OfferCloseAsync(card, card.Entry.Preset);
            Status(Ui.Text("Str.LogSaved"));
            return false;
        }
        var removed = await RunUninstallAsync(card, InstalledPreset(card), removeConfig: false);
        if (!removed.Failed && !card.Installed) return true;
        ShowOutcome(removed, "Str.Uninstall", card.Name);
        return false;
    }
}
