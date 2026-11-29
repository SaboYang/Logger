using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Logger.Core;
using Logger.Core.Models;

namespace Logger.Wpf.Controls
{
    public partial class LogPanelControl : UserControl
    {
        private const LogLevelFilter DefaultLevelFilter =
            LogLevelFilter.Info |
            LogLevelFilter.Success |
            LogLevelFilter.Warn |
            LogLevelFilter.Error |
            LogLevelFilter.Fatal;

        private static readonly LogLevel[] FilterLevels =
        {
            LogLevel.Trace,
            LogLevel.Debug,
            LogLevel.Info,
            LogLevel.Success,
            LogLevel.Warn,
            LogLevel.Error,
            LogLevel.Fatal
        };

        private bool _autoScrollPending;
        private bool _refreshPending;
        private bool _updatingFilterMenu;
        private ILoggerOutput _currentLogger;
        private ILogViewSource _currentViewSource;
        private LogEntry _clearAnchorEntry;
        private IList<LogEntry> _visibleEntries = Array.Empty<LogEntry>();
        private readonly Dictionary<LogLevel, MenuItem> _filterMenuItems = new Dictionary<LogLevel, MenuItem>();
        private ContextMenu _filterMenu;

        public LogPanelControl()
        {
            InitializeComponent();
            InitializeFilterMenu();
            LogList.ItemsSource = _visibleEntries;
            UpdateFilterUi();
            Logger = new LogStore();
        }

        public static readonly DependencyProperty HeaderProperty =
            DependencyProperty.Register(
                nameof(Header),
                typeof(string),
                typeof(LogPanelControl),
                new PropertyMetadata("运行日志"));

        /// <summary>
        /// 标识日志面板主题的依赖属性。
        /// </summary>
        public static readonly DependencyProperty ThemeProperty =
            DependencyProperty.Register(
                nameof(Theme),
                typeof(LogPanelTheme),
                typeof(LogPanelControl),
                new PropertyMetadata(LogPanelTheme.Default));

        /// <summary>
        /// 获取或设置日志面板主题。
        /// </summary>
        public LogPanelTheme Theme
        {
            get { return (LogPanelTheme)GetValue(ThemeProperty); }
            set { SetValue(ThemeProperty, value); }
        }

        public static readonly DependencyProperty MaxLogEntriesProperty =
            DependencyProperty.Register(
                nameof(MaxLogEntries),
                typeof(int),
                typeof(LogPanelControl),
                new PropertyMetadata(3000, OnMaxLogEntriesChanged));

        /// <summary>
        /// 标识日志行字体系列的依赖属性。
        /// </summary>
        public static readonly DependencyProperty LogFontFamilyProperty =
            DependencyProperty.Register(
                nameof(LogFontFamily),
                typeof(FontFamily),
                typeof(LogPanelControl),
                new PropertyMetadata(new FontFamily("Consolas")));

        /// <summary>
        /// 标识日志行字体大小的依赖属性。
        /// </summary>
        public static readonly DependencyProperty LogFontSizeProperty =
            DependencyProperty.Register(
                nameof(LogFontSize),
                typeof(double),
                typeof(LogPanelControl),
                new PropertyMetadata(11d),
                IsValidLogFontSize);

        public static readonly DependencyProperty LoggerProperty =
            DependencyProperty.Register(
                nameof(Logger),
                typeof(ILoggerOutput),
                typeof(LogPanelControl),
                new PropertyMetadata(null, OnLoggerChanged));

        public static readonly DependencyProperty LevelFilterProperty =
            DependencyProperty.Register(
                nameof(LevelFilter),
                typeof(LogLevelFilter),
                typeof(LogPanelControl),
                new PropertyMetadata(DefaultLevelFilter, OnLevelFilterChanged));

        public static readonly DependencyProperty SearchTextProperty =
            DependencyProperty.Register(
                nameof(SearchText),
                typeof(string),
                typeof(LogPanelControl),
                new PropertyMetadata(string.Empty, OnSearchTextChanged));

        public static readonly DependencyProperty SearchBoxVisibleProperty =
            DependencyProperty.Register(
                nameof(SearchBoxVisible),
                typeof(bool),
                typeof(LogPanelControl),
                new PropertyMetadata(false, OnSearchBoxVisibleChanged));

        public string Header
        {
            get { return (string)GetValue(HeaderProperty); }
            set { SetValue(HeaderProperty, value); }
        }

        public int MaxLogEntries
        {
            get { return (int)GetValue(MaxLogEntriesProperty); }
            set { SetValue(MaxLogEntriesProperty, value); }
        }

        /// <summary>
        /// 获取或设置日志行使用的字体系列。
        /// </summary>
        public FontFamily LogFontFamily
        {
            get { return (FontFamily)GetValue(LogFontFamilyProperty); }
            set { SetValue(LogFontFamilyProperty, value); }
        }

        /// <summary>
        /// 获取或设置日志行使用的字体大小，必须为大于零的有限值。
        /// </summary>
        public double LogFontSize
        {
            get { return (double)GetValue(LogFontSizeProperty); }
            set { SetValue(LogFontSizeProperty, value); }
        }

        public ILoggerOutput Logger
        {
            get { return (ILoggerOutput)GetValue(LoggerProperty); }
            set { SetValue(LoggerProperty, value); }
        }

        public LogLevelFilter LevelFilter
        {
            get { return (LogLevelFilter)GetValue(LevelFilterProperty); }
            set { SetValue(LevelFilterProperty, value); }
        }

        public string SearchText
        {
            get { return (string)GetValue(SearchTextProperty); }
            set { SetValue(SearchTextProperty, value); }
        }

        public bool SearchBoxVisible
        {
            get { return (bool)GetValue(SearchBoxVisibleProperty); }
            set { SetValue(SearchBoxVisibleProperty, value); }
        }

        public LogStore LogStore
        {
            get { return _currentViewSource as LogStore; }
        }

        public void Trace(string message)
        {
            Logger?.Trace(message);
        }

        public void Debug(string message)
        {
            Logger?.Debug(message);
        }

        public void Info(string message)
        {
            Logger?.Info(message);
        }

        public void Success(string message)
        {
            Logger?.Success(message);
        }

        public void Warning(string message)
        {
            Logger?.Warning(message);
        }

        public void Error(string message)
        {
            Logger?.Error(message);
        }

        public void Fatal(string message)
        {
            Logger?.Fatal(message);
        }

        public void AddLog(LogLevel level, string message)
        {
            Logger?.AddLog(level, message);
        }

        public void AddLogs(IEnumerable<LogEntry> entries)
        {
            Logger?.AddLogs(entries);
        }

        public void ClearLogs()
        {
            _clearAnchorEntry = GetLatestSourceEntry();
            RefreshVisibleEntries();
        }

        public void CopyLogs()
        {
            string copyText = BuildCopyText();
            if (string.IsNullOrEmpty(copyText))
            {
                return;
            }

            Clipboard.SetText(copyText);
        }

        public bool IsLevelVisible(LogLevel level)
        {
            return LevelFilter.Includes(level);
        }

        public void SetLevelVisible(LogLevel level, bool visible)
        {
            LogLevelFilter levelFlag = level.ToFilter();
            if (visible)
            {
                LevelFilter |= levelFlag;
                return;
            }

            LevelFilter &= ~levelFlag;
        }

        public void ResetLevelFilter()
        {
            LevelFilter = LogLevelFilter.All;
        }

        private static void OnMaxLogEntriesChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs e)
        {
            LogPanelControl control = dependencyObject as LogPanelControl;
            if (control?._currentLogger == null)
            {
                return;
            }

            control._currentViewSource.MaxEntries = (int)e.NewValue;
            control.ScheduleRefreshFromLogger();
        }

        private static void OnLoggerChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs e)
        {
            LogPanelControl control = dependencyObject as LogPanelControl;
            if (control == null)
            {
                return;
            }

            control.AttachLogger(e.OldValue as ILoggerOutput, e.NewValue as ILoggerOutput);
        }

        private static void OnLevelFilterChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs e)
        {
            LogPanelControl control = dependencyObject as LogPanelControl;
            if (control == null)
            {
                return;
            }

            control.UpdateFilterUi();
            control.ScheduleRefreshFromLogger();
        }

        private static void OnSearchTextChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs e)
        {
            LogPanelControl control = dependencyObject as LogPanelControl;
            if (control == null)
            {
                return;
            }

            control.ScheduleRefreshFromLogger();
        }

        private static void OnSearchBoxVisibleChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs e)
        {
            LogPanelControl control = dependencyObject as LogPanelControl;
            if (control == null)
            {
                return;
            }

            if (!(bool)e.NewValue || control.SearchTextBox == null)
            {
                return;
            }

            control.Dispatcher.BeginInvoke(new Action(() =>
            {
                control.SearchTextBox.Focus();
                control.SearchTextBox.SelectAll();
            }), DispatcherPriority.Input);
        }

        private static bool IsValidLogFontSize(object value)
        {
            double fontSize = (double)value;
            return fontSize > 0 && !double.IsNaN(fontSize) && !double.IsInfinity(fontSize);
        }

        private void AttachLogger(ILoggerOutput oldLogger, ILoggerOutput newLogger)
        {
            ILogViewSource oldViewSource = oldLogger as ILogViewSource;
            if (oldViewSource != null)
            {
                oldViewSource.Entries.CollectionChanged -= Logs_CollectionChanged;
            }

            if (newLogger == null)
            {
                SetCurrentValue(LoggerProperty, new LogStore());
                return;
            }

            ILogViewSource newViewSource = newLogger as ILogViewSource;
            if (newViewSource == null)
            {
                throw new InvalidOperationException("The bound logger must implement ILogViewSource.");
            }

            _currentLogger = newLogger;
            _currentViewSource = newViewSource;
            _currentViewSource.MaxEntries = MaxLogEntries;
            _currentViewSource.Entries.CollectionChanged += Logs_CollectionChanged;
            _clearAnchorEntry = null;
            ScheduleRefreshFromLogger();
        }

        private void Logs_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (e.Action != NotifyCollectionChangedAction.Add &&
                e.Action != NotifyCollectionChangedAction.Reset &&
                e.Action != NotifyCollectionChangedAction.Replace)
            {
                return;
            }

            ScheduleRefreshFromLogger();
        }

        private void ScheduleRefreshFromLogger()
        {
            if (_refreshPending)
            {
                return;
            }

            _refreshPending = true;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                _refreshPending = false;
                RefreshVisibleEntries();
            }), DispatcherPriority.Background);
        }

        private void RefreshVisibleEntries()
        {
            _visibleEntries = SnapshotEntries();
            LogList.ItemsSource = _visibleEntries;
            ScheduleScrollToLatestEntry();
        }

        private void ScheduleScrollToLatestEntry()
        {
            LogEntry latestEntry = GetLatestVisibleEntry();
            if (latestEntry == null)
            {
                return;
            }

            if (_autoScrollPending)
            {
                return;
            }

            _autoScrollPending = true;

            Dispatcher.BeginInvoke(new Action(() =>
            {
                _autoScrollPending = false;

                LogEntry entryToScroll = GetLatestVisibleEntry();
                if (entryToScroll == null)
                {
                    return;
                }

                LogList.ScrollIntoView(entryToScroll);
            }), DispatcherPriority.Background);
        }

        private IList<LogEntry> SnapshotEntries()
        {
            if (_currentViewSource == null)
            {
                return Array.Empty<LogEntry>();
            }

            lock (_currentViewSource.SyncRoot)
            {
                if (_currentViewSource.Entries.Count == 0)
                {
                    return Array.Empty<LogEntry>();
                }

                int startIndex = GetVisibleStartIndex();
                int visibleCount = _currentViewSource.Entries.Count - startIndex;
                if (visibleCount <= 0)
                {
                    return Array.Empty<LogEntry>();
                }

                List<LogEntry> snapshot = new List<LogEntry>(visibleCount);
                for (int index = startIndex; index < _currentViewSource.Entries.Count; index++)
                {
                    LogEntry entry = _currentViewSource.Entries[index];
                    if (ShouldDisplayEntry(entry))
                    {
                        snapshot.Add(entry);
                    }
                }

                return snapshot;
            }
        }

        private bool ShouldDisplayEntry(LogEntry entry)
        {
            return entry != null && LevelFilter.Includes(entry.Level) && MatchesSearch(entry);
        }

        private bool MatchesSearch(LogEntry entry)
        {
            string searchText = NormalizeSearchText(SearchText);
            if (string.IsNullOrEmpty(searchText))
            {
                return true;
            }

            return ContainsIgnoreCase(entry.LevelText, searchText) ||
                   ContainsIgnoreCase(entry.Message, searchText) ||
                   ContainsIgnoreCase(entry.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff"), searchText);
        }

        private int GetVisibleStartIndex()
        {
            if (_clearAnchorEntry == null || _currentViewSource == null)
            {
                return 0;
            }

            for (int index = _currentViewSource.Entries.Count - 1; index >= 0; index--)
            {
                if (ReferenceEquals(_currentViewSource.Entries[index], _clearAnchorEntry))
                {
                    return index + 1;
                }
            }

            return 0;
        }

        private LogEntry GetLatestSourceEntry()
        {
            if (_currentViewSource == null)
            {
                return null;
            }

            lock (_currentViewSource.SyncRoot)
            {
                if (_currentViewSource.Entries.Count == 0)
                {
                    return null;
                }

                return _currentViewSource.Entries[_currentViewSource.Entries.Count - 1];
            }
        }

        private LogEntry GetLatestVisibleEntry()
        {
            if (_visibleEntries == null || _visibleEntries.Count == 0)
            {
                return null;
            }

            return _visibleEntries[_visibleEntries.Count - 1];
        }

        private void ClearButton_Click(object sender, RoutedEventArgs e)
        {
            ClearLogs();
        }

        private void SearchClearButton_Click(object sender, RoutedEventArgs e)
        {
            SearchText = string.Empty;
            SearchTextBox.Focus();
        }

        private void CopyButton_Click(object sender, RoutedEventArgs e)
        {
            CopyLogs();
        }

        private void LogList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            ListBoxItem item = ItemsControl.ContainerFromElement(LogList, e.OriginalSource as DependencyObject) as ListBoxItem;
            LogEntry entry = item != null ? item.DataContext as LogEntry : LogList.SelectedItem as LogEntry;
            if (entry == null)
            {
                return;
            }

            Window owner = Window.GetWindow(this);
            LogEntryDetailWindow detailWindow = new LogEntryDetailWindow(entry, Theme)
            {
                Owner = owner,
                WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen
            };

            detailWindow.ShowDialog();
            e.Handled = true;
        }

        private void FilterButton_Click(object sender, RoutedEventArgs e)
        {
            if (_filterMenu == null)
            {
                return;
            }

            UpdateFilterUi();

            if (_filterMenu.IsOpen)
            {
                _filterMenu.IsOpen = false;
                return;
            }

            _filterMenu.PlacementTarget = FilterButton;
            _filterMenu.Placement = PlacementMode.Bottom;
            _filterMenu.IsOpen = true;
        }

        private void SelectAllFilterMenuItem_Click(object sender, RoutedEventArgs e)
        {
            ResetLevelFilter();
        }

        private void ClearAllFilterMenuItem_Click(object sender, RoutedEventArgs e)
        {
            LevelFilter = LogLevelFilter.None;
        }

        private void DefaultFilterMenuItem_Click(object sender, RoutedEventArgs e)
        {
            LevelFilter = DefaultLevelFilter;
        }

        private void LevelFilterMenuItem_Click(object sender, RoutedEventArgs e)
        {
            if (_updatingFilterMenu)
            {
                return;
            }

            MenuItem item = sender as MenuItem;
            if (item == null || !(item.Tag is LogLevel))
            {
                return;
            }

            LogLevel level = (LogLevel)item.Tag;
            SetLevelVisible(level, item.IsChecked);
        }

        private void InitializeFilterMenu()
        {
            _filterMenu = new ContextMenu
            {
                PlacementTarget = FilterButton,
                Placement = PlacementMode.Bottom,
                StaysOpen = true
            };
            _filterMenu.Opened += FilterMenu_Opened;
            _filterMenu.Closed += FilterMenu_Closed;

            _filterMenu.Items.Add(CreateCommandMenuItem("全选", SelectAllFilterMenuItem_Click));
            _filterMenu.Items.Add(CreateCommandMenuItem("全不选", ClearAllFilterMenuItem_Click));
            _filterMenu.Items.Add(CreateCommandMenuItem("默认", DefaultFilterMenuItem_Click));
            _filterMenu.Items.Add(new Separator());

            foreach (LogLevel level in FilterLevels)
            {
                MenuItem item = new MenuItem
                {
                    Header = GetLevelDisplayText(level),
                    IsCheckable = true,
                    StaysOpenOnClick = true,
                    Tag = level
                };
                item.Click += LevelFilterMenuItem_Click;
                _filterMenuItems[level] = item;
                _filterMenu.Items.Add(item);
            }

            FilterButton.ContextMenu = _filterMenu;
        }

        private static MenuItem CreateCommandMenuItem(string header, RoutedEventHandler onClick)
        {
            MenuItem item = new MenuItem
            {
                Header = header,
                StaysOpenOnClick = true
            };
            item.Click += onClick;
            return item;
        }

        private void UpdateFilterUi()
        {
            if (FilterButton == null)
            {
                return;
            }

            FilterButton.Content = GetFilterButtonText();
            FilterButton.Tag = IsFilterHighlighted();

            if (_filterMenuItems.Count == 0)
            {
                return;
            }

            _updatingFilterMenu = true;
            try
            {
                foreach (LogLevel level in FilterLevels)
                {
                    MenuItem item;
                    if (_filterMenuItems.TryGetValue(level, out item))
                    {
                        item.IsChecked = IsLevelVisible(level);
                    }
                }
            }
            finally
            {
                _updatingFilterMenu = false;
            }
        }

        private string GetFilterButtonText()
        {
            int selectedCount = GetSelectedLevelCount();
            if (selectedCount == FilterLevels.Length)
            {
                return "筛选(全部)";
            }

            if (selectedCount == 0)
            {
                return "筛选(无)";
            }

            return string.Format("筛选({0}/{1})", selectedCount, FilterLevels.Length);
        }

        private int GetSelectedLevelCount()
        {
            int count = 0;
            foreach (LogLevel level in FilterLevels)
            {
                if (IsLevelVisible(level))
                {
                    count++;
                }
            }

            return count;
        }

        private bool IsFilterHighlighted()
        {
            int selectedCount = GetSelectedLevelCount();
            bool isFilterActive = selectedCount > 0 && selectedCount < FilterLevels.Length;
            return isFilterActive || (_filterMenu != null && _filterMenu.IsOpen);
        }

        private string BuildCopyText()
        {
            if (_visibleEntries == null || _visibleEntries.Count == 0)
            {
                return string.Empty;
            }

            List<string> lines = new List<string>(_visibleEntries.Count);
            foreach (LogEntry entry in _visibleEntries)
            {
                if (entry != null)
                {
                    lines.Add(FormatEntryText(entry));
                }
            }

            return string.Join(Environment.NewLine, lines);
        }

        private void FilterMenu_Opened(object sender, RoutedEventArgs e)
        {
            UpdateFilterUi();
        }

        private void FilterMenu_Closed(object sender, RoutedEventArgs e)
        {
            UpdateFilterUi();
        }

        private static string GetLevelDisplayText(LogLevel level)
        {
            switch (level)
            {
                case LogLevel.Trace:
                    return "TRACE";
                case LogLevel.Debug:
                    return "DEBUG";
                case LogLevel.Info:
                    return "INFO";
                case LogLevel.Success:
                    return "SUCCESS";
                case LogLevel.Warn:
                    return "WARN";
                case LogLevel.Error:
                    return "ERROR";
                case LogLevel.Fatal:
                    return "FATAL";
                default:
                    return level.ToString().ToUpperInvariant();
            }
        }

        private static string FormatEntryText(LogEntry entry)
        {
            if (entry == null)
            {
                return string.Empty;
            }

            return string.Format(
                "{0:yyyy-MM-dd HH:mm:ss.fff} [{1}] {2}",
                entry.Timestamp,
                entry.LevelText,
                entry.Message ?? string.Empty);
        }

        private static string FormatTimestamp(LogEntry entry)
        {
            return entry == null ? string.Empty : entry.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff");
        }

        private static Brush GetLevelBrush(LogLevel level)
        {
            switch (level)
            {
                case LogLevel.Trace:
                    return CreateBrush(148, 163, 184);
                case LogLevel.Debug:
                    return CreateBrush(96, 165, 250);
                case LogLevel.Info:
                    return CreateBrush(15, 23, 42);
                case LogLevel.Success:
                    return CreateBrush(22, 163, 74);
                case LogLevel.Warn:
                    return CreateBrush(217, 119, 6);
                case LogLevel.Error:
                    return CreateBrush(220, 38, 38);
                case LogLevel.Fatal:
                    return CreateBrush(185, 28, 28);
                default:
                    return CreateBrush(15, 23, 42);
            }
        }

        private static Brush CreateBrush(byte red, byte green, byte blue)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
            brush.Freeze();
            return brush;
        }

        private static string NormalizeSearchText(string searchText)
        {
            return string.IsNullOrWhiteSpace(searchText) ? string.Empty : searchText.Trim();
        }

        private static bool ContainsIgnoreCase(string source, string searchText)
        {
            return !string.IsNullOrEmpty(source) &&
                   source.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private sealed class LogEntryDetailWindow : Window
        {
            public LogEntryDetailWindow(LogEntry entry, LogPanelTheme theme)
            {
                bool industrial = theme == LogPanelTheme.Industrial;
                Brush surfaceBrush = industrial
                    ? new SolidColorBrush(Color.FromRgb(31, 37, 43))
                    : Brushes.White;
                Brush textBrush = industrial
                    ? new SolidColorBrush(Color.FromRgb(229, 231, 235))
                    : new SolidColorBrush(Color.FromRgb(15, 23, 42));

                Title = "日志详情";
                Width = 820;
                Height = 560;
                MinWidth = 640;
                MinHeight = 420;
                Background = surfaceBrush;
                FontFamily = new FontFamily("Microsoft YaHei UI");
                FontSize = 13;
                ResizeMode = ResizeMode.CanResize;
                WindowStyle = WindowStyle.ToolWindow;
                ShowInTaskbar = false;

                DockPanel root = new DockPanel
                {
                    Margin = new Thickness(16),
                    LastChildFill = true
                };

                Label timestampLabel = new Label
                {
                    Content = string.Format("时间: {0}", FormatTimestamp(entry)),
                    Foreground = industrial
                        ? new SolidColorBrush(Color.FromRgb(148, 163, 184))
                        : new SolidColorBrush(Color.FromRgb(55, 65, 81)),
                    Padding = new Thickness(0, 0, 0, 2),
                    Margin = new Thickness(0)
                };

                Label levelLabel = new Label
                {
                    Content = string.Format("等级: {0}", entry != null ? entry.LevelText : string.Empty),
                    Foreground = GetLevelBrush(entry != null ? entry.Level : LogLevel.Info),
                    Padding = new Thickness(0),
                    Margin = new Thickness(0)
                };

                TextBox messageTextBox = new TextBox
                {
                    Text = entry != null ? entry.Message ?? string.Empty : string.Empty,
                    IsReadOnly = true,
                    AcceptsReturn = true,
                    AcceptsTab = true,
                    TextWrapping = TextWrapping.NoWrap,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 12,
                    Background = industrial
                        ? new SolidColorBrush(Color.FromRgb(23, 28, 33))
                        : Brushes.White,
                    Foreground = textBrush,
                    SelectionBrush = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                    SelectionOpacity = 0.7,
                    BorderBrush = new SolidColorBrush(industrial
                        ? Color.FromRgb(70, 81, 91)
                        : Color.FromRgb(229, 231, 235)),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(8)
                };

                StackPanel buttonPanel = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Margin = new Thickness(0, 12, 0, 0)
                };

                Button closeButton = new Button
                {
                    Content = "关闭",
                    MinWidth = 88,
                    Height = 30,
                    Margin = new Thickness(0, 12, 0, 0),
                    Padding = new Thickness(16, 0, 16, 0),
                    Background = surfaceBrush,
                    Foreground = textBrush,
                    BorderBrush = new SolidColorBrush(industrial
                        ? Color.FromRgb(70, 81, 91)
                        : Color.FromRgb(217, 226, 236))
                };
                closeButton.Click += delegate { Close(); };
                buttonPanel.Children.Add(closeButton);

                StackPanel headerPanel = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    Margin = new Thickness(0, 0, 0, 12)
                };
                headerPanel.Children.Add(timestampLabel);
                headerPanel.Children.Add(levelLabel);

                DockPanel.SetDock(buttonPanel, Dock.Bottom);
                DockPanel.SetDock(headerPanel, Dock.Top);

                root.Children.Add(buttonPanel);
                root.Children.Add(headerPanel);
                root.Children.Add(messageTextBox);

                Content = root;
            }
        }
    }
}
