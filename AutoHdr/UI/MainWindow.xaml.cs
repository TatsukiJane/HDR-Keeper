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
    const double OpenWidth = 1280;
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
        PreviewMouseDown += (_, e) => LeaveHighlight(e.OriginalSource);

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

    /// <summary>The window opens wide enough for the content to be centred, no matter how narrow it was made before. Its centre stays in place.</summary>
    public void RestoreWidth()
    {
        var handle = new WindowInteropHelper(this).Handle;
        if (handle == 0)
        {
            // Manual: the window is recreated in its old bounds after a language change
            if (WindowStartupLocation != WindowStartupLocation.Manual) Width = Math.Min(OpenWidth, SystemParameters.WorkArea.Width);
            return;
        }
        if (WindowState != WindowState.Normal || Width >= OpenWidth) return;
        var screen = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX, left = screen.Left / scale, room = screen.Width / scale;
        double width = Math.Min(OpenWidth, room);
        Left = Math.Clamp(Left - (width - Width) / 2, left, left + room - width);
        Width = width;
    }

    void Section_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (SelectedSection < 0) // Ctrl+click takes the selection off, but some section is always open
        {
            SelectedSection = Array.IndexOf(views, Host.Content);
            return;
        }
        int old = Array.IndexOf(views, Host.Content);
        if (old == SelectedSection) return;
        Motion.Section(Host, SectionGhosts, () => Host.Content = views[SelectedSection], down: SelectedSection > old);
    }

    /// <summary>A click takes the focus and the row highlight away from everything else. The clicked control still gets the focus after that.</summary>
    void LeaveHighlight(object source)
    {
        games.ClearSelection(source);
        if (Keyboard.FocusedElement is UIElement { IsMouseOver: false } focused && focused != Root) Root.Focus();
    }

    // Windows handles clicks on the title bar itself, WPF does not see them
    nint TitleBarHook(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == 0xA1 /* WM_NCLBUTTONDOWN */) LeaveHighlight(Root);
        return 0;
    }

    /// <summary>The empty sides of a wide window scroll the section too.</summary>
    void Panel_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        // OriginalSource: the event sent below comes back here if the list is at its end. Without the check it went round until the stack ran out
        if (e.Handled || Host.IsMouseOver || e.OriginalSource is ScrollViewer || FindScroller(Host) is not { } scroller) return;
        e.Handled = true;
        scroller.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
    }

    static ScrollViewer? FindScroller(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child is ScrollViewer { ScrollableHeight: > 0 } scroller ? scroller : FindScroller(child)) is { } found) return found; // not the search box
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
        Motion.Wake(StatusMascot, on);
        Motion.Replace(StatusBody, StatusGhosts, () =>
        {
            StatusTitle.Text = title;
            StatusText.Text = text;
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
