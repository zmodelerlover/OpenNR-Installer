// The first-run tour: a few cards over the page, saying where the library, a game's page, the modules,
// the problem report and Settings are. Shown once to someone new, and again from Settings.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace AmdNr.App;

public partial class TourSheet : UserControl
{
    private static readonly (string Key, string Icon)[] Steps =
    [
        ("Library", "IconGames"), ("Game", "IconTune"), ("Modules", "IconLayers"),
        ("Report", "IconReport"), ("Settings", "IconSettings"),
    ];

    private int _step;

    public TourSheet()
    {
        InitializeComponent();
        foreach (var _ in Steps) TourPips.Children.Add(new Border { Classes = { "pip" } });
    }

    public bool IsOpen => NotesDrawer.Classes.Contains("open");

    public void Show()
    {
        _step = 0;
        Draw();
        IsVisible = true;
        Dispatcher.UIThread.Post(() =>
        {
            NotesDrawer.Classes.Set("open", true);
            TourNext.Focus();
        }, DispatcherPriority.Render);
    }

    public async void Close()
    {
        NotesDrawer.Classes.Set("open", false);
        await Task.Delay(220);
        if (!IsOpen) IsVisible = false;
    }

    /// <summary>Left and Right go back and forward; Esc, handled by the window, ends it.</summary>
    public bool Key(Key key)
    {
        if (key == Avalonia.Input.Key.Right) Move(1);
        else if (key == Avalonia.Input.Key.Left) Move(-1);
        else return false;
        return true;
    }

    private void Move(int by)
    {
        var to = _step + by;
        if (to < 0) return;
        if (to >= Steps.Length) { Close(); return; }
        _step = to;
        Draw();
    }

    private void Draw()
    {
        var (key, icon) = Steps[_step];
        TourIcon.Data = Ui.Icon(icon);
        TourStep.Text = Ui.Format("Str.TourStepOf", _step + 1, Steps.Length);
        TourTitle.Text = Ui.Text($"Str.Tour{key}Title");
        TourBody.Text = Ui.Text($"Str.Tour{key}Body");
        TourBack.IsVisible = _step > 0;
        TourNext.Content = Ui.Text(_step == Steps.Length - 1 ? "Str.TourDone" : "Str.TourNext");
        for (var i = 0; i < TourPips.Children.Count; i++)
        {
            TourPips.Children[i].Classes.Set("done", i < _step);
            TourPips.Children[i].Classes.Set("here", i == _step);
        }
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();

    private void OnBack(object? sender, RoutedEventArgs e) => Move(-1);

    private void OnNext(object? sender, RoutedEventArgs e) => Move(1);
}
