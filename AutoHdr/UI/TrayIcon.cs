using System.Drawing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using AutoHdr.Core;
using Forms = System.Windows.Forms;

namespace AutoHdr.UI;

/// <summary>Tray icon: shows the SDR/HDR mode and opens the window on click.</summary>
public sealed class TrayIcon : IDisposable
{
    readonly Forms.NotifyIcon icon;
    readonly ContextMenu menu = new();
    readonly MenuItem openItem = new(), toggleItem = new(), pauseItem = new(), exitItem = new();
    readonly Icon hdrIcon, sdrIcon, pausedIcon;

    public TrayIcon(App app)
    {
        int size = Math.Max(16, Forms.SystemInformation.SmallIconSize.Width);
        hdrIcon = IconFactory.FromMascot(awake: true, "HDR", size);
        sdrIcon = IconFactory.FromMascot(awake: false, "SDR", size);
        pausedIcon = IconFactory.FromMascot(awake: false, "II", size);

        openItem.Click += (_, _) => app.ShowMainWindow();
        toggleItem.Click += async (_, _) => await app.ToggleHdrAsync();
        pauseItem.Click += (_, _) => app.SetPaused(!app.Settings.Paused);
        exitItem.Click += (_, _) => app.ExitApp();
        ApplyTexts();

        menu.SetResourceReference(FrameworkElement.StyleProperty, "Star.Menu");
        pauseItem.SetResourceReference(FrameworkElement.StyleProperty, "Star.Menu.Item.Switch");
        foreach (var item in new Control[] { openItem, new Separator(), toggleItem, pauseItem, new Separator(), exitItem }) menu.Items.Add(item);
        menu.Placement = PlacementMode.MousePoint;
        // Only the active window gets the keys and learns about a click in another program
        menu.Opened += (_, _) =>
        {
            if (PresentationSource.FromVisual(menu) is not HwndSource source) return;
            Native.SetForegroundWindow(source.Handle);
            menu.Focus(); // the arrows work only from the menu itself
        };

        icon = new Forms.NotifyIcon
        {
            Icon = sdrIcon,
            Text = "HDR Keeper",
            Visible = true,
        };
        icon.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) app.ShowMainWindow();
            else if (e.Button == Forms.MouseButtons.Right) menu.IsOpen = true;
        };
        icon.BalloonTipClicked += (_, _) => app.ShowMainWindow();
    }

    /// <summary>Menu labels in the current language. <see cref="Update"/> then sets the HDR toggle and the icon tooltip.</summary>
    public void ApplyTexts()
    {
        openItem.Header = Loc.T("Открыть HDR Keeper", "Open HDR Keeper");
        toggleItem.Header = Loc.T("Включить HDR", "Turn HDR on");
        pauseItem.Header = Loc.T("Пауза автопереключения", "Pause auto switching");
        exitItem.Header = Loc.T("Выйти", "Exit");
    }

    public void Update(bool? hdrOn, bool paused, IReadOnlyList<string> runningGames)
    {
        icon.Icon = paused ? pausedIcon : hdrOn == true ? hdrIcon : sdrIcon;

        var text = hdrOn switch
        {
            true => Loc.T("HDR Keeper: HDR включён", "HDR Keeper: HDR on"),
            false => Loc.T("HDR Keeper: HDR выключен", "HDR Keeper: HDR off"),
            _ => Loc.T("HDR Keeper: нет мониторов с HDR", "HDR Keeper: no HDR displays"),
        };
        if (paused) text += Loc.T(", автопереключение на паузе", ", auto switching paused");
        else if (runningGames.Count > 0) text += $"\n{Loc.T("Игра", "Game")}: {string.Join(", ", runningGames)}";
        icon.Text = text.Length > 127 ? text[..126] + "…" : text;

        toggleItem.Header = hdrOn == true ? Loc.T("Выключить HDR", "Turn HDR off") : Loc.T("Включить HDR", "Turn HDR on");
        toggleItem.IsEnabled = hdrOn != null;
        toggleItem.Tag = hdrOn == null ? Loc.T("Нет мониторов с HDR", "No HDR displays") : null;
        pauseItem.IsChecked = paused;
    }

    public void ShowBalloon(string title, string text) => icon.ShowBalloonTip(3000, title, text, Forms.ToolTipIcon.None);

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
        hdrIcon.Dispose();
        sdrIcon.Dispose();
        pausedIcon.Dispose();
    }
}

public static class IconFactory
{
    public static Icon FromMascot(bool awake, string text, int size)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(Mascot.Icon(awake, text, size)));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        using var bitmap = new Bitmap(stream);
        var handle = bitmap.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(handle);
            return (Icon)temp.Clone();
        }
        finally
        {
            Native.DestroyIcon(handle);
        }
    }

    /// <summary>The program icon, Assets/app.ico: PNG frames from 16 to 256 px.</summary>
    public static void SaveAppIcon(string path)
    {
        int[] sizes = [16, 20, 24, 32, 48, 64, 128, 256];
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        var frames = new List<byte[]>();
        foreach (int size in sizes)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(Mascot.Icon(awake: true, "HDR", size)));
            using var stream = new MemoryStream();
            encoder.Save(stream);
            frames.Add(stream.ToArray());
            writer.Write((byte)size); // 256 is written as 0
            writer.Write((byte)size);
            writer.Write((ushort)0);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(frames[^1].Length);
            writer.Write(offset);
            offset += frames[^1].Length;
        }
        foreach (var frame in frames) writer.Write(frame);
    }
}
