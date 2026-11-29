using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace AmdNr.App;

public partial class OptionTile : UserControl
{
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<OptionTile, string?>(nameof(Title));
    public static readonly StyledProperty<string?> NoteProperty = AvaloniaProperty.Register<OptionTile, string?>(nameof(Note));
    public static readonly StyledProperty<bool> InlineProperty = AvaloniaProperty.Register<OptionTile, bool>(nameof(Inline));

    // A chip of this kind says what an unticked box means, and goes while the box is ticked.
    private const string OffKind = "off";
    private static readonly FontFamily Mono = new("Cascadia Mono, Consolas, monospace");
    private string _kind = "";
    private string _line = "";

    public OptionTile()
    {
        InitializeComponent();
        Box.IsCheckedChanged += (_, _) => Lit();
        Lay();
    }

    /// <summary>The box's name, and what screen readers call it. As a card, "Name (what it is, RX 9000)" is shown as the
    /// name over what it is, the RX 9000 left out: the tile only shows on a card that runs it.</summary>
    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }

    /// <summary>The (i)'s tooltip.</summary>
    public string? Note { get => GetValue(NoteProperty); set => SetValue(NoteProperty, value); }

    /// <summary>One thin row: the chip and the line beside the name, no rule and no state.</summary>
    public bool Inline { get => GetValue(InlineProperty); set => SetValue(InlineProperty, value); }

    /// <summary>The box was clicked.</summary>
    public event EventHandler<RoutedEventArgs>? Click;

    public bool? IsChecked { get => Box.IsChecked; set => Box.IsChecked = value; }

    public bool BoxEnabled { set => Box.IsEnabled = value; }

    /// <summary>What the chip means in a sentence: beside it inline, in the (i)'s tooltip on a card.</summary>
    public string Line
    {
        get => _line;
        set
        {
            _line = value;
            LineText.Text = value;
            ToolTip.SetTip(LineText, value);
            Tips();
            Lit();
        }
    }

    /// <summary>The chip: its text (none for no chip), its colour ("ok", "warn", "err", "" for grey, or "off" for a
    /// grey one shown only while unticked), an optional tooltip and, on a card, the state at the right edge.</summary>
    public void Chip(string text, string kind = "", string? tip = null, string status = "")
    {
        ChipText.Text = text;
        StatusText.Text = status;
        _kind = kind;
        var coloured = kind is "ok" or "warn" or "err";
        var brush = coloured ? Resource(kind switch { "ok" => "Ok", "warn" => "Warn", _ => "Err" }) : Resource("Muted");
        StatusText.Foreground = brush;
        Dot.Foreground = brush;
        // Inline, a grey chip is a tag, as on the game tiles, and a coloured one a status pill. On a card, the file and
        // its version after a dot of the state's colour.
        StateChip.Classes.Set("tag", Inline && !coloured);
        StateChip.Classes.Set("quiet", Inline && !coloured);
        StateChip.Classes.Set("status", Inline && coloured);
        foreach (var k in new[] { "ok", "warn", "err" }) StateChip.Classes.Set(k, Inline && k == kind);
        Dot.IsVisible = coloured || !Inline;
        // On a card a long file name is cut: the whole of it on hover
        ToolTip.SetTip(StateChip, !string.IsNullOrEmpty(tip) ? tip : Inline || text.Length == 0 ? null : text);
        Lit();
    }

    /// <summary>The version menu in the title row, the one in use on the button; hidden with fewer than two to pick from.</summary>
    public void Versions(IReadOnlyList<string> versions, string current, string tip, Action<string> picked)
    {
        Pick.IsVisible = versions.Count > 1;
        PickText.Text = current;
        ToolTip.SetTip(Pick, tip);
        AutomationProperties.SetName(Pick, tip);
        var menu = new MenuFlyout();
        Pick.Flyout = menu;
        foreach (var version in versions)
        {
            var item = new MenuItem { Header = version, ToggleType = MenuItemToggleType.Radio, IsChecked = version == current };
            item.Click += (_, _) => picked(version);
            menu.Items.Add(item);
        }
    }

    // From the application: a sheet refreshed before it is laid out has no tree to look the palette up in yet
    private static IBrush? Resource(string key) =>
        Application.Current?.TryGetResource(key, null, out var value) == true ? value as IBrush : null;

    private void Lit()
    {
        var on = Box.IsChecked == true;
        Tile.Classes.Set("on", on);
        StateChip.IsVisible = ChipText.Text is { Length: > 0 } && !(on && _kind == OffKind);
        LineText.IsVisible = Inline && _line.Length > 0;
        StatusText.IsVisible = !Inline && StatusText.Text is { Length: > 0 };
        Under.IsVisible = StateChip.IsVisible || LineText.IsVisible || StatusText.IsVisible;
        Rule.IsVisible = !Inline && Under.IsVisible;
    }

    // The card keeps its sentence in the (i), under the note
    private void Tips() => ToolTip.SetTip(Info, Inline || _line.Length == 0 ? Note : $"{Note}\n\n{_line}");

    private void Name()
    {
        var title = Title ?? "";
        var open = title.IndexOf(" (", StringComparison.Ordinal);
        var card = !Inline && open > 0 && title.EndsWith(')');
        Label.Text = card ? title[..open] : title;
        Sub.Text = card ? string.Join(", ", title[(open + 2)..^1].Split(", ").Where(p => p != "RX 9000")) : "";
        Sub.IsVisible = Sub.Text.Length > 0;
        AutomationProperties.SetName(Box, title);
    }

    private void Lay()
    {
        Grid.SetColumnSpan(Box, Inline ? 1 : 2);
        Grid.SetRow(Under, Inline ? 0 : 2);
        // Inline the chip keeps its size and the line is cut; on a card the file is cut and the state keeps its size
        Under.ColumnDefinitions = new ColumnDefinitions(Inline ? "Auto,*" : "*,Auto");
        Grid.SetColumn(Under, Inline ? 1 : 0);
        Grid.SetColumnSpan(Under, Inline ? 1 : 4);
        Under.Margin = Inline ? new Thickness(12, 0, 0, 0) : default;
        Box.VerticalAlignment = Inline ? Avalonia.Layout.VerticalAlignment.Center : Avalonia.Layout.VerticalAlignment.Top;
        if (Inline)
        {
            ChipText.ClearValue(TextBlock.FontFamilyProperty);
            ChipText.ClearValue(TextBlock.FontSizeProperty);
        }
        else
        {
            ChipText.FontFamily = Mono;
            ChipText.FontSize = 12.5;
        }
        Tile.Padding = Inline ? new Thickness(12, 8) : new Thickness(12, 10);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TitleProperty) Name();
        else if (change.Property == NoteProperty) Tips();
        else if (change.Property == InlineProperty)
        {
            Lay();
            Name();
            Tips();
            Lit();
        }
    }

    private void OnClick(object? sender, RoutedEventArgs e) => Click?.Invoke(this, e);
}
