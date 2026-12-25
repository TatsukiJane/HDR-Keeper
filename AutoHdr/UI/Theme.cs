using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using AutoHdr.Core;
using Microsoft.Win32;

namespace AutoHdr.UI;

/// <summary>Star colors follow the Windows app theme: the first merged dictionary is replaced, styles read colors through DynamicResource.</summary>
public static class Theme
{
    public static bool IsDark { get; private set; }

    public static void FollowSystem()
    {
        Apply(SystemIsDark());
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category == UserPreferenceCategory.General) Application.Current?.Dispatcher.BeginInvoke(() => Apply(SystemIsDark()));
        };
    }

    public static void Apply(bool dark)
    {
        if (dark != IsDark)
        {
            IsDark = dark;
            Application.Current.Resources.MergedDictionaries[0] =
                new ResourceDictionary { Source = new Uri($"pack://application:,,,/Star/Star.{(dark ? "Dark" : "Light")}.xaml") };
        }
        foreach (Window window in Application.Current.Windows) ApplyFrame(window);
    }

    /// <summary>The window border is drawn by Windows: without the attribute it stays light in the dark theme.</summary>
    public static void ApplyFrame(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        int dark = IsDark ? 1 : 0;
        if (handle != 0) _ = DwmSetWindowAttribute(handle, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, sizeof(int));
    }

    /// <summary>Labels built into Star styles are Russian: set them in the UI language.</summary>
    public static void ApplyTexts()
    {
        var r = Application.Current.Resources;
        r["Star.TitleBar.MinimizeText"] = Loc.T("Свернуть", "Minimize");
        r["Star.TitleBar.MaximizeText"] = Loc.T("Развернуть", "Maximize");
        r["Star.TitleBar.RestoreText"] = Loc.T("Свернуть в окно", "Restore");
        r["Star.TitleBar.CloseText"] = r["Star.Dialog.CloseText"] = Loc.T("Закрыть", "Close");
        r["Star.Input.ClearText"] = Loc.T("Очистить", "Clear");
        r["Star.Toast.CloseText"] = Loc.T("Закрыть уведомление", "Close notification");
    }

    static bool SystemIsDark()
    {
        try { return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0; }
        catch { return false; }
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
