// How the last session went. The install cannot say whether the network then ran, and "is it working?"
// is the question Discord gets most; the logs the add-on and the runtime write beside the game answer
// it, so the sheet reads them whenever it shows the game and whenever the window comes back to the front.

using System.Globalization;
using Avalonia.Controls;
using AmdNr.Core;

namespace AmdNr.App;

public partial class GameSheet
{
    private int _sessionReads;

    /// <summary>Reads the last session off the game's folders and shows it. Only for a game with the mod
    /// in it: without that there is nothing that could have run.</summary>
    public async void ShowSession(GameCard card)
    {
        if (!card.Installed)
        {
            LastSession.IsVisible = false;
            return;
        }
        // An async void: whatever escapes it takes the window down, and this is a courtesy, not the install.
        try { await ShowSessionAsync(card); }
        catch (Exception e)
        {
            LastSession.IsVisible = false;
            InstallLog.Append($"last session could not be shown: {e}");
        }
    }

    private async Task ShowSessionAsync(GameCard card)
    {
        var read = ++_sessionReads;
        var folders = card.Folders;
        var result = await Task.Run(() => SessionLog.Last(folders));
        if (read != _sessionReads || _card != card) return;

        LastSession.IsVisible = true;
        LastSession.SessionLine.Text = result?.Line ?? "";
        LastSession.SessionLine.IsVisible = LastSession.SessionLine.Text.Length > 0;
        if (result is null)
        {
            Paint(Level.Info, "Str.SessionNever", "", card.InstalledVia == RouteFamily.OptiScaler ? NeverHint(card) : null);
            return;
        }

        var (level, title) = result.Outcome switch
        {
            SessionOutcome.Ran => (Level.Ok, "Str.SessionRan"),
            SessionOutcome.Crashed => (Level.Err, "Str.SessionCrashed"),
            SessionOutcome.Failed => (Level.Err, "Str.SessionFailed"),
            SessionOutcome.NotLoaded => (Level.Err, "Str.SessionNotLoaded"),
            _ => (Level.Warn, "Str.SessionNoFrames"),
        };
        var hint = result.Outcome switch
        {
            SessionOutcome.Ran => null,
            SessionOutcome.NoFrames => card.InstalledVia == RouteFamily.OptiScaler ? "Str.SessionNoFramesOpti" : "Str.SessionNoFramesReShade",
            SessionOutcome.NotLoaded => "Str.SessionNotLoadedHint",
            _ => "Str.SessionReportHint",
        };

        var culture = Culture();
        // The date the way the logs write theirs, the same in every language: a localised one mixed its
        // digits into the version beside it once the sentence read right to left.
        var parts = new List<string> { result.When.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) };
        if (result.Frames is { } frames && frames > 0) parts.Add(Ui.Format("Str.SessionFrames", frames.ToString("N0", culture)));
        if (result.NetworkMs is { } ms) parts.Add(Ui.Format("Str.SessionGpu", ms.ToString("0.0", culture)));
        if (result.Runtime is { } runtime) parts.Add(Ui.Format("Str.SessionRuntime", runtime));
        Paint(level, title, string.Join(" · ", parts), hint);

        void Paint(Level shown, string key, string detail, string? hintKey)
        {
            LastSession.SessionGlyph.Data = Ui.Glyph(shown);
            LastSession.SessionGlyph.Foreground = Ui.LevelBrush(shown);
            Ui.Localize(LastSession.SessionTitle, key);
            LastSession.SessionDetail.Text = detail;
            LastSession.SessionDetail.IsVisible = detail.Length > 0;
            LastSession.SessionHint.IsVisible = hintKey is not null;
            if (hintKey is not null) Ui.Localize(LastSession.SessionHint, hintKey);
        }
    }

    /// <summary>What to try when the game was played and OptiScaler left no log: Wine needs its override first, and
    /// another name is worth picking only where OptiScaler works under one.</summary>
    private string NeverHint(GameCard card) =>
        Host.Linux ? "Str.SessionNeverLinux"
        : Work.OneNameOnly(card.Graphics?.Width == Route.X86, OptiApi(card)) ? "Str.SessionNeverOneName" : "Str.SessionNeverOpti";

    private (bool Two, bool Session)? _infoLaid;

    /// <summary>The last session and the Detected box side by side, half the sheet each, both short; one under the
    /// other where half the sheet is too narrow for a game's path, and Detected across alone with no session.</summary>
    private void LayInfo()
    {
        var two = LastSession.IsVisible && InfoRow.Bounds.Width >= 620;
        if (_infoLaid == (two, LastSession.IsVisible)) return;
        _infoLaid = (two, LastSession.IsVisible);
        InfoRow.ColumnDefinitions = new(two ? "*,12,*" : "*");
        Grid.SetColumn(DetectedPart, two ? 2 : 0);
        Grid.SetRow(DetectedPart, two ? 0 : 1);
        Grid.SetColumnSpan(InfoRow.Children[^1], two ? 3 : 1);
        DetectedPart.Margin = new Avalonia.Thickness(0, !two && LastSession.IsVisible ? 12 : 0, 0, 0);
    }

    /// <summary>Dates and numbers the way the language on screen writes them. A language .NET has no
    /// culture for writes them as English does.</summary>
    internal static CultureInfo Culture()
    {
        // A private tag such as x-pirate is accepted by name and has no data behind it: formatting a
        // number with it threw, on every start once the list view put a game's page on screen.
        if (App.CurrentLanguage.StartsWith("x-", StringComparison.Ordinal)) return CultureInfo.GetCultureInfo("en-US");
        try { return CultureInfo.GetCultureInfo(App.CurrentLanguage, predefinedOnly: true); }
        catch (CultureNotFoundException) { return CultureInfo.GetCultureInfo("en-US"); }
    }
}
