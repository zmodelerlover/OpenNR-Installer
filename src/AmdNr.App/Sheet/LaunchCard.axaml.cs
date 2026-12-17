using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using AmdNr.Core;

namespace AmdNr.App;

public partial class LaunchCard : UserControl
{
    public LaunchCard() => InitializeComponent();

    /// <summary>The state of one game: null hides the card, a line that is needed is amber and says so.</summary>
    public void Show(LaunchSetup? setup)
    {
        IsVisible = setup is not null;
        if (setup is null) return;
        var step = setup.Need == LaunchNeed.Line;
        Box.Classes.Set("check", !step);
        Glyph.Data = Ui.Icon(step ? "IconWarn" : "IconOk");
        Glyph.Foreground = Title.Foreground = Ui.Brush(step ? "Warn" : "Ok");
        Title.Text = Ui.Text(step ? "Str.LaunchStepTitle" : "Str.LaunchDoneTitle");
        Body.Text = Ui.Text(step ? "Str.LaunchStepBody" : "Str.LaunchDoneBody");
        Body.Foreground = Steps.Foreground = Ui.Brush(step ? "WarnText" : "Muted");
        Line.Text = setup.Line;
        CopyButton.Content = Ui.Text("Str.LaunchCopy");
        string[] launchers = setup.Launcher == LinuxLauncher.None
            ? [nameof(LinuxLauncher.Steam), nameof(LinuxLauncher.Heroic), nameof(LinuxLauncher.Lutris), "Other"]
            : [setup.Launcher.ToString()];
        Steps.Text = string.Join(Environment.NewLine, launchers.Select(l => Ui.Format($"Str.Launch{l}", setup.Value)));
    }

    private async void OnCopy(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
            await clipboard.SetTextAsync(Line.Text);
            CopyButton.Content = Ui.Text("Str.LaunchCopied");
        }
        catch (Exception x) when (x is InvalidOperationException or TimeoutException or System.Runtime.InteropServices.ExternalException)
        {
            Line.SelectAll(); // no clipboard to be had: Ctrl+C on the line itself
            Line.Focus();
        }
    }
}
