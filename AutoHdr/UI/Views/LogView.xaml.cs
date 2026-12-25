using System.Windows;
using System.Windows.Controls;
using AutoHdr.Core;

namespace AutoHdr.UI.Views;

public partial class LogView : UserControl
{
    const int MaxChars = 300_000;
    bool shown;

    public LogView()
    {
        InitializeComponent();
        JournalBox.Text = string.Concat(Log.Snapshot().Select(line => line + Environment.NewLine));
        Log.LineAdded += OnLogLine;
        // Loaded fires on every return to the section: jump to the end only the first time
        Loaded += (_, _) =>
        {
            if (shown) return;
            shown = true;
            JournalBox.ScrollToEnd();
        };
    }

    public void Detach() => Log.LineAdded -= OnLogLine;

    void OnLogLine(string line) => Dispatcher.BeginInvoke(() => Append(line));

    void Append(string line)
    {
        bool atEnd = JournalBox.VerticalOffset + JournalBox.ViewportHeight >= JournalBox.ExtentHeight - 4;
        if (JournalBox.Text.Length > MaxChars)
            JournalBox.Text = JournalBox.Text[^(MaxChars / 2)..];
        JournalBox.AppendText(line + Environment.NewLine);
        if (atEnd) JournalBox.ScrollToEnd();
    }

    void Clear_Click(object sender, RoutedEventArgs e) => JournalBox.Clear();

    void OpenLogFile_Click(object sender, RoutedEventArgs e) => MainWindow.OpenLogFile();
}
