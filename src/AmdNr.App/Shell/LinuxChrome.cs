// Outside Windows the title bar is ours alone. X11 has no way to draw into the system's bar the way Windows
// lets us, so the system's goes (no decorations) and ours takes its work: dragging, double-click to maximise,
// the three buttons on the right in the order KDE and GNOME use, and resizing from the edges.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AmdNr.App;

internal static class LinuxChrome
{
    private const double Edge = 6;
    private static readonly Dictionary<WindowEdge, Cursor> Cursors = [];

    private static readonly Geometry Minimize = Geometry.Parse("M0,4.4 H10 V5.6 H0 Z");
    private static readonly Geometry Maximize = Geometry.Parse("F0 M0,0 H10 V10 H0 Z M1.2,1.2 V8.8 H8.8 V1.2 Z");
    private static readonly Geometry Restore =
        Geometry.Parse("F0 M0,2 H8 V10 H0 Z M1.2,3.2 V8.8 H6.8 V3.2 Z M2,0 H10 V8 H8.8 V1.2 H3.2 V2 H2 Z");

    public static void Apply(Window window, Border titleBar)
    {
        if (OperatingSystem.IsWindows()) return;
        window.ExtendClientAreaToDecorationsHint = false;
        window.SystemDecorations = SystemDecorations.None;

        titleBar.IsHitTestVisible = true;
        titleBar.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(titleBar).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2) Toggle(window);
            else window.BeginMoveDrag(e);
        };

        var maximize = Caption(Maximize, () => Toggle(window), "Maximize");
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Margin = new Thickness(0, 0, 8, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                Caption(Minimize, () => window.WindowState = WindowState.Minimized, "Minimize"),
                maximize,
                Caption(Ui.Icon("IconClose"), window.Close, "Close", "close"),
            },
        };
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty)
                ((PathIcon)maximize.Content!).Data = window.WindowState == WindowState.Maximized ? Restore : Maximize;
        };
        var content = titleBar.Child;
        titleBar.Child = null;
        titleBar.Child = new Grid { Children = { content!, buttons } };

        // Resizing: near an edge the cursor says which way, and a press hands the drag to the window manager.
        window.AddHandler(InputElement.PointerMovedEvent, (_, e) =>
            window.Cursor = EdgeAt(window, e.GetPosition(window)) is { } edge ? Cursors.GetValueOrDefault(edge) ?? (Cursors[edge] = new Cursor(CursorOf(edge))) : null,
            Avalonia.Interactivity.RoutingStrategies.Tunnel);
        window.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (EdgeAt(window, e.GetPosition(window)) is not { } edge
                || !e.GetCurrentPoint(window).Properties.IsLeftButtonPressed) return;
            window.BeginResizeDrag(edge, e);
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    private static void Toggle(Window window) =>
        window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private static Button Caption(Geometry? icon, Action click, string name, string? extra = null)
    {
        var button = new Button { Content = new PathIcon { Data = icon }, Focusable = false };
        button.Classes.Add("caption");
        if (extra is not null) button.Classes.Add(extra);
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => click();
        return button;
    }

    private static WindowEdge? EdgeAt(Window window, Point p)
    {
        if (window.WindowState != WindowState.Normal || !window.CanResize) return null;
        var (w, h) = (window.Bounds.Width, window.Bounds.Height);
        bool left = p.X < Edge, right = p.X > w - Edge, top = p.Y < Edge, bottom = p.Y > h - Edge;
        return (left, right, top, bottom) switch
        {
            (true, _, true, _) => WindowEdge.NorthWest,
            (_, true, true, _) => WindowEdge.NorthEast,
            (true, _, _, true) => WindowEdge.SouthWest,
            (_, true, _, true) => WindowEdge.SouthEast,
            (true, _, _, _) => WindowEdge.West,
            (_, true, _, _) => WindowEdge.East,
            (_, _, true, _) => WindowEdge.North,
            (_, _, _, true) => WindowEdge.South,
            _ => null,
        };
    }

    private static StandardCursorType CursorOf(WindowEdge edge) => edge switch
    {
        WindowEdge.NorthWest => StandardCursorType.TopLeftCorner,
        WindowEdge.NorthEast => StandardCursorType.TopRightCorner,
        WindowEdge.SouthWest => StandardCursorType.BottomLeftCorner,
        WindowEdge.SouthEast => StandardCursorType.BottomRightCorner,
        WindowEdge.West => StandardCursorType.LeftSide,
        WindowEdge.East => StandardCursorType.RightSide,
        WindowEdge.North => StandardCursorType.TopSide,
        _ => StandardCursorType.BottomSide,
    };
}
