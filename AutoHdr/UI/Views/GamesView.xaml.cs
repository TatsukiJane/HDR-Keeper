using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AutoHdr.Core;
using AutoHdr.Library;
using Microsoft.Win32;

namespace AutoHdr.UI.Views;

public partial class GamesView : UserControl
{
    readonly App app;
    readonly ListCollectionView gamesView;
    readonly DispatcherTimer toastTimer = new() { Interval = TimeSpan.FromSeconds(8) };
    readonly List<(GameRecord Game, bool Ignored)> removed = [];
    List<GameRecord> menuGames = [];

    public GamesView(App app)
    {
        this.app = app;
        InitializeComponent();
        DataContext = app.Status;

        SetHeader(HdrColumn, Loc.T("По данным Steam, PCGamingWiki и файлов игры", "According to Steam, PCGamingWiki and the game files"));
        SetHeader(AutoColumn, Loc.T("Включать HDR, пока игра запущена", "Turn HDR on while the game is running"), HorizontalAlignment.Center);
        SetHeader(ModeColumn, Loc.T("Переключать монитор в режим для игр, пока игра запущена. Сам режим настраивается в разделе «Мониторы»",
            "Switch the monitor to the game mode while the game is running. The mode itself is set up in “Displays”"), HorizontalAlignment.Center);
        SetHeader(ActionsColumn, null);

        gamesView = new ListCollectionView(app.Games.Games) { Filter = FilterGame };
        ApplyDefaultSort();
        GamesGrid.ItemsSource = gamesView;
        GamesGrid.Sorting += (_, _) =>
        {
            // The default order has several keys: the grid would keep them in front of the clicked column
            if (GamesGrid.Columns.All(c => c.SortDirection == null)) gamesView.SortDescriptions.Clear();
        };

        CommandBindings.Add(new(ApplicationCommands.Close, (_, _) => CloseToast()));
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || !Motion.GetToastShown(Toast) || SearchBox.IsKeyboardFocused && SearchBox.Text != "") return;
            CloseToast();
            e.Handled = true;
        };
        toastTimer.Tick += (_, _) => CloseToast();

        NoGames.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true) Motion.Stagger(NoGamesParts);
        };

        app.Games.Games.CollectionChanged += OnGamesChanged;
        app.Status.PropertyChanged += OnStatusChanged;
        GameRecord.UserChanged += OnUserChanged;
        UpdateCounts();
    }

    /// <summary>A click outside the rows: nothing stays highlighted. The scroll bar only moves the list.</summary>
    public void ClearSelection(object source)
    {
        if (RowOf(source) == null && source is not FrameworkElement { TemplatedParent: ScrollBar or Thumb or RepeatButton }) GamesGrid.UnselectAll();
    }

    /// <summary>A game mode is set up for some display: without it the switches would do nothing.</summary>
    public bool MonitorModeAvailable
    {
        set => ModeColumn.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    public void RefreshGamesView()
    {
        gamesView.Refresh();
        UpdateCounts();
    }

    public void Detach()
    {
        toastTimer.Stop();
        app.Games.Games.CollectionChanged -= OnGamesChanged;
        app.Status.PropertyChanged -= OnStatusChanged;
        GameRecord.UserChanged -= OnUserChanged;
        gamesView.DetachFromSourceCollection();
    }

    void OnGamesChanged(object? sender, NotifyCollectionChangedEventArgs e) => Dispatcher.BeginInvoke(UpdateCounts);
    void OnStatusChanged(object? sender, PropertyChangedEventArgs e) => Dispatcher.BeginInvoke(UpdateCounts);
    void OnUserChanged(GameRecord game) => UpdateCounts();

    void SetHeader(DataGridColumn column, string? tip, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var style = new Style(typeof(DataGridColumnHeader), (Style)FindResource("Star.TableHeader"));
        style.Setters.Add(new Setter(HorizontalContentAlignmentProperty, align));
        if (tip == null)
            style.Setters.Add(new Setter(System.Windows.Automation.AutomationProperties.NameProperty, Loc.T("Действия", "Actions")));
        else
        {
            style.Setters.Add(new Setter(ToolTipProperty, tip));
            style.Resources.Add(typeof(ToolTip), new Style(typeof(ToolTip), (Style)FindResource("Star.ToolTip")));
        }
        column.HeaderStyle = style;
    }

    // ---------------- List ----------------

    void ApplyDefaultSort()
    {
        foreach (var column in GamesGrid.Columns) column.SortDirection = null;
        using (gamesView.DeferRefresh())
        {
            gamesView.SortDescriptions.Clear();
            gamesView.SortDescriptions.Add(new SortDescription(nameof(GameRecord.Missing), ListSortDirection.Ascending));
            gamesView.SortDescriptions.Add(new SortDescription(nameof(GameRecord.Enabled), ListSortDirection.Descending));
            gamesView.SortDescriptions.Add(new SortDescription(nameof(GameRecord.HdrSortKey), ListSortDirection.Ascending));
            gamesView.SortDescriptions.Add(new SortDescription(nameof(GameRecord.Name), ListSortDirection.Ascending));
        }
    }

    bool FilterGame(object item)
    {
        if (item is not GameRecord game) return false;
        var search = SearchBox.Text.Trim();
        if (search != ""
            && !game.Name.Contains(search, StringComparison.OrdinalIgnoreCase)
            && !game.Location.Contains(search, StringComparison.OrdinalIgnoreCase))
            return false;

        int filter = FilterBox.SelectedIndex;
        if (filter == 6) return game.Missing;
        if (game.Missing) return false;
        return filter switch
        {
            1 => game.Enabled,
            2 => game.Hdr == HdrSupport.Yes,
            3 => game.Hdr == HdrSupport.Maybe,
            4 => game.Hdr == HdrSupport.No,
            5 => game.HdrCheckedAt == null,
            _ => true,
        };
    }

    void UpdateCounts()
    {
        var installed = app.Games.Games.Where(g => !g.Missing).ToList();
        int count = installed.Count, enabled = installed.Count(g => g.Enabled);
        var word = (count % 10, count % 100) switch
        {
            (1, not 11) => "игра",
            (2 or 3 or 4, not (12 or 13 or 14)) => "игры",
            _ => "игр",
        };
        CountText.Text = app.Status.IsBusy ? app.Status.BusyText
            : count == 0 ? ""
            : Loc.T($"{count} {word}, авто-HDR у {enabled}", $"{count} {(count == 1 ? "game" : "games")}, auto HDR on {enabled}");

        bool none = app.Games.Games.Count == 0;
        bool nothing = !none && gamesView.IsEmpty;
        Motion.SetShown(NoGames, none && !app.Status.IsBusy);
        Motion.SetShown(NothingFound, nothing);
        Motion.SetShown(GamesGrid, !none && !nothing);
    }

    void Search_Changed(object sender, TextChangedEventArgs e) => Filter();
    void Filter_Changed(object sender, SelectionChangedEventArgs e) => Filter();

    void Filter()
    {
        if (gamesView != null) RefreshGamesView(); // fires from InitializeComponent too
    }

    void SearchClear_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Clear();
        SearchBox.Focus();
    }

    void Search_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape || SearchBox.Text == "") return;
        SearchBox.Clear();
        e.Handled = true;
    }

    void Reset_Click(object sender, RoutedEventArgs e)
    {
        SearchBox.Clear();
        FilterBox.SelectedIndex = 0;
        SearchBox.Focus();
    }

    // ---------------- Adding ----------------

    void Add_Click(object sender, RoutedEventArgs e) => OpenUnder(AddButton.ContextMenu, AddButton);

    /// <summary>The menu under a button, right edges aligned.</summary>
    static void OpenUnder(ContextMenu menu, FrameworkElement target)
    {
        // 28 is the shadow margin of the Star menu; the callback works in device pixels
        double shadow = 28 * VisualTreeHelper.GetDpi(target).DpiScaleX;
        menu.PlacementTarget = target;
        menu.Placement = PlacementMode.Custom;
        menu.HorizontalOffset = menu.VerticalOffset = 0;
        menu.CustomPopupPlacementCallback = (popup, size, _) =>
            [new CustomPopupPlacement(new Point(size.Width - popup.Width + shadow, size.Height), PopupPrimaryAxis.Horizontal)];
        menu.IsOpen = true;
    }

    async void Scan_Click(object sender, RoutedEventArgs e)
    {
        try { await app.ScanLibrariesAsync(); }
        finally
        {
            ApplyDefaultSort();
            RefreshGamesView();
        }
    }

    async void AddExe_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = Loc.T("Выберите exe игры", "Select the game exe"),
            Filter = Loc.T("Программы (*.exe)|*.exe", "Programs (*.exe)|*.exe"),
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        var adding = Task.CompletedTask;
        Motion.Rows(GamesGrid, Ghosts, () =>
        {
            adding = app.AddExeAsync(dialog.FileName); // the game is in the list before the first await, the HDR check refreshes the view itself
            RefreshGamesView();
        });
        await adding;
    }

    async void AddFolder_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = Loc.T("Папка с игрой или с несколькими играми", "Folder with a game or several games") };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
        await app.AddFolderAsync(dialog.FolderName);
        RefreshGamesView();
    }

    // ---------------- Rows ----------------

    DataGridRow? RowOf(object source) =>
        source is DependencyObject element ? ItemsControl.ContainerFromElement(GamesGrid, element) as DataGridRow : null;

    static T? Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if ((child as T ?? Find<T>(child)) is { } found) return found;
        }
        return null;
    }

    static bool IsInsideButton(object source)
    {
        for (var element = source as DependencyObject; element != null;
             element = element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element))
            if (element is ButtonBase and not DataGridColumnHeader) return true;
        return false;
    }

    void Grid_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && RowOf(e.OriginalSource)?.Item is GameRecord game && !IsInsideButton(e.OriginalSource))
            game.EnabledUi = !game.EnabledUi;
    }

    void Grid_KeyDown(object sender, KeyEventArgs e)
    {
        // Only on a cell: the switch and the buttons handle Space themselves
        if (e.Key != Key.Space || e.IsRepeat || Keyboard.Modifiers != ModifierKeys.None || e.OriginalSource is not DataGridCell cell
            || RowOf(cell)?.Item is not GameRecord game) return;
        game.EnabledUi = !game.EnabledUi;
        e.Handled = true;
    }

    // ---------------- Row menu ----------------

    void RowMenu_Click(object sender, RoutedEventArgs e)
    {
        var button = (FrameworkElement)sender;
        GamesGrid.SelectedItem = button.DataContext;
        PrepareMenu();
        OpenUnder(RowMenu, button);
    }

    /// <summary>Right click, Shift+F10 and the menu key.</summary>
    void Grid_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        e.Handled = true;
        if (RowOf(e.OriginalSource) is not { } row) return;
        if (!GamesGrid.SelectedItems.Contains(row.Item)) GamesGrid.SelectedItem = row.Item;
        PrepareMenu();
        if (e.CursorLeft < 0 && Find<Button>(row) is { } button) // opened from the keyboard
        {
            OpenUnder(RowMenu, button);
            return;
        }
        RowMenu.PlacementTarget = row;
        RowMenu.Placement = PlacementMode.MousePoint;
        RowMenu.ClearValue(ContextMenu.HorizontalOffsetProperty);
        RowMenu.ClearValue(ContextMenu.VerticalOffsetProperty);
        RowMenu.IsOpen = true;
    }

    void PrepareMenu()
    {
        menuGames = GamesGrid.SelectedItems.OfType<GameRecord>().ToList();
        if (menuGames.Count == 0) return;
        var first = menuGames[0];
        HoldItem.IsChecked = menuGames.All(g => g.HoldUntilHdr);
        ResetItem.Visibility = menuGames.Any(g => g.UserOverride) ? Visibility.Visible : Visibility.Collapsed;
        FolderItem.Tag = first.Location == "" ? null : first.InstallDir ?? first.Location;
        RecheckItem.Tag = first.HdrReason;
    }

    void Hold_Click(object sender, RoutedEventArgs e)
    {
        foreach (var game in menuGames) game.HoldUi = HoldItem.IsChecked;
    }

    async void RecheckSelected_Click(object sender, RoutedEventArgs e)
    {
        if (menuGames.Count > 0) await app.RefreshHdrInfoAsync(force: true, only: menuGames);
    }

    void ResetOverride_Click(object sender, RoutedEventArgs e)
    {
        foreach (var game in menuGames)
        {
            game.UserOverride = false;
            HdrInfo.HdrRules.Apply(game);
        }
        app.Games.SaveSoon();
        UpdateCounts();
    }

    void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        var game = menuGames.FirstOrDefault();
        var dir = game?.InstallDir ?? (game?.ExePath != null ? Path.GetDirectoryName(game.ExePath) : null);
        if (dir != null && Directory.Exists(dir)) MainWindow.OpenUnelevated(dir);
    }

    void OpenPcgw_Click(object sender, RoutedEventArgs e)
    {
        var game = menuGames.FirstOrDefault();
        if (game == null) return;
        MainWindow.OpenUnelevated(game.PcgwPage != null
            ? "https://www.pcgamingwiki.com/wiki/" + Uri.EscapeDataString(game.PcgwPage.Replace(' ', '_'))
            : "https://www.pcgamingwiki.com/w/index.php?search=" + Uri.EscapeDataString(game.Name));
    }

    // ---------------- Removing ----------------

    void Remove_Click(object sender, RoutedEventArgs e)
    {
        var custom = menuGames.Where(g => g.IsCustom).ToList();
        if (custom.Count == 0)
        {
            StarDialog.Info(this, Loc.T("Игра остаётся в списке", "The game stays in the list"),
                Loc.T("Игры из библиотек остаются в списке, пока установлены. Чтобы HDR для них не включался, выключите переключатель «Авто-HDR»",
                    "Library games stay in the list while they are installed. To keep HDR off for them, turn off the “Auto HDR” switch"));
            return;
        }

        int index = custom.Min(gamesView.IndexOf);
        Motion.Rows(GamesGrid, Ghosts, () =>
        {
            removed.AddRange(app.RemoveGames(custom));
            RefreshGamesView();
        }, leaving: custom);

        Toast.Content = removed.Count == 1
            ? Loc.T($"{removed[0].Game.Name} больше нет в списке", $"{removed[0].Game.Name} is no longer in the list")
            : Loc.T($"Убрано игр: {removed.Count}", $"Games removed: {removed.Count}");
        Motion.SetToastShown(Toast, true);
        ArmToast();

        // After the menu has closed and returned the focus
        Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            UIElementAutomationPeer.CreatePeerForElement(Toast)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            FocusRow(index);
        });
    }

    void FocusRow(int index)
    {
        if (gamesView.IsEmpty)
        {
            SearchBox.Focus();
            return;
        }
        FocusGame((GameRecord)gamesView.GetItemAt(Math.Clamp(index, 0, gamesView.Count - 1)));
    }

    void FocusGame(GameRecord game)
    {
        GamesGrid.SelectedItem = game;
        GamesGrid.ScrollIntoView(game);
        GamesGrid.UpdateLayout();
        GamesGrid.CurrentCell = new DataGridCellInfo(game, NameColumn);
        (NameColumn.GetCellContent(game)?.Parent as DataGridCell)?.Focus();
    }

    void Undo_Click(object sender, RoutedEventArgs e)
    {
        var games = removed.ToList();
        CloseToast();
        Motion.Rows(GamesGrid, Ghosts, () =>
        {
            app.RestoreGames(games);
            RefreshGamesView();
            if (games.Count > 0 && gamesView.Contains(games[0].Game)) FocusGame(games[0].Game);
        });
    }

    void CloseToast()
    {
        toastTimer.Stop();
        bool focused = Toast.IsKeyboardFocusWithin;
        Motion.SetToastShown(Toast, false);
        removed.Clear();
        if (focused) FocusRow(GamesGrid.SelectedIndex);
    }

    /// <summary>The toast does not time out while the mouse or the keyboard focus is on it.</summary>
    void ArmToast()
    {
        toastTimer.Stop();
        if (Motion.GetToastShown(Toast) && !Toast.IsMouseOver && !Toast.IsKeyboardFocusWithin) toastTimer.Start();
    }

    void Toast_Hold(object sender, MouseEventArgs e) => ArmToast();
    void Toast_FocusChanged(object sender, DependencyPropertyChangedEventArgs e) => ArmToast();

    void TrimmedTip_Opening(object sender, ToolTipEventArgs e)
    {
        var text = (TextBlock)sender;
        var full = new FormattedText(text.Text, CultureInfo.CurrentCulture, text.FlowDirection,
            new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch), text.FontSize, Brushes.Black,
            VisualTreeHelper.GetDpi(text).PixelsPerDip);
        if (text.TextWrapping == TextWrapping.Wrap)
        {
            full.MaxTextWidth = text.ActualWidth;
            full.LineHeight = text.LineHeight;
            e.Handled = full.Height <= text.MaxHeight;
        }
        else e.Handled = full.Width <= text.ActualWidth;
    }
}
