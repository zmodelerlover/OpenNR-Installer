// The game sheet's left column. Only markup of its own: each button hands its click to the sheet it sits in.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AmdNr.App;

public partial class SheetSide : UserControl
{
    public static readonly StyledProperty<object?> AboveProperty = AvaloniaProperty.Register<SheetSide, object?>(nameof(Above));
    public static readonly StyledProperty<object?> BelowProperty = AvaloniaProperty.Register<SheetSide, object?>(nameof(Below));

    public SheetSide() => InitializeComponent();

    /// <summary>Under Play: the sheet's Install button and its progress.</summary>
    public object? Above { get => GetValue(AboveProperty); set => SetValue(AboveProperty, value); }

    /// <summary>Under Install: Uninstall and Report.</summary>
    public object? Below { get => GetValue(BelowProperty); set => SetValue(BelowProperty, value); }

    /// <summary>Set by the sheet as it is built. Not looked up the visual tree: auto-update drives a sheet
    /// that has never been laid out, where there is no tree yet, and the switch it sets fires at once.</summary>
    internal GameSheet Sheet { get; set; } = null!;

    private void OnPlay(object? sender, RoutedEventArgs e) => Sheet.OnPlay(sender, e);
    private void OnOpenFolder(object? sender, RoutedEventArgs e) => Sheet.OnOpenFolder(sender, e);
    private void OnRemoveGame(object? sender, RoutedEventArgs e) => Sheet.OnRemoveGame(sender, e);
    private void OnPickCover(object? sender, RoutedEventArgs e) => Sheet.OnPickCover(sender, e);
    private void OnResetCover(object? sender, RoutedEventArgs e) => Sheet.OnResetCover(sender, e);
    private void OnAutoUpdateChanged(object? sender, RoutedEventArgs e) => Sheet.OnAutoUpdateChanged(sender, e);
    private void OnExportSettings(object? sender, RoutedEventArgs e) => Sheet.OnExportSettings(sender, e);
    private void OnImportSettings(object? sender, RoutedEventArgs e) => Sheet.OnImportSettings(sender, e);
}
