using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using Logger.Core;
using Logger.Core.Models;

namespace Logger.WinForms.Controls
{
    [DesignerCategory("Code")]
    public class LogPanelControl : UserControl
    {
        private const int SearchRefreshDelayMilliseconds = 180;
        private const int HighThroughputRefreshCoalesceMilliseconds = 8;
        private const int FilterMenuCloseDelayMilliseconds = 120;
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

        private readonly Panel _headerPanel;
        private readonly FlowLayoutPanel _actionPanel;
        private readonly Label _headerLabel;
        private readonly TextBox _searchTextBox;
        private readonly Button _filterButton;
        private readonly Button _copyButton;
        private readonly Button _clearButton;
        private readonly ContextMenuStrip _filterMenu;
        private readonly System.Windows.Forms.Timer _searchRefreshTimer;
        private readonly System.Windows.Forms.Timer _filterMenuCloseTimer;
        private readonly LogGridView _logGrid;
        private readonly Font _levelFont;
        private readonly DataGridViewTextBoxColumn _messageColumn;
        private bool _refreshPending;
        private int _refreshWorkerRunning;
        private int _refreshVersion;
        private int _appliedRefreshVersion;
        private bool _updatingFilterMenu;
        private bool _updatingSearchText;
        private string _header = "\u8fd0\u884c\u65e5\u5fd7";
        private string _searchText = string.Empty;
        private bool _autoScrollToEnd = true;
        private bool _highThroughputMode = true;
        private bool _searchBoxVisible;
        private LogPanelTheme _theme;
        private int _maxLogEntries = 3000;
        private LogLevelFilter _levelFilter = DefaultLevelFilter;
        private ILoggerOutput _currentLogger;
        private ILogViewSource _currentViewSource;
        private LogEntry _clearAnchorEntry;
        private IList<LogEntry> _visibleEntries = Array.Empty<LogEntry>();
        private readonly Dictionary<LogLevel, ToolStripMenuItem> _filterMenuItems =
            new Dictionary<LogLevel, ToolStripMenuItem>();

        public LogPanelControl()
        {
            BackColor = Color.White;
            BorderStyle = BorderStyle.FixedSingle;
            Padding = new Padding(8);

            _headerPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 32,
                BackColor = Color.Transparent
            };

            _actionPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = Color.Transparent,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };

            _filterMenu = BuildFilterMenu();
            _filterMenu.Opened += FilterMenu_Opened;
            _filterMenu.Closed += FilterMenu_Closed;
            _filterMenu.MouseEnter += FilterSurface_MouseEnter;
            _filterMenu.MouseLeave += FilterSurface_MouseLeave;
            _searchRefreshTimer = new System.Windows.Forms.Timer
            {
                Interval = SearchRefreshDelayMilliseconds
            };
            _searchRefreshTimer.Tick += SearchRefreshTimer_Tick;
            _filterMenuCloseTimer = new System.Windows.Forms.Timer
            {
                Interval = FilterMenuCloseDelayMilliseconds
            };
            _filterMenuCloseTimer.Tick += FilterMenuCloseTimer_Tick;

            _searchTextBox = new TextBox
            {
                Width = 200,
                Margin = new Padding(0, 3, 8, 0),
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point)
            };
            _searchTextBox.TextChanged += SearchTextBox_TextChanged;

            _filterButton = new Button
            {
                Text = "\u7b5b\u9009",
                Width = 96,
                Height = 28,
                Margin = new Padding(0, 0, 8, 0),
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                BackColor = Color.White,
                ForeColor = Color.FromArgb(37, 99, 235),
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point)
            };
            _filterButton.FlatAppearance.BorderSize = 0;
            _filterButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(239, 246, 255);
            _filterButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(219, 234, 254);
            _filterButton.Click += FilterButton_Click;
            _filterButton.MouseEnter += FilterSurface_MouseEnter;
            _filterButton.MouseLeave += FilterSurface_MouseLeave;

            _copyButton = new Button
            {
                Text = "复制全部",
                Width = 72,
                Height = 28,
                Margin = new Padding(0, 0, 8, 0),
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                BackColor = Color.White,
                ForeColor = Color.FromArgb(51, 65, 85),
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point)
            };
            _copyButton.FlatAppearance.BorderSize = 0;
            _copyButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(241, 245, 249);
            _copyButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(226, 232, 240);
            _copyButton.Click += CopyButton_Click;

            _clearButton = new Button
            {
                Text = "\u6e05\u7a7a\u65e5\u5fd7",
                Width = 86,
                Height = 28,
                Margin = new Padding(0),
                FlatStyle = FlatStyle.Flat,
                UseVisualStyleBackColor = false,
                BackColor = Color.White,
                ForeColor = Color.FromArgb(190, 24, 93),
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point)
            };
            _clearButton.FlatAppearance.BorderSize = 0;
            _clearButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(255, 241, 242);
            _clearButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(255, 228, 230);
            _clearButton.Click += ClearButton_Click;

            _headerLabel = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.FromArgb(31, 41, 55),
                Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold, GraphicsUnit.Point),
                AutoEllipsis = true
            };

            _logGrid = BuildLogGrid();
            _messageColumn = _logGrid.Columns[3] as DataGridViewTextBoxColumn;
            _levelFont = new Font("Consolas", 9F, FontStyle.Bold, GraphicsUnit.Point);
            _logGrid.CellFormatting += LogGrid_CellFormatting;
            _logGrid.CellValueNeeded += LogGrid_CellValueNeeded;
            _logGrid.CellDoubleClick += LogGrid_CellDoubleClick;
            _logGrid.CellToolTipTextNeeded += LogGrid_CellToolTipTextNeeded;

            _actionPanel.Controls.Add(_searchTextBox);
            _actionPanel.Controls.Add(_filterButton);
            _actionPanel.Controls.Add(_copyButton);
            _actionPanel.Controls.Add(_clearButton);
            _headerPanel.Controls.Add(_headerLabel);
            _headerPanel.Controls.Add(_actionPanel);

            Controls.Add(_logGrid);
            Controls.Add(_headerPanel);

            Header = _header;
            UpdateFilterUi();
            UpdateSearchUi();
            ApplyGridRenderMode();
            ApplyTheme();
            AttachLogger(new LogStore());
        }

        /// <summary>
        /// 获取或设置日志面板主题。
        /// </summary>
        public LogPanelTheme Theme
        {
            get { return _theme; }
            set
            {
                if (!Enum.IsDefined(typeof(LogPanelTheme), value))
                {
                    throw new ArgumentOutOfRangeException(nameof(value));
                }

                if (_theme == value)
                {
                    return;
                }

                _theme = value;
                ApplyTheme();
            }
        }

        private void ApplyTheme()
        {
            bool industrial = _theme == LogPanelTheme.Industrial;
            Color surface = industrial ? Color.FromArgb(31, 37, 43) : Color.White;
            Color text = industrial ? Color.FromArgb(229, 231, 235) : Color.FromArgb(15, 23, 42);
            Color muted = industrial ? Color.FromArgb(148, 163, 184) : Color.FromArgb(107, 114, 128);
            Color selected = industrial ? Color.FromArgb(55, 65, 81) : Color.FromArgb(239, 246, 255);

            BackColor = surface;
            ForeColor = text;
            _headerPanel.BackColor = industrial ? Color.FromArgb(24, 29, 34) : Color.Transparent;
            _actionPanel.BackColor = _headerPanel.BackColor;
            _headerLabel.ForeColor = text;
            _searchTextBox.BackColor = industrial ? Color.FromArgb(41, 48, 55) : Color.White;
            _searchTextBox.ForeColor = text;
            _filterButton.BackColor = surface;
            _filterButton.ForeColor = industrial ? Color.FromArgb(56, 189, 248) : Color.FromArgb(37, 99, 235);
            _copyButton.BackColor = surface;
            _copyButton.ForeColor = text;
            _clearButton.BackColor = surface;
            _clearButton.ForeColor = industrial ? Color.FromArgb(251, 113, 133) : Color.FromArgb(190, 24, 93);
            _filterButton.FlatAppearance.MouseOverBackColor = industrial ? Color.FromArgb(41, 52, 62) : Color.FromArgb(239, 246, 255);
            _filterButton.FlatAppearance.MouseDownBackColor = industrial ? Color.FromArgb(55, 65, 81) : Color.FromArgb(219, 234, 254);
            _copyButton.FlatAppearance.MouseOverBackColor = industrial ? Color.FromArgb(41, 52, 62) : Color.FromArgb(241, 245, 249);
            _copyButton.FlatAppearance.MouseDownBackColor = industrial ? Color.FromArgb(55, 65, 81) : Color.FromArgb(226, 232, 240);
            _clearButton.FlatAppearance.MouseOverBackColor = industrial ? Color.FromArgb(69, 35, 43) : Color.FromArgb(255, 241, 242);
            _clearButton.FlatAppearance.MouseDownBackColor = industrial ? Color.FromArgb(88, 43, 53) : Color.FromArgb(255, 228, 230);
            _filterMenu.BackColor = industrial ? Color.FromArgb(41, 48, 55) : Color.White;
            _filterMenu.ForeColor = text;
            foreach (ToolStripItem item in _filterMenu.Items)
            {
                item.BackColor = _filterMenu.BackColor;
                item.ForeColor = text;
            }

            _logGrid.BackgroundColor = surface;
            _logGrid.GridColor = industrial ? Color.FromArgb(55, 65, 81) : Color.FromArgb(229, 231, 235);
            _logGrid.DefaultCellStyle.BackColor = surface;
            _logGrid.DefaultCellStyle.ForeColor = text;
            _logGrid.DefaultCellStyle.SelectionBackColor = selected;
            _logGrid.DefaultCellStyle.SelectionForeColor = text;
            _logGrid.RowsDefaultCellStyle = _logGrid.DefaultCellStyle;
            _logGrid.ColumnHeadersDefaultCellStyle.BackColor = surface;
            _logGrid.ColumnHeadersDefaultCellStyle.ForeColor = text;
            _messageColumn.DefaultCellStyle = new DataGridViewCellStyle(_logGrid.DefaultCellStyle)
            {
                WrapMode = _highThroughputMode ? DataGridViewTriState.False : DataGridViewTriState.True,
                Alignment = DataGridViewContentAlignment.TopLeft
            };
            _logGrid.Invalidate();
        }

        [Category("Appearance")]
        [DefaultValue("\u8fd0\u884c\u65e5\u5fd7")]
        public string Header
        {
            get { return _header; }
            set
            {
                _header = value ?? string.Empty;
                _headerLabel.Text = _header;
            }
        }

        [Category("Behavior")]
        [DefaultValue("")]
        public string SearchText
        {
            get { return _searchText; }
            set
            {
                ExecuteOnUiThread(() =>
                {
                    string nextText = value ?? string.Empty;
                    if (string.Equals(_searchText, nextText, StringComparison.Ordinal))
                    {
                        return;
                    }

                    _searchText = nextText;
                    UpdateSearchUi();
                    ScheduleSearchRefresh();
                });
            }
        }

        [Category("Behavior")]
        [DefaultValue(false)]
        public bool SearchBoxVisible
        {
            get { return _searchBoxVisible; }
            set
            {
                ExecuteOnUiThread(() =>
                {
                    if (_searchBoxVisible == value)
                    {
                        return;
                    }

                    _searchBoxVisible = value;
                    UpdateSearchUi();

                    if (_searchBoxVisible)
                    {
                        FocusSearchTextBox();
                    }
                });
            }
        }

        [Category("Behavior")]
        [DefaultValue(true)]
        public bool AutoScrollToEnd
        {
            get { return _autoScrollToEnd; }
            set { _autoScrollToEnd = value; }
        }

        [Category("Behavior")]
        [DefaultValue(true)]
        public bool HighThroughputMode
        {
            get { return _highThroughputMode; }
            set
            {
                ExecuteOnUiThread(() =>
                {
                    if (_highThroughputMode == value)
                    {
                        return;
                    }

                    _highThroughputMode = value;
                    ApplyGridRenderMode();
                    ScheduleRefresh();
                });
            }
        }

        [Category("Behavior")]
        [DefaultValue(500)]
        public int MaxLogEntries
        {
            get { return _maxLogEntries; }
            set
            {
                ExecuteOnUiThread(() =>
                {
                    _maxLogEntries = Math.Max(1, value);

                    if (_currentViewSource != null)
                    {
                        _currentViewSource.MaxEntries = _maxLogEntries;
                    }

                    ScheduleRefresh();
                });
            }
        }

        [Category("Behavior")]
        [DefaultValue(DefaultLevelFilter)]
        public LogLevelFilter LevelFilter
        {
            get { return _levelFilter; }
            set
            {
                ExecuteOnUiThread(() =>
                {
                    if (_levelFilter == value)
                    {
                        return;
                    }

                    _levelFilter = value;
                    UpdateFilterUi();
                    ScheduleRefresh();
                });
            }
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public ILoggerOutput Logger
        {
            get { return _currentLogger; }
            set { ExecuteOnUiThread(() => AttachLogger(value)); }
        }

        [Browsable(false)]
        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public LogStore LogStore
        {
            get { return _currentViewSource as LogStore; }
        }

        public void Trace(string message)
        {
            ExecuteOnUiThread(() => _currentLogger?.Trace(message));
        }

        public void Debug(string message)
        {
            ExecuteOnUiThread(() => _currentLogger?.Debug(message));
        }

        public void Info(string message)
        {
            ExecuteOnUiThread(() => _currentLogger?.Info(message));
        }

        public void Success(string message)
        {
            ExecuteOnUiThread(() => _currentLogger?.Success(message));
        }

        public void Warning(string message)
        {
            ExecuteOnUiThread(() => _currentLogger?.Warning(message));
        }

        public void Error(string message)
        {
            ExecuteOnUiThread(() => _currentLogger?.Error(message));
        }

        public void Fatal(string message)
        {
            ExecuteOnUiThread(() => _currentLogger?.Fatal(message));
        }

        public void AddLog(LogLevel level, string message)
        {
            ExecuteOnUiThread(() => _currentLogger?.AddLog(level, message));
        }

        public void AddLogs(IEnumerable<LogEntry> entries)
        {
            List<LogEntry> entryBatch = SnapshotEntries(entries);
            if (entryBatch.Count == 0)
            {
                return;
            }

            ExecuteOnUiThread(() => _currentLogger?.AddLogs(entryBatch));
        }

        public void ClearLogs()
        {
            ExecuteOnUiThread(() =>
            {
                _clearAnchorEntry = GetLatestSourceEntry();
                ScheduleRefresh();
            });
        }

        public void CopyLogs()
        {
            ExecuteOnUiThread(() =>
            {
                string copyText = BuildCopyText();
                if (string.IsNullOrEmpty(copyText))
                {
                    return;
                }

                Clipboard.SetText(copyText);
            });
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

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);

            if (_refreshPending || GetCurrentEntryCount() > 0)
            {
                _refreshPending = false;
                ScheduleRefresh();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_currentViewSource != null)
                {
                    _currentViewSource.Entries.CollectionChanged -= Logs_CollectionChanged;
                }

                _searchTextBox.TextChanged -= SearchTextBox_TextChanged;
                _searchRefreshTimer.Tick -= SearchRefreshTimer_Tick;
                _searchRefreshTimer.Stop();
                _filterMenuCloseTimer.Tick -= FilterMenuCloseTimer_Tick;
                _filterMenuCloseTimer.Stop();
                _filterMenu.MouseEnter -= FilterSurface_MouseEnter;
                _filterMenu.MouseLeave -= FilterSurface_MouseLeave;
                _filterMenu.Opened -= FilterMenu_Opened;
                _filterMenu.Closed -= FilterMenu_Closed;
                _filterButton.Click -= FilterButton_Click;
                _filterButton.MouseEnter -= FilterSurface_MouseEnter;
                _filterButton.MouseLeave -= FilterSurface_MouseLeave;
                _copyButton.Click -= CopyButton_Click;
                _clearButton.Click -= ClearButton_Click;
                _logGrid.CellFormatting -= LogGrid_CellFormatting;
                _logGrid.CellValueNeeded -= LogGrid_CellValueNeeded;
                _logGrid.CellDoubleClick -= LogGrid_CellDoubleClick;
                _logGrid.CellToolTipTextNeeded -= LogGrid_CellToolTipTextNeeded;
                foreach (ToolStripMenuItem item in _filterMenuItems.Values)
                {
                    item.Click -= FilterMenuItem_Click;
                }
                _filterMenu.Dispose();
                _searchRefreshTimer.Dispose();
                _filterMenuCloseTimer.Dispose();
                _levelFont.Dispose();
                _searchTextBox.Font.Dispose();
                _headerLabel.Font.Dispose();
            }

            base.Dispose(disposing);
        }

        private static LogGridView BuildLogGrid()
        {
            LogGridView grid = new LogGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToOrderColumns = false,
                AllowUserToResizeRows = false,
                AllowUserToResizeColumns = false,
                RowHeadersVisible = false,
                MultiSelect = false,
                ClipboardCopyMode = DataGridViewClipboardCopyMode.Disable,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                GridColor = Color.FromArgb(229, 231, 235),
                CellBorderStyle = DataGridViewCellBorderStyle.None,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                EnableHeadersVisualStyles = false,
                ColumnHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                VirtualMode = true,
                EditMode = DataGridViewEditMode.EditProgrammatically,
                ScrollBars = ScrollBars.Vertical,
                StandardTab = true
            };

            grid.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.White,
                ForeColor = Color.FromArgb(15, 23, 42),
                SelectionBackColor = Color.FromArgb(239, 246, 255),
                SelectionForeColor = Color.FromArgb(15, 23, 42),
                Font = new Font("Consolas", 9F, FontStyle.Regular, GraphicsUnit.Point),
                WrapMode = DataGridViewTriState.False,
                Padding = new Padding(0, 2, 0, 2)
            };

            grid.RowsDefaultCellStyle = grid.DefaultCellStyle;
            grid.RowTemplate.Height = 24;
            grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders;

            DataGridViewTextBoxColumn levelBarColumn = new DataGridViewTextBoxColumn
            {
                Name = "LevelBar",
                Width = 5,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                ReadOnly = true,
                Resizable = DataGridViewTriState.False
            };

            DataGridViewTextBoxColumn timestampColumn = new DataGridViewTextBoxColumn
            {
                Name = "Timestamp",
                Width = 92,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                ReadOnly = true,
                Resizable = DataGridViewTriState.False
            };

            DataGridViewTextBoxColumn levelColumn = new DataGridViewTextBoxColumn
            {
                Name = "Level",
                Width = 72,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                ReadOnly = true,
                Resizable = DataGridViewTriState.False
            };

            DataGridViewTextBoxColumn messageColumn = new DataGridViewTextBoxColumn
            {
                Name = "Message",
                AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                ReadOnly = true,
                Resizable = DataGridViewTriState.False,
                MinimumWidth = 120
            };
            messageColumn.DefaultCellStyle = new DataGridViewCellStyle(grid.DefaultCellStyle)
            {
                WrapMode = DataGridViewTriState.True,
                Alignment = DataGridViewContentAlignment.TopLeft
            };

            grid.Columns.Add(levelBarColumn);
            grid.Columns.Add(timestampColumn);
            grid.Columns.Add(levelColumn);
            grid.Columns.Add(messageColumn);
            grid.ClearSelection();

            return grid;
        }

        private ContextMenuStrip BuildFilterMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip
            {
                ShowImageMargin = false,
                ShowCheckMargin = true,
                AutoClose = false
            };

            ToolStripMenuItem selectAllItem = new ToolStripMenuItem("全选");
            selectAllItem.Text = "全选";
            selectAllItem.Click += SelectAllFilterMenuItem_Click;
            menu.Items.Add(selectAllItem);

            ToolStripMenuItem clearAllItem = new ToolStripMenuItem("全不选");
            clearAllItem.Text = "全不选";
            clearAllItem.Click += ClearAllFilterMenuItem_Click;
            menu.Items.Add(clearAllItem);

            ToolStripMenuItem defaultItem = new ToolStripMenuItem("默认");
            defaultItem.Text = "默认";
            defaultItem.Click += DefaultFilterMenuItem_Click;
            menu.Items.Add(defaultItem);

            menu.Items.Add(new ToolStripSeparator());

            foreach (LogLevel level in FilterLevels)
            {
                ToolStripMenuItem item = new ToolStripMenuItem(GetLevelDisplayText(level))
                {
                    CheckOnClick = true,
                    Checked = true,
                    Tag = level
                };
                item.Click += FilterMenuItem_Click;
                _filterMenuItems[level] = item;
                menu.Items.Add(item);
            }

            return menu;
        }

        private void LogGrid_CellValueNeeded(object sender, DataGridViewCellValueEventArgs e)
        {
            LogEntry entry = GetVisibleEntry(e.RowIndex);
            if (entry == null)
            {
                return;
            }

            if (e.ColumnIndex == 0)
            {
                e.Value = string.Empty;
                return;
            }

            if (e.ColumnIndex == 1)
            {
                e.Value = entry.Timestamp.ToString("HH:mm:ss.fff");
                return;
            }

            if (e.ColumnIndex == 2)
            {
                e.Value = entry.LevelText;
                return;
            }

            e.Value = NormalizeDisplayMessage(entry.Message);
        }

        private void LogGrid_CellToolTipTextNeeded(object sender, DataGridViewCellToolTipTextNeededEventArgs e)
        {
            if (e.ColumnIndex != 3)
            {
                return;
            }

            LogEntry entry = GetVisibleEntry(e.RowIndex);
            if (entry == null)
            {
                return;
            }

            e.ToolTipText = FormatEntryTooltipText(entry);
        }

        private void LogGrid_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0)
            {
                return;
            }

            LogEntry entry = GetVisibleEntry(e.RowIndex);
            if (entry == null)
            {
                return;
            }

            using (CellContentDialog dialog = new CellContentDialog(entry, _theme))
            {
                Form owner = FindForm();
                if (owner != null)
                {
                    dialog.StartPosition = FormStartPosition.CenterParent;
                    dialog.ShowDialog(owner);
                    return;
                }

                dialog.StartPosition = FormStartPosition.CenterScreen;
                dialog.ShowDialog();
            }
        }

        private void LogGrid_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            LogEntry entry = GetVisibleEntry(e.RowIndex);
            if (entry == null)
            {
                return;
            }

            bool industrial = _theme == LogPanelTheme.Industrial;
            e.CellStyle.BackColor = industrial ? Color.FromArgb(23, 28, 33) : Color.White;
            e.CellStyle.SelectionBackColor = industrial
                ? Color.FromArgb(55, 65, 81)
                : Color.FromArgb(239, 246, 255);

            if (e.ColumnIndex == 0)
            {
                e.CellStyle.BackColor = GetLevelColor(entry.Level);
                e.CellStyle.SelectionBackColor = e.CellStyle.BackColor;
                e.CellStyle.ForeColor = e.CellStyle.BackColor;
                e.CellStyle.SelectionForeColor = e.CellStyle.BackColor;
                e.CellStyle.Font = _logGrid.DefaultCellStyle.Font;
                e.CellStyle.WrapMode = DataGridViewTriState.False;
                return;
            }

            if (e.ColumnIndex == 1)
            {
                e.CellStyle.ForeColor = industrial
                    ? Color.FromArgb(148, 163, 184)
                    : Color.FromArgb(156, 163, 175);
                e.CellStyle.SelectionForeColor = e.CellStyle.ForeColor;
                e.CellStyle.Font = _logGrid.DefaultCellStyle.Font;
                e.CellStyle.WrapMode = DataGridViewTriState.False;
            }
            else if (e.ColumnIndex == 2)
            {
                e.CellStyle.ForeColor = GetLevelColor(entry.Level);
                e.CellStyle.SelectionForeColor = e.CellStyle.ForeColor;
                e.CellStyle.Font = _levelFont;
                e.CellStyle.WrapMode = DataGridViewTriState.False;
            }
            else
            {
                e.CellStyle.ForeColor = industrial
                    ? Color.FromArgb(229, 231, 235)
                    : Color.FromArgb(15, 23, 42);
                e.CellStyle.SelectionForeColor = e.CellStyle.ForeColor;
                e.CellStyle.Font = _logGrid.DefaultCellStyle.Font;
                e.CellStyle.WrapMode = _highThroughputMode
                    ? DataGridViewTriState.False
                    : DataGridViewTriState.True;
                e.CellStyle.Alignment = DataGridViewContentAlignment.TopLeft;
            }
        }

        private void Logs_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            ScheduleRefresh();
        }

        private void ScheduleRefresh()
        {
            if (IsDisposed || Disposing)
            {
                return;
            }

            Interlocked.Increment(ref _refreshVersion);

            if (!IsHandleCreated)
            {
                _refreshPending = true;
                return;
            }

            StartRefreshWorker();
        }

        private void StartRefreshWorker()
        {
            if (Interlocked.CompareExchange(ref _refreshWorkerRunning, 1, 0) != 0)
            {
                return;
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    RunRefreshWorker();
                }
                finally
                {
                    Interlocked.Exchange(ref _refreshWorkerRunning, 0);

                    if (!IsDisposed &&
                        !Disposing &&
                        IsHandleCreated &&
                        Volatile.Read(ref _appliedRefreshVersion) != Volatile.Read(ref _refreshVersion))
                    {
                        StartRefreshWorker();
                    }
                }
            });
        }

        private void RunRefreshWorker()
        {
            while (!IsDisposed && !Disposing)
            {
                int requestedVersion = WaitForRefreshCoalescing(Volatile.Read(ref _refreshVersion));
                IList<LogEntry> visibleEntries = SnapshotCurrentEntries();
                int latestVersion = Volatile.Read(ref _refreshVersion);

                if (IsDisposed || Disposing)
                {
                    return;
                }

                if (requestedVersion != latestVersion)
                {
                    continue;
                }

                try
                {
                    BeginInvoke(new Action(() => ApplyVisibleEntries(visibleEntries, requestedVersion)));
                }
                catch (ObjectDisposedException)
                {
                    _refreshPending = true;
                    return;
                }
                catch (InvalidOperationException)
                {
                    _refreshPending = true;
                    return;
                }

                if (requestedVersion == Volatile.Read(ref _refreshVersion))
                {
                    return;
                }
            }
        }

        private void ApplyVisibleEntries(IList<LogEntry> visibleEntries, int refreshVersion)
        {
            if (IsDisposed || Disposing || !IsHandleCreated)
            {
                _refreshPending = true;
                return;
            }

            int latestVersion = Volatile.Read(ref _refreshVersion);
            if (refreshVersion != latestVersion ||
                refreshVersion < Volatile.Read(ref _appliedRefreshVersion))
            {
                return;
            }

            _refreshPending = false;
            Volatile.Write(ref _appliedRefreshVersion, refreshVersion);
            _visibleEntries = visibleEntries ?? Array.Empty<LogEntry>();
            _logGrid.RowCount = _visibleEntries.Count;
            _logGrid.Invalidate();

            if (AutoScrollToEnd)
            {
                ScrollToEnd();
            }
        }

        private void AttachLogger(ILoggerOutput logger)
        {
            ILoggerOutput nextLogger = logger ?? new LogStore();
            ILogViewSource nextViewSource = nextLogger as ILogViewSource;
            if (nextViewSource == null)
            {
                throw new InvalidOperationException("The bound logger must implement ILogViewSource.");
            }

            if (ReferenceEquals(_currentLogger, nextLogger))
            {
                _currentViewSource.MaxEntries = _maxLogEntries;
                ScheduleRefresh();
                return;
            }

            if (_currentViewSource != null)
            {
                _currentViewSource.Entries.CollectionChanged -= Logs_CollectionChanged;
            }

            _currentLogger = nextLogger;
            _currentViewSource = nextViewSource;
            _currentViewSource.MaxEntries = _maxLogEntries;
            _currentViewSource.Entries.CollectionChanged += Logs_CollectionChanged;
            _clearAnchorEntry = null;

            ScheduleRefresh();
        }

        private void ScrollToEnd()
        {
            if (_logGrid.RowCount == 0)
            {
                return;
            }

            try
            {
                _logGrid.FirstDisplayedScrollingRowIndex = _logGrid.RowCount - 1;
            }
            catch (InvalidOperationException)
            {
            }
            catch (ArgumentOutOfRangeException)
            {
            }
        }

        private void FilterButton_Click(object sender, EventArgs e)
        {
            if (_filterMenu == null)
            {
                return;
            }

            UpdateFilterUi();

            if (_filterMenu.Visible)
            {
                _filterMenu.Close();
                return;
            }

            Point location = _filterButton.PointToScreen(new Point(0, _filterButton.Height));
            _filterMenu.Show(location);
            UpdateFilterMenuCloseWatch();
        }

        private void SelectAllFilterMenuItem_Click(object sender, EventArgs e)
        {
            ResetLevelFilter();
        }

        private void ClearAllFilterMenuItem_Click(object sender, EventArgs e)
        {
            LevelFilter = LogLevelFilter.None;
        }

        private void DefaultFilterMenuItem_Click(object sender, EventArgs e)
        {
            LevelFilter = DefaultLevelFilter;
        }

        private void FilterMenuItem_Click(object sender, EventArgs e)
        {
            if (_updatingFilterMenu)
            {
                return;
            }

            ToolStripMenuItem item = sender as ToolStripMenuItem;
            if (item == null || !(item.Tag is LogLevel))
            {
                return;
            }

            LogLevel level = (LogLevel)item.Tag;
            SetLevelVisible(level, item.Checked);
        }

        private void FilterMenu_Opened(object sender, EventArgs e)
        {
            UpdateFilterUi();
            UpdateFilterMenuCloseWatch();
        }

        private void FilterMenu_Closed(object sender, ToolStripDropDownClosedEventArgs e)
        {
            _filterMenuCloseTimer.Stop();
        }

        private void FilterSurface_MouseEnter(object sender, EventArgs e)
        {
            _filterMenuCloseTimer.Stop();
        }

        private void FilterSurface_MouseLeave(object sender, EventArgs e)
        {
            UpdateFilterMenuCloseWatch();
        }

        private void FilterMenuCloseTimer_Tick(object sender, EventArgs e)
        {
            if (_filterMenu == null || !_filterMenu.Visible)
            {
                _filterMenuCloseTimer.Stop();
                return;
            }

            if (IsPointerOverFilterSurface())
            {
                _filterMenuCloseTimer.Stop();
                return;
            }

            _filterMenuCloseTimer.Stop();
            _filterMenu.Close();
        }

        private void SearchTextBox_TextChanged(object sender, EventArgs e)
        {
            if (_updatingSearchText)
            {
                return;
            }

            SearchText = _searchTextBox.Text;
        }

        private void SearchRefreshTimer_Tick(object sender, EventArgs e)
        {
            _searchRefreshTimer.Stop();
            ScheduleRefresh();
        }

        private void ClearButton_Click(object sender, EventArgs e)
        {
            ClearLogs();
        }

        private void CopyButton_Click(object sender, EventArgs e)
        {
            CopyLogs();
        }

        private void ExecuteOnUiThread(Action action)
        {
            if (IsDisposed || Disposing)
            {
                return;
            }

            if (!IsHandleCreated)
            {
                action();
                return;
            }

            if (InvokeRequired)
            {
                try
                {
                    BeginInvoke(action);
                }
                catch (ObjectDisposedException)
                {
                }
                catch (InvalidOperationException)
                {
                }

                return;
            }

            action();
        }

        private int GetCurrentEntryCount()
        {
            if (_currentViewSource == null)
            {
                return 0;
            }

            lock (_currentViewSource.SyncRoot)
            {
                return GetVisibleEntryCount();
            }
        }

        private IList<LogEntry> SnapshotCurrentEntries()
        {
            ILogViewSource viewSource = _currentViewSource;
            if (viewSource == null)
            {
                return Array.Empty<LogEntry>();
            }

            LogEntry clearAnchorEntry = _clearAnchorEntry;
            LogLevelFilter levelFilter = _levelFilter;
            string searchText = NormalizeSearchText(_searchText);

            lock (viewSource.SyncRoot)
            {
                int startIndex = GetVisibleStartIndex(viewSource, clearAnchorEntry);
                int visibleCount = viewSource.Entries.Count - startIndex;
                if (visibleCount <= 0)
                {
                    return Array.Empty<LogEntry>();
                }

                List<LogEntry> snapshot = new List<LogEntry>(visibleCount);
                for (int index = startIndex; index < viewSource.Entries.Count; index++)
                {
                    LogEntry entry = viewSource.Entries[index];
                    if (ShouldDisplayEntry(entry, levelFilter, searchText))
                    {
                        snapshot.Add(entry);
                    }
                }

                return snapshot;
            }
        }

        private int GetVisibleEntryCount()
        {
            ILogViewSource viewSource = _currentViewSource;
            if (viewSource == null)
            {
                return 0;
            }

            LogEntry clearAnchorEntry = _clearAnchorEntry;
            LogLevelFilter levelFilter = _levelFilter;
            string searchText = NormalizeSearchText(_searchText);
            int startIndex = GetVisibleStartIndex(viewSource, clearAnchorEntry);
            int visibleCount = 0;
            for (int index = startIndex; index < viewSource.Entries.Count; index++)
            {
                if (ShouldDisplayEntry(viewSource.Entries[index], levelFilter, searchText))
                {
                    visibleCount++;
                }
            }

            return visibleCount;
        }

        private static int GetVisibleStartIndex(ILogViewSource viewSource, LogEntry clearAnchorEntry)
        {
            if (clearAnchorEntry == null || viewSource == null)
            {
                return 0;
            }

            for (int index = viewSource.Entries.Count - 1; index >= 0; index--)
            {
                if (ReferenceEquals(viewSource.Entries[index], clearAnchorEntry))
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

        private LogEntry GetVisibleEntry(int rowIndex)
        {
            if (rowIndex < 0 || rowIndex >= _visibleEntries.Count)
            {
                return null;
            }

            return _visibleEntries[rowIndex];
        }

        private void ScheduleSearchRefresh()
        {
            if (IsDisposed || Disposing)
            {
                return;
            }

            if (!IsHandleCreated)
            {
                _refreshPending = true;
                return;
            }

            _searchRefreshTimer.Stop();
            _searchRefreshTimer.Start();
        }

        private static bool ShouldDisplayEntry(LogEntry entry, LogLevelFilter levelFilter, string searchText)
        {
            return entry != null && levelFilter.Includes(entry.Level) && MatchesSearch(entry, searchText);
        }

        private static bool MatchesSearch(LogEntry entry, string searchText)
        {
            if (string.IsNullOrEmpty(searchText))
            {
                return true;
            }

            return ContainsIgnoreCase(entry.LevelText, searchText) ||
                   ContainsIgnoreCase(entry.Message, searchText) ||
                   ContainsIgnoreCase(entry.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff"), searchText);
        }

        private void UpdateFilterUi()
        {
            if (_filterButton != null)
            {
                _filterButton.Text = GetFilterButtonText();
            }

            if (_filterMenuItems.Count == 0)
            {
                return;
            }

            _updatingFilterMenu = true;
            try
            {
                foreach (LogLevel level in FilterLevels)
                {
                    ToolStripMenuItem item;
                    if (_filterMenuItems.TryGetValue(level, out item))
                    {
                        item.Checked = IsLevelVisible(level);
                    }
                }
            }
            finally
            {
                _updatingFilterMenu = false;
            }
        }

        private void UpdateSearchUi()
        {
            if (_searchTextBox == null)
            {
                return;
            }

            if (!string.Equals(_searchTextBox.Text, _searchText, StringComparison.Ordinal))
            {
                _updatingSearchText = true;
                try
                {
                    _searchTextBox.Text = _searchText;
                }
                finally
                {
                    _updatingSearchText = false;
                }
            }

            _searchTextBox.Visible = _searchBoxVisible;
        }

        private void UpdateFilterMenuCloseWatch()
        {
            if (_filterMenuCloseTimer == null)
            {
                return;
            }

            if (_filterMenu == null || !_filterMenu.Visible)
            {
                _filterMenuCloseTimer.Stop();
                return;
            }

            if (IsPointerOverFilterSurface())
            {
                _filterMenuCloseTimer.Stop();
                return;
            }

            _filterMenuCloseTimer.Stop();
            _filterMenuCloseTimer.Start();
        }

        private bool IsPointerOverFilterSurface()
        {
            if (_filterButton != null && !_filterButton.IsDisposed && _filterButton.IsHandleCreated)
            {
                Rectangle buttonBounds = _filterButton.RectangleToScreen(_filterButton.ClientRectangle);
                if (buttonBounds.Contains(Cursor.Position))
                {
                    return true;
                }
            }

            if (_filterMenu != null && _filterMenu.Visible)
            {
                Point menuLocation = _filterMenu.PointToScreen(Point.Empty);
                Rectangle menuBounds = new Rectangle(menuLocation, _filterMenu.Size);
                if (menuBounds.Contains(Cursor.Position))
                {
                    return true;
                }
            }

            return false;
        }

        private string GetFilterButtonText()
        {
            int selectedCount = GetSelectedLevelCount();
            if (selectedCount == FilterLevels.Length)
            {
                return "\u7b5b\u9009(\u5168\u90e8)";
            }

            if (selectedCount == 0)
            {
                return "\u7b5b\u9009(\u65e0)";
            }

            return string.Format("\u7b5b\u9009({0}/{1})", selectedCount, FilterLevels.Length);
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

        private static List<LogEntry> SnapshotEntries(IEnumerable<LogEntry> entries)
        {
            List<LogEntry> snapshot = new List<LogEntry>();
            if (entries == null)
            {
                return snapshot;
            }

            foreach (LogEntry entry in entries)
            {
                if (entry != null)
                {
                    snapshot.Add(entry);
                }
            }

            return snapshot;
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

        private void ApplyGridRenderMode()
        {
            if (_logGrid == null)
            {
                return;
            }

            if (_highThroughputMode)
            {
                _logGrid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
                _logGrid.RowTemplate.Height = 22;
                _logGrid.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
                _logGrid.RowsDefaultCellStyle.WrapMode = DataGridViewTriState.False;
            }
            else
            {
                _logGrid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCellsExceptHeaders;
                _logGrid.RowTemplate.Height = 24;
                _logGrid.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
                _logGrid.RowsDefaultCellStyle.WrapMode = DataGridViewTriState.False;
            }

            if (_messageColumn != null)
            {
                _messageColumn.DefaultCellStyle = new DataGridViewCellStyle(_logGrid.DefaultCellStyle)
                {
                    WrapMode = _highThroughputMode
                        ? DataGridViewTriState.False
                        : DataGridViewTriState.True,
                    Alignment = DataGridViewContentAlignment.TopLeft
                };
            }
        }

        private int WaitForRefreshCoalescing(int requestedVersion)
        {
            if (!_highThroughputMode)
            {
                return requestedVersion;
            }

            int stableVersion = requestedVersion;
            while (!IsDisposed && !Disposing)
            {
                Thread.Sleep(HighThroughputRefreshCoalesceMilliseconds);
                int latestVersion = Volatile.Read(ref _refreshVersion);
                if (latestVersion == stableVersion)
                {
                    return stableVersion;
                }

                stableVersion = latestVersion;
            }

            return stableVersion;
        }

        private void FocusSearchTextBox()
        {
            if (_searchTextBox == null || !_searchTextBox.Visible)
            {
                return;
            }

            _searchTextBox.Focus();
            _searchTextBox.SelectAll();
        }

        private string NormalizeDisplayMessage(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return string.Empty;
            }

            string normalized = message.Replace("\r\n", "\n").Replace('\r', '\n');
            normalized = _highThroughputMode
                ? normalized.Replace("\n", " | ")
                : normalized.Replace("\n", Environment.NewLine);
            normalized = normalized.Replace("\t", "    ");
            return normalized;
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

        private static string FormatEntryTooltipText(LogEntry entry)
        {
            if (entry == null)
            {
                return string.Empty;
            }

            return string.Format(
                "{0:yyyy-MM-dd HH:mm:ss.fff} [{1}] {2}",
                entry.Timestamp,
                entry.LevelText,
                NormalizeTooltipMessage(entry.Message));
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

        private static string NormalizeTooltipMessage(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return string.Empty;
            }

            return message.Replace("\r\n", "\n")
                          .Replace("\r", "\n")
                          .Replace("\n", Environment.NewLine);
        }

        private sealed class CellContentDialog : Form
        {
            public CellContentDialog(LogEntry entry, LogPanelTheme theme)
            {
                bool industrial = theme == LogPanelTheme.Industrial;
                Color surface = industrial ? Color.FromArgb(31, 37, 43) : Color.White;
                Color text = industrial ? Color.FromArgb(229, 231, 235) : Color.FromArgb(15, 23, 42);

                Text = "日志详情";
                StartPosition = FormStartPosition.CenterParent;
                MinimumSize = new Size(640, 420);
                ClientSize = new Size(820, 560);
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular, GraphicsUnit.Point);
                BackColor = surface;
                FormBorderStyle = FormBorderStyle.SizableToolWindow;
                MaximizeBox = false;
                MinimizeBox = false;
                ShowIcon = false;
                ShowInTaskbar = false;

                Label timestampLabel = new Label
                {
                    Dock = DockStyle.Top,
                    Height = 24,
                    Padding = new Padding(12, 0, 12, 0),
                    Text = string.Format("时间: {0:yyyy-MM-dd HH:mm:ss.fff}", entry.Timestamp),
                    ForeColor = industrial ? Color.FromArgb(148, 163, 184) : Color.FromArgb(55, 65, 81),
                    BackColor = surface
                };

                Label levelLabel = new Label
                {
                    Dock = DockStyle.Top,
                    Height = 24,
                    Padding = new Padding(12, 0, 12, 0),
                    Text = "等级: " + (entry.LevelText ?? string.Empty),
                    ForeColor = GetLevelColor(entry.Level)
                };

                RichTextBox contentTextBox = new RichTextBox
                {
                    Dock = DockStyle.Fill,
                    BorderStyle = BorderStyle.FixedSingle,
                    ReadOnly = true,
                    Multiline = true,
                    ScrollBars = RichTextBoxScrollBars.Both,
                    WordWrap = false,
                    Font = new Font("Consolas", 9F, FontStyle.Regular, GraphicsUnit.Point),
                    BackColor = industrial ? Color.FromArgb(23, 28, 33) : Color.White,
                    ForeColor = text,
                    SelectionBackColor = Color.FromArgb(37, 99, 235),
                    SelectionColor = Color.White,
                    HideSelection = false,
                    Text = NormalizeTooltipMessage(entry.Message)
                };

                Button closeButton = new Button
                {
                    Text = "关闭",
                    Width = 88,
                    Height = 30,
                    Anchor = AnchorStyles.Right | AnchorStyles.Bottom,
                    DialogResult = DialogResult.OK,
                    FlatStyle = industrial ? FlatStyle.Flat : FlatStyle.System,
                    UseVisualStyleBackColor = !industrial,
                    BackColor = surface,
                    ForeColor = text
                };
                if (industrial)
                {
                    closeButton.FlatAppearance.BorderColor = Color.FromArgb(70, 81, 91);
                    closeButton.FlatAppearance.MouseOverBackColor = Color.FromArgb(41, 52, 62);
                    closeButton.FlatAppearance.MouseDownBackColor = Color.FromArgb(55, 65, 81);
                }

                Panel bottomPanel = new Panel
                {
                    Dock = DockStyle.Bottom,
                    Height = 48,
                    Padding = new Padding(0, 8, 12, 8),
                    BackColor = surface
                };
                bottomPanel.Controls.Add(closeButton);

                closeButton.Location = new Point(bottomPanel.Width - closeButton.Width - 12, 8);
                closeButton.Click += delegate { Close(); };
                bottomPanel.Resize += delegate
                {
                    closeButton.Location = new Point(
                        Math.Max(12, bottomPanel.ClientSize.Width - closeButton.Width - 12),
                        8);
                };

                AcceptButton = closeButton;
                CancelButton = closeButton;

                Controls.Add(contentTextBox);
                Controls.Add(bottomPanel);
                Controls.Add(levelLabel);
                Controls.Add(timestampLabel);
            }
        }

        private static Color GetLevelColor(LogLevel level)
        {
            switch (level)
            {
                case LogLevel.Trace:
                    return Color.FromArgb(148, 163, 184);
                case LogLevel.Debug:
                    return Color.FromArgb(96, 165, 250);
                case LogLevel.Info:
                    return Color.FromArgb(34, 211, 238);
                case LogLevel.Success:
                    return Color.FromArgb(74, 222, 128);
                case LogLevel.Warn:
                    return Color.FromArgb(250, 204, 21);
                case LogLevel.Error:
                    return Color.FromArgb(248, 113, 113);
                case LogLevel.Fatal:
                    return Color.FromArgb(244, 63, 94);
                default:
                    return Color.FromArgb(249, 250, 251);
            }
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

        private sealed class LogGridView : DataGridView
        {
            public LogGridView()
            {
                DoubleBuffered = true;
            }
        }
    }
}
