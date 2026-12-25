using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using AutoHdr.Core;
using AutoHdr.UI.Views;

namespace AutoHdr.UI;

/// <summary>The window shell: title bar, sections and the HDR status. Every section is a separate view in UI/Views.</summary>
public partial class MainWindow : Window
{
    readonly App app;
    readonly GamesView games;
    readonly MonitorsView monitors;
    readonly SettingsView settings;
    readonly LogView log;
    readonly UserControl[] views;
    bool closingForExit;

    public MainWindow(App app)
    {
        this.app = app;
        InitializeComponent();
        DataContext = app.Status;

        CommandBindings.Add(new(SystemCommands.MinimizeWindowCommand, (_, _) => SystemCommands.MinimizeWindow(this)));
        CommandBindings.Add(new(SystemCommands.MaximizeWindowCommand, (_, _) => SystemCommands.MaximizeWindow(this)));
        CommandBindings.Add(new(SystemCommands.RestoreWindowCommand, (_, _) => SystemCommands.RestoreWindow(this)));
        CommandBindings.Add(new(SystemCommands.CloseWindowCommand, (_, _) => SystemCommands.CloseWindow(this)));
        SourceInitialized += (_, _) =>
        {
            Theme.ApplyFrame(this);
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(TitleBarHook);
        };
        PreviewMouseDown += (_, _) => LeaveField();

        games = new GamesView(app);
        monitors = new MonitorsView(app);
        settings = new SettingsView(app);
        log = new LogView();
        views = [games, monitors, settings, log];
        SelectedSection = 0;

        app.Monitors.Changed += OnMonitorsChanged;
        RefreshMonitors();
        UpdateStatus(false, app.Settings.Paused, []);
    }

    /// <summary>Games, displays, settings, log: 0 to 3.</summary>
    public int SelectedSection
    {
        get => Sections.SelectedIndex;
        set => Sections.SelectedIndex = value;
    }

    public int SectionCount => views.Length;

    void Section_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (SelectedSection < 0) return;
        Host.Content = views[SelectedSection];
        Motion.Appear(Host);
    }

    /// <summary>A click outside a text field takes the focus from it. The clicked control still gets the focus after that.</summary>
    void LeaveField()
    {
        if (Keyboard.FocusedElement is TextBoxBase { IsMouseOver: false }) Root.Focus();
    }

    // Windows handles clicks on the title bar itself, WPF does not see them
    nint TitleBarHook(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == 0xA1 /* WM_NCLBUTTONDOWN */ && Keyboard.FocusedElement is TextBoxBase) Root.Focus();
        return 0;
    }

    /// <summary>The empty sides of a wide window scroll the section too.</summary>
    void Panel_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || Host.IsMouseOver || FindScroller(Host) is not { } scroller) return;
        e.Handled = true;
        scroller.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
    }

    static ScrollViewer? FindScroller(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as ScrollViewer ?? FindScroller(child)) is { } found) return found;
        }
        return null;
    }

    public void RefreshGamesView() => games.RefreshGamesView();

    public void LoadSettings() => settings.LoadSettings();

    public void RefreshMonitors() => UpdateDisplays(HdrControl.GetDisplays());

    public void UpdateDisplays(IReadOnlyList<DisplayInfo> displays)
    {
        monitors.UpdateDisplays(displays);
        // The game mode options do nothing until a game mode is set up: do not offer them before that
        games.MonitorModeAvailable = app.Monitors.All.Any(m => m.GamePreset != null);
    }

    public void UpdateStatus(bool? hdrOn, bool paused, IReadOnlyList<string> runningGames)
    {
        bool on = hdrOn == true;
        var title = hdrOn switch
        {
            true => Loc.T("HDR включён", "HDR on"),
            false => Loc.T("HDR выключен", "HDR off"),
            _ => Loc.T("Нет мониторов с HDR", "No HDR displays"),
        };
        var text = hdrOn == null ? Loc.T("Подключите монитор с поддержкой HDR", "Connect a display that supports HDR")
            : paused ? Loc.T("Автопереключение на паузе", "Automatic switching is paused")
            : runningGames.Count > 0 ? Loc.T($"Запущена игра: {string.Join(", ", runningGames)}", $"Running: {string.Join(", ", runningGames)}")
            : on ? Loc.T("Игры с авто\u2011HDR не запущены", "No games with auto HDR are running")
            : Loc.T("Включится, когда запустите игру с авто\u2011HDR", "Turns on when you start a game with auto HDR");
        if (StatusTitle.Text == title && StatusText.Text == text) return; // called every 3 seconds

        bool announce = StatusTitle.Text != "" && StatusTitle.Text != title;
        Motion.SetShown(StatusGlow, on);
        Motion.Replace(StatusBody, StatusGhosts, () =>
        {
            StatusTitle.Text = title;
            StatusText.Text = text;
            StatusMascot.SetResourceReference(Image.SourceProperty, on ? "Mascot.Awake" : "Mascot.Asleep");
            StatusMascot.Opacity = on ? 1 : 0.7;
            StatusTitle.SetResourceReference(TextBlock.ForegroundProperty, on ? "Star.TextOnActionSecondary" : "Star.TextHeading");
            StatusText.SetResourceReference(TextBlock.ForegroundProperty, on ? "Star.TextOnActionSecondary" : "Star.TextCaption");
        });
        if (announce) UIElementAutomationPeer.CreatePeerForElement(StatusTitle)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    /// <summary>
    /// Open a folder, file or URL as a regular user:
    /// through explorer.exe, so the browser does not inherit administrator rights.
    /// Full path: for a short name Windows first looks for the program in the app folder.
    /// </summary>
    internal static void OpenUnelevated(string target)
    {
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        try { Process.Start(new ProcessStartInfo(explorer, $"\"{target}\"") { UseShellExecute = false }); }
        catch (Exception ex) { Log.Error(Loc.T($"Не удалось открыть {target}", $"Could not open {target}"), ex); }
    }

    internal static void OpenLogFile()
    {
        if (File.Exists(AppPaths.LogFile)) OpenUnelevated(AppPaths.LogFile);
    }

    void OnMonitorsChanged() => Dispatcher.BeginInvoke(RefreshMonitors);

    // The window is recreated when the language changes: a closed one must not hold on to app events
    protected override void OnClosed(EventArgs e)
    {
        app.Monitors.Changed -= OnMonitorsChanged;
        games.Detach();
        log.Detach();
        base.OnClosed(e);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!closingForExit)
        {
            e.Cancel = true;
            Hide();
            app.OnWindowHidden();
        }
        base.OnClosing(e);
    }

    public void CloseForExit()
    {
        closingForExit = true;
        Close();
    }
}
