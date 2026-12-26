using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AutoHdr.Core;

namespace AutoHdr.UI;

/// <summary>
/// Service mode --snapshot &lt;folder&gt;: renders every window section in both themes to PNG without showing it on screen.
/// Used to check the layout without the user. Also draws app.ico: after a change of the mascot copy it to Assets.
/// </summary>
public static class Snapshot
{
    public static void Render(App app, string directory)
    {
        Directory.CreateDirectory(directory);
        var window = new MainWindow(app)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000,
            Top = -20000,
            ShowActivated = false,
            ShowInTaskbar = false,
        };
        window.Show();

        string[] names = ["games", "monitors", "settings", "log"];
        foreach (bool dark in new[] { false, true })
        {
            Theme.Apply(dark);
            window.UpdateStatus(dark, false, dark ? ["Cyberpunk 2077"] : []); // both looks of the status block
            for (int i = 0; i < window.SectionCount; i++)
            {
                window.SelectedSection = i;
                Pump();
                Save((FrameworkElement)window.Content, Path.Combine(directory, $"{i + 1}-{names[i]}-{(dark ? "dark" : "light")}.png"));
            }
        }
        window.CloseForExit();
        IconFactory.SaveAppIcon(Path.Combine(directory, "app.ico"));
    }

    static void Save(FrameworkElement content, string path)
    {
        var dpi = VisualTreeHelper.GetDpi(content);
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(content.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(content);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
        Log.Info(Loc.T($"Снимок раздела сохранён: {path}", $"Section snapshot saved: {path}"));
    }

    static void Pump()
    {
        for (int i = 0; i < 5; i++)
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () => frame.Continue = false);
            Dispatcher.PushFrame(frame);
            Thread.Sleep(60);
        }
    }
}
