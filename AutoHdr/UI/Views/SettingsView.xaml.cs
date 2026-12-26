using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Threading;
using AutoHdr.Core;

namespace AutoHdr.UI.Views;

public partial class SettingsView : UserControl
{
    readonly App app;
    readonly DispatcherTimer copiedTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    bool loadingSettings;
    bool changingAutostart;
    bool rechecking;

    public SettingsView(App app)
    {
        this.app = app;
        InitializeComponent();
        AutostartHint.Text = AutostartText;

        // The Program Files copy keeps its path across rebuilds and exists while autostart is or was on
        var launcher = File.Exists(AppPaths.InstalledExe) ? AppPaths.InstalledExe : AppPaths.ExePath;
        LaunchCommandBox.Text = $"\"{launcher}\" --launch %command%";
        DataDirText.Text = AppPaths.DataDir;
        VersionText.Text = $"HDR Keeper {typeof(SettingsView).Assembly.GetName().Version?.ToString(3)}";
        copiedTimer.Tick += (_, _) =>
        {
            copiedTimer.Stop();
            CopyButton.Content = Loc.T("Скопировать", "Copy");
        };
        LoadSettings();
    }

    static string AutostartText => Loc.T("HDR Keeper запускается через планировщик заданий с правами администратора, без окна UAC",
        "HDR Keeper starts through Task Scheduler with administrator rights, without a UAC prompt");

    public void LoadSettings()
    {
        loadingSettings = true;
        try
        {
            var s = app.Settings;
            AutoSwitchCheck.IsChecked = !s.Paused;
            RestoreCheck.IsChecked = s.RestoreAfterExit;
            ExitDelayCheck.IsChecked = s.ExitDelay;
            ExitDelayBox.Text = s.ExitDelaySec.ToString();
            NotifyCheck.IsChecked = s.Notifications;
            OnlineCheck.IsChecked = s.OnlineHdrInfo;
            UpdatesCheck.IsChecked = s.CheckUpdates;
            LanguageBox.SelectedIndex = s.Language switch { "ru" => 1, "en" => 2, _ => 0 };

            ElevateRow.Visibility = Elevation.IsElevated ? Visibility.Collapsed : Visibility.Visible;
        }
        finally
        {
            loadingSettings = false;
        }
        _ = LoadAutostartAsync();
    }

    async Task LoadAutostartAsync()
    {
        bool installed = await Task.Run(TaskInstaller.IsInstalled);
        if (!changingAutostart) ShowAutostart(installed);
    }

    void ShowAutostart(bool installed)
    {
        loadingSettings = true;
        AutostartCheck.IsChecked = installed;
        loadingSettings = false;
    }

    // Checked/Unchecked and not Click: a screen reader toggles without a click
    async void Autostart_Changed(object sender, RoutedEventArgs e)
    {
        if (loadingSettings) return;
        bool want = AutostartCheck.IsChecked == true;
        if (changingAutostart)
        {
            ShowAutostart(!want); // ignore the click, keep the value being applied
            return;
        }
        changingAutostart = true;
        AutomationProperties.SetItemStatus(AutostartCheck, "loading");
        AutostartHint.Text = AutostartText;
        try
        {
            bool ok = await Task.Run(() => TaskInstaller.SetInstalled(want));
            bool installed = await Task.Run(TaskInstaller.IsInstalled);
            ShowAutostart(installed);
            if (!ok && installed != want)
            {
                AutostartHint.Text = Loc.T("Не получилось изменить автозапуск: нужны права администратора", "Could not change autostart: administrator rights are needed");
                Announce(AutostartHint);
            }
        }
        finally
        {
            changingAutostart = false;
            AutomationProperties.SetItemStatus(AutostartCheck, "");
        }
    }

    static void Announce(UIElement element) =>
        UIElementAutomationPeer.CreatePeerForElement(element)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);

    void AutoSwitch_Changed(object sender, RoutedEventArgs e)
    {
        if (loadingSettings) return;
        app.SetPaused(AutoSwitchCheck.IsChecked != true);
    }

    void Restore_Changed(object sender, RoutedEventArgs e)
    {
        if (loadingSettings) return;
        app.Settings.RestoreAfterExit = RestoreCheck.IsChecked == true;
        app.Settings.Save();
    }

    void Notify_Changed(object sender, RoutedEventArgs e)
    {
        if (loadingSettings) return;
        app.Settings.Notifications = NotifyCheck.IsChecked == true;
        app.Settings.Save();
    }

    void Online_Changed(object sender, RoutedEventArgs e)
    {
        if (loadingSettings) return;
        app.Settings.OnlineHdrInfo = OnlineCheck.IsChecked == true;
        app.Settings.Save();
    }

    void Updates_Changed(object sender, RoutedEventArgs e)
    {
        if (loadingSettings) return;
        app.Settings.CheckUpdates = UpdatesCheck.IsChecked == true;
        app.Settings.SkippedVersion = null; // turning the check back on reminds about a declined release too
        app.Settings.Save();
    }

    void Language_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (loadingSettings) return;
        string? language = LanguageBox.SelectedIndex switch { 1 => "ru", 2 => "en", _ => null };
        // The window is recreated in the new language: do not close it in the middle of its own handler
        Dispatcher.BeginInvoke(() => app.SetLanguage(language));
    }

    void ExitDelay_Changed(object sender, RoutedEventArgs e)
    {
        if (loadingSettings) return;
        app.Settings.ExitDelay = ExitDelayCheck.IsChecked == true;
        app.Settings.Save();
    }

    // Save on every keystroke: LostFocus does not fire if the window is closed right from the field
    void ExitDelaySec_Changed(object sender, TextChangedEventArgs e)
    {
        if (loadingSettings || !int.TryParse(ExitDelayBox.Text.Trim(), out var seconds)) return;
        app.Settings.ExitDelaySec = Math.Clamp(seconds, 0, 600);
        app.Settings.Save();
    }

    void ExitDelaySec_LostFocus(object sender, RoutedEventArgs e) => ExitDelayBox.Text = app.Settings.ExitDelaySec.ToString();

    void Elevate_Click(object sender, RoutedEventArgs e) => app.RestartElevated();

    async void Recheck_Click(object sender, RoutedEventArgs e)
    {
        if (rechecking) return;
        rechecking = true;
        AutomationProperties.SetItemStatus(RecheckButton, "loading");
        try { await app.RefreshHdrInfoAsync(force: true); }
        finally
        {
            rechecking = false;
            AutomationProperties.SetItemStatus(RecheckButton, "");
        }
    }

    void CopyLaunch_Click(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(LaunchCommandBox.Text); }
        catch (Exception ex)
        {
            Log.Error(Loc.T("Не удалось скопировать в буфер обмена", "Could not copy to the clipboard"), ex);
            return;
        }
        CopyButton.Content = Loc.T("Скопировано", "Copied");
        Announce(CopyButton);
        copiedTimer.Stop();
        copiedTimer.Start();
    }

    void OpenDataDir_Click(object sender, RoutedEventArgs e) => MainWindow.OpenUnelevated(AppPaths.DataDir);
}
