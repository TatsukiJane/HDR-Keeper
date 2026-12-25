using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using AutoHdr.Core;

namespace AutoHdr.UI.Views;

public partial class MonitorsView : UserControl
{
    // Static: a language change recreates the view while a setup may still be running
    static bool settingUpMode;

    readonly App app;
    readonly ObservableCollection<MonitorRow> rows = [];

    public MonitorsView(App app)
    {
        this.app = app;
        InitializeComponent();
        Grid.ItemsSource = rows;
    }

    public void UpdateDisplays(IReadOnlyList<DisplayInfo> displays)
    {
        var records = app.Monitors.All;
        var stale = rows.Where(r => records.All(m => m.Key != r.Key)).ToList();
        if (stale.Count > 0 || records.Any(m => rows.All(r => r.Key != m.Key)))
            Motion.Rows(Grid, Ghosts, () => UpdateRows(records, displays, stale), leaving: stale);
        else UpdateRows(records, displays, stale);
    }

    void UpdateRows(IReadOnlyList<MonitorRecord> records, IReadOnlyList<DisplayInfo> displays, List<MonitorRow> stale)
    {
        foreach (var row in stale) rows.Remove(row);

        foreach (var record in records)
        {
            var row = rows.FirstOrDefault(r => r.Key == record.Key);
            if (row == null)
            {
                row = new MonitorRow(record.Key, (key, on) => app.Monitors.SetAuto(key, on));
                rows.Add(row);
            }
            var display = displays.FirstOrDefault(d => d.Key == record.Key);
            row.Name = record.Name;
            // For a virtual display the connection type already says “Virtual”: show it once
            var connection = record.IsVirtual ? Loc.T("Виртуальный дисплей", "Virtual display") : record.Connection;
            var kind = !record.IsVirtual && MonitorRegistry.LooksLikeTv(record.Name) ? Loc.T("телевизор", "TV") : null;
            row.Details = string.Join(" · ", new[] { connection, record.EdidId, kind }.Where(s => !string.IsNullOrEmpty(s)));
            row.Preset = record.GamePreset is int p ? Loc.T($"режим для игр: {MonitorPreset.Name(record.GamePresetCode ?? 0xE0)} = {p}", $"game mode: {MonitorPreset.Name(record.GamePresetCode ?? 0xE0)} = {p}") : null;
            row.Connected = display != null;
            row.HdrSupported = display?.HdrSupported ?? record.HdrSupported;
            row.HdrOn = display?.HdrOn ?? false;
            row.IsVirtual = record.IsVirtual;
            row.SetAutoSilently(record.AutoHdr);
            row.RaiseAll();
        }
    }

    // DataGrid's own Tab handling walks cells, which are not focusable here: move between the controls instead
    void Grid_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Tab || Keyboard.FocusedElement is not UIElement focused) return;
        var direction = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? FocusNavigationDirection.Previous : FocusNavigationDirection.Next;
        e.Handled = focused.MoveFocus(new TraversalRequest(direction));
    }

    async void Toggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: MonitorRow row } button || AutomationProperties.GetItemStatus(button) == "loading") return;
        AutomationProperties.SetItemStatus(button, "loading");
        try { await app.ToggleHdrAsync(row.Key); }
        finally { AutomationProperties.SetItemStatus(button, ""); }
    }

    /// <summary>
    /// Game mode setup: the user switches the monitor to the everyday mode, the game mode and the everyday mode again,
    /// the app reads all settings at each step, then finds the code that switches the whole mode (MonitorPreset.FindModeCode).
    /// </summary>
    async void SetupMode_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not MonitorRow row) return;
        var setupTitle = Loc.T("Настройка режима для игр", "Game mode setup");
        if (settingUpMode)
        {
            StarDialog.Info(this, setupTitle, Loc.T("Настройка режима для игр уже идёт", "The game mode setup is already running"));
            return;
        }
        if (row.HdrOn)
        {
            StarDialog.Info(this, setupTitle, Loc.T("Выключите HDR на этом мониторе на время настройки: в HDR монитор подменяет яркость и цвета режима",
                "Turn HDR off on this display for the setup: in HDR the monitor overrides the mode brightness and colors"));
            return;
        }

        settingUpMode = true;
        try
        {
            var everyday = await ReadStepAsync(row, Loc.T("Шаг 1 из 3. Включите кнопками монитора обычный режим, в котором вы работаете, и закройте меню монитора",
                "Step 1 of 3. Use the monitor buttons to select your everyday mode, then close the monitor menu"), null);
            if (everyday == null) return;
            var game = await ReadStepAsync(row, Loc.T("Шаг 2 из 3. Включите режим изображения для игр, например с local dimming, и закройте меню монитора. Если режим меняет разрешение или частоту, дождитесь, пока вернётся картинка",
                "Step 2 of 3. Select the game picture mode, for example with local dimming, then close the monitor menu. If the mode changes the resolution or refresh rate, wait until the picture is back"), everyday.Keys);
            if (game == null) return;
            var again = await ReadStepAsync(row, Loc.T("Шаг 3 из 3. Снова включите обычный режим и закройте меню монитора",
                "Step 3 of 3. Select the everyday mode again, then close the monitor menu"), everyday.Keys);
            if (again == null) return;

            row.Activity = Loc.T("Проверяю команды, картинка может мигнуть или погаснуть на несколько секунд…", "Checking commands, the picture may flicker or go dark for a few seconds…");
            var result = await Task.Run(() => MonitorPreset.FindModeCode(row.Key, everyday, game, again));
            row.Activity = null;

            var failed = Loc.T("Режим для игр не настроен", "Game mode not set up");
            switch (result.Outcome)
            {
                case LearnOutcome.Found:
                    app.Monitors.SetGamePreset(row.Key, result.Code, result.Value);
                    StarDialog.Info(this, Loc.T("Настройка завершена", "Setup complete"), Loc.T($"Режим для игр сохранён: код {MonitorPreset.Name(result.Code)}, значение {result.Value}. Монитор вернулся в обычный режим. Включите «Режим монитора для игр» в меню «⋯» нужных игр в разделе «Игры»",
                        $"Game mode saved: code {MonitorPreset.Name(result.Code)}, value {result.Value}. The monitor is back in the everyday mode. Turn on “Monitor mode for games” in the “⋯” menu of the games you want in the Games section"));
                    break;
                case LearnOutcome.NoChange:
                    StarDialog.Info(this, failed, Loc.T("Между шагами настройки монитора не изменились. Возможно, режим не переключили или монитор не сообщает его по DDC/CI. Режим для игр не сохранён",
                        "The monitor settings did not change between the steps. Maybe the mode was not switched, or the monitor does not report it over DDC/CI. No game mode saved"));
                    break;
                case LearnOutcome.NotFound:
                    StarDialog.Info(this, failed, Loc.T("Ни одна команда не переключила режим целиком, поэтому режим для игр не сохранён. Похоже, этот режим монитор с компьютера не переключает. Какие настройки изменились, записано в разделе «Журнал»",
                        "No command switched the whole mode, so no game mode was saved. The monitor does not seem to switch this mode from the computer. The settings that changed are listed in the Log section"));
                    break;
                case LearnOutcome.NotRestored:
                    StarDialog.Info(this, failed, Loc.T("Монитор не вернулся в обычный режим: переключите его кнопками. Режим для игр не сохранён",
                        "The monitor did not return to the everyday mode: switch it with its buttons. No game mode saved"));
                    break;
            }
        }
        finally
        {
            settingUpMode = false;
            row.Activity = null;
        }
    }

    /// <summary>Shows the step, then reads the monitor settings. Null if the user cancelled or the monitor did not answer.</summary>
    async Task<Dictionary<int, int>?> ReadStepAsync(MonitorRow row, string step, IReadOnlyCollection<int>? codes)
    {
        if (!StarDialog.Ask(this, Loc.T("Настройка режима для игр", "Game mode setup"), step, Loc.T("Готово", "Done"))) return null;

        row.Activity = codes == null ? Loc.T("Читаю настройки монитора, около минуты…", "Reading the monitor settings, about a minute…")
            : Loc.T("Читаю настройки монитора, около 30 с…", "Reading the monitor settings, about 30 s…");
        var codeList = codes?.ToList();
        var snapshot = await Task.Run(() => MonitorPreset.Snapshot(row.Key, codeList));
        row.Activity = null;
        if (snapshot.Count > 0) return snapshot;

        Log.Warn(Loc.T($"«{row.Name}» не ответил по DDC/CI: режим для игр не настроен", $"“{row.Name}” did not answer over DDC/CI: no game mode set up"));
        StarDialog.Info(this, Loc.T("Монитор не отвечает", "The monitor does not answer"), Loc.T("Монитор не ответил по DDC/CI. Включите DDC/CI в меню монитора и закройте другие программы управления монитором",
            "The monitor did not answer over DDC/CI. Turn DDC/CI on in the monitor menu and close other monitor control apps"));
        return null;
    }

    void Forget_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not MonitorRow row) return;
        app.Monitors.Forget(row.Key);
        Grid.Focus(); // the focused button is gone with its row
    }
}
