// The sheet a game opens: what was detected about it, which of the two routes to install it with and
// what that route needs to know, and the install itself. Split by what each part does -- the routes
// (GameSheet.Routes.cs), the danielblnc runtime a person supplies (GameSheet.Runtime.cs), the install
// and uninstall (GameSheet.Actions.cs), the smaller things around them (GameSheet.Tools.cs) and what
// the sheet says about all of it (GameSheet.Verdict.cs); this part opens and closes it and reads the game.

using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using AmdNr.Core;

namespace AmdNr.App;

public partial class GameSheet : UserControl
{
    private MainWindow _shell = null!;
    private GameCard? _card;
    private readonly ObservableCollection<ReportLine> _report = [];

    /// <summary>What the width detection said about the open game, kept so the route panel can say
    /// when the chosen route disagrees with it.</summary>
    private Detected _detected = Detected.Unknown;

    public GameSheet()
    {
        InitializeComponent();
        Side.Sheet = this;
        foreach (var tile in new[] { OpenSrSection, OpenRrSection, OpenFgSection }) tile.Click += (_, _) => CountModules();
        ReportList.ItemsSource = _report;
        _report.CollectionChanged += (_, _) =>
        {
            DetailsCount.Text = _report.Count == 0 ? "" : Ui.Format("Str.DetailsCount", _report.Count);
        };
        DrawerPanel.SizeChanged += (_, e) =>
            // A short window cannot fit the cover and the choice both, and the choice is the point. Docked,
            // the banner stands for the cover.
            Side.CoverBox.IsVisible = !Docked && e.NewSize.Height >= 640;
        InfoRow.SizeChanged += (_, _) => LayInfo();
        LastSession.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty) LayInfo();
        };
    }

    private Session Session => _shell.Session;
    private Library Library => _shell.Library;

    /// <summary>The game whose sheet is open, or null.</summary>
    public GameCard? Card => _card;

    public bool IsOpen => Drawer.Classes.Contains("open");

    /// <summary>Shown as the page beside the list view's game list rather than over the grid
    /// (MainWindow.DockSheet): it stays open, and Escape and switching pages leave it be.</summary>
    public bool Docked => Drawer.Classes.Contains("docked");

    public void SetDocked(bool docked)
    {
        Drawer.Classes.Set("docked", docked);
        Side.CoverBox.IsVisible = !docked && DrawerPanel.Bounds.Height >= 640;
        if (docked && _card is { } card) _ = Library.LoadHeroAsync(card);
    }

    public void Attach(MainWindow shell)
    {
        _shell = shell;
        WireAntiCheat();
        ReFrameworkPanel.Changed += OnReFrameworkChanged;
        WrongGpuSection.Click += OnWrongGpuChanged;
        WrongGpuRrSection.Click += OnWrongGpuRrChanged;
        OpenRrSection.Click += OnOpenRrChanged;
        HostFgSection.Click += OnHostFgChanged;
        OpenSrSection.Click += OnOpenSrChanged;
        OpenFgSection.Click += OnOpenFgChanged;
        Session.BusyChanged += () =>
        {
            Lock(Session.Busy);
            if (!Session.Busy && !IsOpen) _card = null;
            if (!Session.Busy && IsOpen && _checkWaiting) _ = RefreshAsync();
        };
        Session.ManifestChanged += () =>
        {
            if (_card is { } card && !Session.Busy) Show(card);
        };
    }

    public void Open(GameCard card)
    {
        if (_card is not null && _card != card) _card.IsSelected = false;
        _card = card;
        // A fresh look at the folder each time the page opens (GameSheet.Look.cs)
        Work.Forget();
        ForgetAddonPick();
        card.IsSelected = true;
        DrawerHeader.DataContext = card;
        ShowCustom(card);
        if (Docked) _ = Library.LoadHeroAsync(card);
        if (!IsOpen)
        {
            IsVisible = true;
            // One layout pass while visible before the class lands, or the transition has no
            // starting frame and the sheet just appears.
            Dispatcher.UIThread.Post(() =>
            {
                Drawer.Classes.Set("open", true);
                // Focus goes into the sheet, so Tab walks its controls rather than the grid behind it.
                if (!Docked) CloseButton.Focus();
            }, DispatcherPriority.Render);
        }
        Show(card);
    }

    public async void Close()
    {
        if (_card is not null) _card.IsSelected = false;
        // While something runs the sheet goes on belonging to the game it runs for, closed or not:
        // the install reads that game's route and version when its download is done, and its report
        // lands here. Another game's sheet opened meanwhile swapped those under it. Let go of it when
        // the work ends; see Attach.
        if (!Session.Busy) _card = null;
        Drawer.Classes.Set("open", false);
        await Task.Delay(220);
        // Reopened while it was sliding out: leave it be.
        if (!IsOpen) IsVisible = false;
    }

    private void OnClose(object? sender, RoutedEventArgs e) => Close();

    /// <summary>A click on the dimmed grid around the sheet closes it, as it would any dialog.</summary>
    private void OnBackdropPressed(object? sender, PointerPressedEventArgs e) => Close();

    /// <summary>Everything the sheet says about a game, from what was detected to the pre-flight.
    /// Run again whenever something it depends on changes: the language, the payload list, the
    /// executable, the route.</summary>
    public void Show(GameCard card)
    {
        if (_card != card) return;
        // Opened before the background detection got to it: read here, the same way it would have
        // been, route included, so the sheet and what Install does are one answer. Again while no executable was
        // found: a game read while Steam was still downloading it kept that answer, and went in its root folder.
        if (card.Graphics?.Executable is null) Library.Apply(card, Library.Detect(card));
        var graphics = card.Graphics!;

        ApiTag.Text = graphics.All.Count == 0 ? Ui.Text("Str.UnknownApi") : graphics.Tag;
        DetectedLine.Text = graphics.Why;
        ShowExecutable(graphics, card.Entry);
        ShowInstallFolder(card, graphics);
        ShowApiHint(graphics);

        Lock(Session.Busy);
        Ui.Localize(Side.PlayLabel, graphics.Emulator is not null ? "Str.Launch" : "Str.Play");

        // The width comes from the executable the detection picked, so a folder holding a 32-bit
        // launcher beside a 64-bit game is decided by the game and not by the launcher.
        _detected = graphics.Width is { } width
            ? Detected.On(width, Path.GetFileName(graphics.Executable ?? card.Path))
            : Work.Detect(card.Path);

        ShowRoutes(card, graphics);
        ShowSession(card);
        ShowAntiCheat(card);
        LaunchBox.IsVisible = false;
        _ = RefreshAsync();
    }

    /// <summary>Which file the width and the API were read off, and the way to change it. It is shown
    /// because it is the one input everything else is derived from and the one the app can get wrong
    /// on its own: a folder with a launcher in the root and the game in Bin64 is read as the
    /// launcher, and every route offered after that is for the wrong architecture.</summary>
    private void ShowExecutable(GraphicsDetection graphics, GameEntry entry)
    {
        var chosen = entry.Executable is { Length: > 0 };
        var exe = graphics.Executable;
        var width = exe is null ? null : Engine.MachineOfFile(exe) switch
        {
            Engine.MachineX86 => "32-bit",
            Engine.MachineX64 => "64-bit",
            _ => null,
        };
        var apis = graphics.All.Count == 0 ? Ui.Text("Str.UnknownApi") : string.Join(" · ", graphics.All.Select(GraphicsDetection.Short));

        ExeLine.Text = exe is null
            ? Ui.Text("Str.ExeNone")
            : string.Join("  ·  ", new[] { Path.GetFileName(exe), width, apis }.OfType<string>());
        DetectedHow.Text = Ui.Text(graphics.Source is null ? "Str.DetectedFromFiles" : "Str.DetectedFromWiki");
        ExeButton.Content = Ui.Text(chosen ? "Str.ExeUseDetected" : "Str.ExeChoose");

        // The long explanation only where it is news: nothing was found, or the person chose the file.
        ExeNote.Text = exe is null ? Ui.Text("Str.ExeNote") : chosen ? Ui.Text("Str.ExeNoteChosen") : "";
    }

    /// <summary>The folder an install writes into, and FiveM's two. When an emulator's goes outside the
    /// folder the card was added with -- a launcher's build under %APPDATA% -- that is said in a callout,
    /// with how to pick another build, because installing beside the wrong one does nothing.</summary>
    private void ShowInstallFolder(GameCard card, GraphicsDetection graphics)
    {
        var target = TargetFor(card);
        string[] folders = card.Entry.Preset == Preset.FiveM && Work.FiveMApp(card.Path) is { } app
            ? [Path.Combine(app, "plugins"), Path.Combine(app, "data", "cache", "subprocess")]
            : [Directory.Exists(target) ? target : Path.GetDirectoryName(target) ?? card.Path];
        InstallsInto.Text = Ui.Format("Str.InstallsInto", string.Join(Environment.NewLine, folders));

        var outside = graphics.Emulator is not null && card.Entry.Preset != Preset.FiveM && graphics.Executable is { } exe
                      && !Engine.IsInside(Engine.WeaklyCanonical(card.Path), Engine.WeaklyCanonical(exe));
        ElsewhereBox.IsVisible = outside;
        Elsewhere.Text = outside ? Ui.Format("Str.InstallsElsewhere", Path.GetFileName(graphics.Executable!)) : "";
        EarlierBox.IsVisible = false; // the pre-flight that follows says it again for this game and this executable
    }

    /// <summary>This game's folder and every other game's, for an install left in another folder of this one
    /// (Work.InstalledElsewhere). Read here, on the thread the list changes on. None for a game added by hand: its
    /// folder can hold several games, and an install of another one would read as this game's.</summary>
    private GameTree? TreeFor(GameCard card) =>
        card.Entry.Platform == GamePlatform.Manual ? null : new(card.Path, Library.FoldersBut(card));

    /// <summary>The folders the pre-flight found an earlier install in: a line each in the report, and the callout
    /// under the detection, which also brings Uninstall up for a game with nothing where it installs now.</summary>
    private void ShowEarlier(GameCard card, IReadOnlyList<string> folders, Report report)
    {
        foreach (var folder in folders) report.Warn(Work.EarlierInstall(folder));
        EarlierBox.IsVisible = folders.Count > 0;
        Earlier.Text = folders.Count == 0 ? "" : Ui.Format("Str.EarlierInstall", string.Join(", ",
            folders.Select(f => Engine.SamePath(f, card.Path) ? f : Path.GetRelativePath(card.Path, f))));
    }

    private void ShowApiHint(GraphicsDetection graphics)
    {
        var everywhere = _card is { } card && OptiEverywhere(card);
        var bridges = _card is { } bridged && OptiBridges(bridged);
        var wide = _card is { } widened && OptiX86Wide(widened);
        var recommended = graphics.RecommendedFor(everywhere, bridges, wide);
        ApiHint.Text = graphics.PresetFor(everywhere, bridges, wide) is null && graphics.All.Count > 0 ? Ui.Text("Str.NoRoute")
            : graphics.NeedsRendererSwitchFor(everywhere, bridges, wide)
                ? Ui.Format("Str.SwitchRenderer",
                      GraphicsDetection.Short(recommended),
                      string.Join(", ", graphics.All.Select(GraphicsDetection.Short)))
                  + (graphics.Executable?.EndsWith("-Shipping.exe", StringComparison.OrdinalIgnoreCase) == true
                      ? " " + Ui.Format("Str.SwitchRendererUnreal", GraphicsDetection.Short(recommended).ToLowerInvariant())
                      : "")
                : "";
        // An emulator's renderer is a setting inside it, and that sentence is the whole difference
        // between working and not, so it replaces the generic "switch the renderer" hint.
        if (graphics.Emulator is { } emulator)
            ApiHint.Text = $"{Ui.Text("Str.EmulatorSetting")}: " + Ui.Translated($"Str.Emulator.{emulator.Id}", emulator.Setting);
        ApiHintBox.IsVisible = ApiHint.Text.Length > 0;
    }

    /// <summary>While something runs, nothing that would change what it is doing can be touched: the
    /// route, the name, the version, the executable, and the row itself.
    ///
    /// Nothing here depends on which game is open. It did -- "and a game is open" -- and Busy going
    /// off while the sheet was closed, a Download all on the next page, left Install disabled on
    /// every sheet opened after it. The handlers check for a game themselves.</summary>
    private void Lock(bool busy)
    {
        Options.IsEnabled = !busy;
        Side.RemoveButton.IsEnabled = !busy;
        Side.TransferButton.IsEnabled = !busy;
        // Steam can always start it; anything else needs an executable we actually found.
        Side.PlayButton.IsEnabled = !busy && _card is { } card
                               && ((card.Entry.Platform == GamePlatform.Steam && card.Entry.AppId is { Length: > 0 })
                                   || (card.Graphics?.Executable is { } exe && File.Exists(exe)));
        ReportButton.IsEnabled = !busy;
        InstallButton.IsEnabled = !busy && !(_card is { } open && (RouteUndecided(open) || !Work.Remembers(TargetFor(open))));
        UninstallButton.IsEnabled = !busy;
        if (!busy) Progress.IsVisible = false;
    }
}
