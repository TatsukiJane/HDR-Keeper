using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using AutoHdr.Core;

namespace AutoHdr.UI;

/// <summary>A message in the Star look instead of the Windows message box.</summary>
public partial class StarDialog : Window
{
    bool leaving, faded;

    StarDialog(DependencyObject owner, string title, string text, string ok, bool cancel)
    {
        InitializeComponent();
        // A language change closes the window the caller lives in: a closed window cannot own a dialog
        if (GetWindow(owner) is { IsVisible: true } window) Owner = window;
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        MaxHeight = SystemParameters.WorkArea.Height; // long text scrolls inside the card
        Title = title;
        Card.Header = title;
        Body.Text = text;
        OkButton.Content = ok;
        if (!cancel)
        {
            CancelButton.Visibility = Visibility.Collapsed;
            OkButton.IsCancel = true; // Escape closes a message with a single button
        }
        AutomationProperties.SetHelpText(OkButton, text); // focus lands on the button: the screen reader still reads the message
        MouseLeftButtonDown += (_, _) => DragMove(); // no title bar, but the user may need to see what is behind
        Loaded += (_, _) => OkButton.Focus(); // the Star style plays the entrance
    }

    // The first attempt to close only starts the fade; the answer is kept, because WPF drops it when closing is cancelled
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (faded || e.Cancel) return;
        e.Cancel = true;
        if (leaving) return;
        leaving = true;
        var answer = DialogResult;
        Motion.Leave(Card, () =>
        {
            faded = true;
            if (IsVisible) DialogResult = answer ?? false; // not visible: the app closed the window without waiting
        });
    }

    /// <summary>A message with one button.</summary>
    public static void Info(DependencyObject owner, string title, string text) =>
        new StarDialog(owner, title, text, Loc.T("Понятно", "Got it"), cancel: false).ShowDialog();

    /// <summary>A question: true if the user chose <paramref name="ok"/>.</summary>
    public static bool Ask(DependencyObject owner, string title, string text, string ok) =>
        new StarDialog(owner, title, text, ok, cancel: true).ShowDialog() == true;

    void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
