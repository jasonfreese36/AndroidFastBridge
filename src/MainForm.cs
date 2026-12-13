using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace AndroidFastBridge
{
    public class MainForm : Form
    {
        private const int WM_DEVICECHANGE = 0x0219;
        private const int DBT_DEVNODES_CHANGED = 0x0007;
        private const int DBT_DEVICEARRIVAL = 0x8000;
        private const int DBT_DEVICEREMOVECOMPLETE = 0x8004;

        private AppConfig _config;
        private readonly TransferEngine _transferEngine = new TransferEngine();
        private readonly List<AndroidDeviceInfo> _devices = new List<AndroidDeviceInfo>();
        private IAndroidBackend _activeBackend;
        private bool _isAutoRefreshingDevices;
        private string _lastAutoTriggeredDeviceId = string.Empty;

        private System.Windows.Forms.Timer _deviceChangeTimer;
        private CancellationTokenSource _scanCts;
        private readonly ToolTip _toolTip = new ToolTip();

        // Header controls
        private ComboBox _cmbDevices;
        private Button _btnRefreshDevices;
        private Label _lblUsbSpeed;
        private Label _lblStorage;
        private Button _btnAdbSettings;

        // Tabs
        private TabControl _tabs;

        // Tab 1: Dual-pane transfer
        private ComboBox _cmbDrives;
        private TextBox _txtLocalPath;
        private TextBox _txtLocalFilter;
        private DoubleBufferedListView _lvLocal;
        private List<FileSystemInfo> _localItems = new List<FileSystemInfo>();

        private ComboBox _cmbStorages;
        private TextBox _txtRemotePath;
        private TextBox _txtRemoteFilter;
        private DoubleBufferedListView _lvRemote;
        private List<RemoteEntry> _remoteItems = new List<RemoteEntry>();
        private string _currentRemoteFolderId = string.Empty;

        private Button _btnPush;
        private Button _btnPull;
        private Button _btnDeleteSelected;
        private ComboBox _cmbConflict;
        private NumericUpDown _numRetries;

        // Tab 2: Incremental Backup
        private DoubleBufferedListView _lvRules;
        private ComboBox _cmbAutoBackup;
        private Button _btnScanBackup;
        private Button _btnRunBackup;
        private Label _lblDiffSummary;
        private ComboBox _cmbDiffFilter;
        private DoubleBufferedListView _lvDiff;
        private List<DiffItem> _allDiffItems = new List<DiffItem>();
        private List<DiffItem> _filteredDiffItems = new List<DiffItem>();
        private DiffSummary _lastSummary = new DiffSummary();
        private bool _isScanning;

        // Tab 3: Logs & Retries
        private Button _btnRetryFailed;
        private DoubleBufferedListView _lvFailed;
        private TextBox _txtLog;
        private readonly List<FailedTransferItem> _failedItems = new List<FailedTransferItem>();
        private readonly List<string> _logLines = new List<string>();

        // Bottom Telemetry Bar
        private Label _lblCurrentFile;
        private ModernProgressBar _pbCurrent;
        private Label _lblTotalProgress;
        private ModernProgressBar _pbTotal;
        private Label _lblSpeedNow;
        private Label _lblSpeedAvg;
        private Label _lblEta;
        private Label _lblElapsed;
        private SpeedSparklineControl _sparkline;
        private Button _btnPauseResume;
        private Button _btnStop;

        public MainForm()
        {
            _config = ConfigStore.LoadConfig();

            this.AutoScaleMode = AutoScaleMode.None;
            this.Text = "AndroidFastBridge - 安卓大文件高速传输与增量备份专家 (免安装版)";
            Rectangle workArea = Screen.PrimaryScreen != null
                ? Screen.PrimaryScreen.WorkingArea
                : new Rectangle(0, 0, 1920, 1080);
            this.Size = new Size(
                Math.Min(UiTheme.S(1260), Math.Max(640, workArea.Width - 20)),
                Math.Min(UiTheme.S(800), Math.Max(480, workArea.Height - 20)));
            this.MinimumSize = new Size(
                Math.Min(UiTheme.S(1020), Math.Max(600, workArea.Width - 40)),
                Math.Min(UiTheme.S(640), Math.Max(440, workArea.Height - 40)));
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Font = UiTheme.MainFont;
            this.BackColor = UiTheme.BgWindow;

            _deviceChangeTimer = new System.Windows.Forms.Timer();
            _deviceChangeTimer.Interval = 1500;
            _deviceChangeTimer.Tick += delegate
            {
                _deviceChangeTimer.Stop();
                RefreshDevicesAsync(true);
            };

            _transferEngine.ProgressChanged += OnTransferProgress;
            _transferEngine.LogMessage += AppendLog;
            _transferEngine.BatchCompleted += OnBatchCompleted;

            BuildLayout();
            LoadLocalDirectory(_config.LastLocalPath);
            PopulateRulesList();
            UpdateTelemetryIdle();

            this.Shown += delegate
            {
                AppendLog("程序已启动，支持 MTP 直连与 ADB 高速双引擎。");
                RefreshDevicesAsync(false);
            };
            this.FormClosing += OnFormClosing;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_DEVICECHANGE)
            {
                int w = m.WParam.ToInt32();
                if (w == DBT_DEVNODES_CHANGED || w == DBT_DEVICEARRIVAL || w == DBT_DEVICEREMOVECOMPLETE)
                {
                    if (_deviceChangeTimer != null && !_transferEngine.IsRunning)
                    {
                        _deviceChangeTimer.Stop();
                        _deviceChangeTimer.Start();
                    }
                }
            }
            base.WndProc(ref m);
        }

        private void BuildLayout()
        {
            Panel header = BuildHeaderBar();
            Panel bottomBar = BuildBottomTelemetryBar();

            _tabs = new TabControl();
            _tabs.Dock = DockStyle.Fill;
            _tabs.Padding = new Point(UiTheme.S(14), UiTheme.S(6));

            TabPage tabTransfer = new TabPage("双向高速文件传输");
            tabTransfer.BackColor = UiTheme.BgWindow;
            tabTransfer.Padding = UiTheme.Pad(8, 8, 8, 8);
            BuildTransferTab(tabTransfer);

            TabPage tabBackup = new TabPage("增量备份中心");
            tabBackup.BackColor = UiTheme.BgWindow;
            tabBackup.Padding = UiTheme.Pad(8, 8, 8, 8);
            BuildBackupTab(tabBackup);

            TabPage tabLogs = new TabPage("传输日志与失败重试");
            tabLogs.BackColor = UiTheme.BgWindow;
            tabLogs.Padding = UiTheme.Pad(8, 8, 8, 8);
            BuildLogsTab(tabLogs);

            _tabs.TabPages.Add(tabTransfer);
            _tabs.TabPages.Add(tabBackup);
            _tabs.TabPages.Add(tabLogs);

            this.Controls.Add(_tabs);
            this.Controls.Add(bottomBar);
            this.Controls.Add(header);
        }

        private Panel BuildHeaderBar()
        {
            Panel header = new Panel();
            header.Dock = DockStyle.Top;
            header.Height = UiTheme.S(64);
            header.BackColor = UiTheme.BgCard;
            header.Padding = UiTheme.Pad(12, 10, 12, 10);

            Panel line = new Panel();
            line.Dock = DockStyle.Bottom;
            line.Height = 1;
            line.BackColor = UiTheme.BorderLight;
            header.Controls.Add(line);

            FlowLayoutPanel leftFlow = new FlowLayoutPanel();
            leftFlow.Dock = DockStyle.Fill;
            leftFlow.FlowDirection = FlowDirection.LeftToRight;
            leftFlow.WrapContents = false;

            Label lblTitle = new Label();
            lblTitle.Text = "设备连接:";
            lblTitle.Font = UiTheme.BoldFont;
            lblTitle.AutoSize = true;
            lblTitle.Margin = UiTheme.Pad(0, 8, 6, 0);

            _cmbDevices = new ComboBox();
            _cmbDevices.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbDevices.Width = UiTheme.S(330);
            _cmbDevices.Margin = UiTheme.Pad(0, 4, 8, 0);
            _cmbDevices.SelectedIndexChanged += delegate { ConnectSelectedDevice(); };

            _btnRefreshDevices = new Button();
            _btnRefreshDevices.Text = "刷新设备";
            _btnRefreshDevices.Size = UiTheme.Sz(90, 30);
            _btnRefreshDevices.Margin = UiTheme.Pad(0, 3, 12, 0);
            UiTheme.StyleSecondaryButton(_btnRefreshDevices);
            _btnRefreshDevices.Click += delegate { RefreshDevicesAsync(false); };

            _lblUsbSpeed = new Label();
            _lblUsbSpeed.AutoSize = true;
            _lblUsbSpeed.MinimumSize = UiTheme.Sz(190, 30);
            _lblUsbSpeed.Padding = UiTheme.Pad(10, 5, 10, 5);
            _lblUsbSpeed.Margin = UiTheme.Pad(0, 3, 12, 0);
            _lblUsbSpeed.Font = UiTheme.BoldFont;
            _lblUsbSpeed.BackColor = Color.FromArgb(240, 242, 245);
            _lblUsbSpeed.ForeColor = UiTheme.TextSecondary;
            _lblUsbSpeed.Text = "接口速度: 等待设备连接";
            _lblUsbSpeed.BorderStyle = BorderStyle.FixedSingle;

            _lblStorage = new Label();
            _lblStorage.AutoSize = true;
            _lblStorage.Margin = UiTheme.Pad(0, 8, 10, 0);
            _lblStorage.ForeColor = UiTheme.TextSecondary;
            _lblStorage.Text = "存储空间: --";

            leftFlow.Controls.Add(lblTitle);
            leftFlow.Controls.Add(_cmbDevices);
            leftFlow.Controls.Add(_btnRefreshDevices);
            leftFlow.Controls.Add(_lblUsbSpeed);
            leftFlow.Controls.Add(_lblStorage);

            _btnAdbSettings = new Button();
            _btnAdbSettings.Text = "ADB 引擎设置";
            _btnAdbSettings.Size = UiTheme.Sz(116, 30);
            _btnAdbSettings.Dock = DockStyle.Right;
            UiTheme.StyleSecondaryButton(_btnAdbSettings);
            _btnAdbSettings.Click += OnAdbSettingsClick;

            Panel rightWrap = new Panel();
            rightWrap.Dock = DockStyle.Right;
            rightWrap.Width = UiTheme.S(126);
            rightWrap.Padding = UiTheme.Pad(4, 3, 0, 10);
            rightWrap.Controls.Add(_btnAdbSettings);

            header.Controls.Add(leftFlow);
            header.Controls.Add(rightWrap);
            return header;
        }

        private void BuildTransferTab(TabPage page)
        {
            TableLayoutPanel grid = new TableLayoutPanel();
            grid.Dock = DockStyle.Fill;
            grid.ColumnCount = 3;
            grid.RowCount = 1;
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44f));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.SF(156f)));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 56f));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            // Left: Windows Pane
            Panel localCard = BuildPaneCard("Windows 本地电脑", out _cmbDrives, out _txtLocalPath, out _txtLocalFilter, out _lvLocal, true);
            // Right: Android Pane
            Panel remoteCard = BuildPaneCard("安卓手机存储", out _cmbStorages, out _txtRemotePath, out _txtRemoteFilter, out _lvRemote, false);

            // Center Action Column
            Panel centerPanel = new Panel();
            centerPanel.Dock = DockStyle.Fill;
            centerPanel.Padding = UiTheme.Pad(8, 28, 8, 8);

            _btnPush = new Button();
            _btnPush.Text = "推送到手机 ➔";
            _btnPush.Dock = DockStyle.Top;
            _btnPush.Height = UiTheme.S(40);
            UiTheme.StylePrimaryButton(_btnPush);
            _btnPush.Click += delegate { QueuePushSelected(); };

            Panel sp1 = new Panel(); sp1.Dock = DockStyle.Top; sp1.Height = UiTheme.S(10);

            _btnPull = new Button();
            _btnPull.Text = "⬅ 拉取到电脑";
            _btnPull.Dock = DockStyle.Top;
            _btnPull.Height = UiTheme.S(40);
            UiTheme.StylePrimaryButton(_btnPull);
            _btnPull.Click += delegate { QueuePullSelected(); };

            Panel sp2 = new Panel(); sp2.Dock = DockStyle.Top; sp2.Height = UiTheme.S(14);

            _btnDeleteSelected = new Button();
            _btnDeleteSelected.Text = "删除手机选中";
            _btnDeleteSelected.Dock = DockStyle.Top;
            _btnDeleteSelected.Height = UiTheme.S(32);
            UiTheme.StyleDangerButton(_btnDeleteSelected);
            _btnDeleteSelected.Click += delegate { DeleteSelectedRemote(); };

            Panel sp3 = new Panel(); sp3.Dock = DockStyle.Top; sp3.Height = UiTheme.S(20);

            Label lblConflict = new Label();
            lblConflict.Text = "重名冲突策略:";
            lblConflict.Dock = DockStyle.Top;
            lblConflict.Height = UiTheme.S(22);
            lblConflict.ForeColor = UiTheme.TextSecondary;

            _cmbConflict = new ComboBox();
            _cmbConflict.Dock = DockStyle.Top;
            _cmbConflict.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbConflict.Items.AddRange(new object[] {
                "跳过大小相同文件",
                "仅覆盖较旧文件",
                "全部强制覆盖",
                "全部跳过已有文件"
            });
            _cmbConflict.SelectedIndex = Math.Max(0, Math.Min(3, _config.ConflictPolicyIndex));
            _cmbConflict.SelectedIndexChanged += delegate
            {
                _config.ConflictPolicyIndex = _cmbConflict.SelectedIndex;
                ConfigStore.SaveConfig(_config);
            };

            Panel sp4 = new Panel(); sp4.Dock = DockStyle.Top; sp4.Height = UiTheme.S(14);

            Label lblRetry = new Label();
            lblRetry.Text = "单文件失败重试次数:";
            lblRetry.Dock = DockStyle.Top;
            lblRetry.Height = UiTheme.S(22);
            lblRetry.ForeColor = UiTheme.TextSecondary;

            _numRetries = new NumericUpDown();
            _numRetries.Dock = DockStyle.Top;
            _numRetries.Minimum = 0;
            _numRetries.Maximum = 10;
            _numRetries.Value = Math.Max(0, Math.Min(10, _config.RetryCount));
            _numRetries.ValueChanged += delegate
            {
                _config.RetryCount = (int)_numRetries.Value;
                ConfigStore.SaveConfig(_config);
            };

            Label lblDragHint = new Label();
            lblDragHint.Text = "\n提示:\n支持直接从资源管理器拖拽文件或文件夹到手机列表。\n\n支持大文件 (>4GB) 与数万张照片稳定传输。";
            lblDragHint.Dock = DockStyle.Top;
            lblDragHint.Height = UiTheme.S(165);
            lblDragHint.Font = UiTheme.SmallFont;
            lblDragHint.ForeColor = UiTheme.TextSecondary;

            centerPanel.Controls.Add(lblDragHint);
            centerPanel.Controls.Add(_numRetries);
            centerPanel.Controls.Add(lblRetry);
            centerPanel.Controls.Add(sp4);
            centerPanel.Controls.Add(_cmbConflict);
            centerPanel.Controls.Add(lblConflict);
            centerPanel.Controls.Add(sp3);
            centerPanel.Controls.Add(_btnDeleteSelected);
            centerPanel.Controls.Add(sp2);
            centerPanel.Controls.Add(_btnPull);
            centerPanel.Controls.Add(sp1);
            centerPanel.Controls.Add(_btnPush);

            grid.Controls.Add(localCard, 0, 0);
            grid.Controls.Add(centerPanel, 1, 0);
            grid.Controls.Add(remoteCard, 2, 0);
            page.Controls.Add(grid);
        }

        private Panel BuildPaneCard(
            string title,
            out ComboBox cmbRoot,
            out TextBox txtPath,
            out TextBox txtFilter,
            out DoubleBufferedListView listView,
            bool isLocal)
        {
            Panel card = new Panel();
            card.Dock = DockStyle.Fill;
            card.BackColor = UiTheme.BgCard;
            card.Padding = UiTheme.Pad(8, 8, 8, 8);

            Panel topHeader = new Panel();
            topHeader.Dock = DockStyle.Top;
            topHeader.Height = UiTheme.S(30);

            Label lblTitle = new Label();
            lblTitle.Text = title;
            lblTitle.Font = UiTheme.BoldFont;
            lblTitle.Dock = DockStyle.Left;
            lblTitle.Width = UiTheme.S(136);
            lblTitle.TextAlign = ContentAlignment.MiddleLeft;

            cmbRoot = new ComboBox();
            cmbRoot.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbRoot.Dock = DockStyle.Fill;

            topHeader.Controls.Add(cmbRoot);
            topHeader.Controls.Add(lblTitle);

            Panel navBar = new Panel();
            navBar.Dock = DockStyle.Top;
            navBar.Height = UiTheme.S(34);
            navBar.Padding = UiTheme.Pad(0, 4, 0, 2);

            txtPath = new TextBox();
            txtPath.Dock = DockStyle.Fill;

            FlowLayoutPanel navBtns = new FlowLayoutPanel();
            navBtns.Dock = DockStyle.Right;
            navBtns.Width = UiTheme.S(212);
            navBtns.FlowDirection = FlowDirection.RightToLeft;
            navBtns.WrapContents = false;

            Button btnRefresh = new Button(); btnRefresh.Text = "刷新"; btnRefresh.Size = UiTheme.Sz(50, 26);
            Button btnNewDir = new Button(); btnNewDir.Text = "新建"; btnNewDir.Size = UiTheme.Sz(50, 26);
            Button btnUp = new Button(); btnUp.Text = "上级"; btnUp.Size = UiTheme.Sz(50, 26);
            Button btnGo = new Button(); btnGo.Text = "跳转"; btnGo.Size = UiTheme.Sz(50, 26);
            UiTheme.StyleSecondaryButton(btnRefresh);
            UiTheme.StyleSecondaryButton(btnNewDir);
            UiTheme.StyleSecondaryButton(btnUp);
            UiTheme.StyleSecondaryButton(btnGo);

            navBtns.Controls.Add(btnRefresh);
            navBtns.Controls.Add(btnNewDir);
            navBtns.Controls.Add(btnUp);
            navBtns.Controls.Add(btnGo);

            navBar.Controls.Add(txtPath);
            navBar.Controls.Add(navBtns);

            Panel quickOrFilterBar = new Panel();
            quickOrFilterBar.Dock = DockStyle.Top;
            quickOrFilterBar.Height = isLocal ? UiTheme.S(32) : UiTheme.S(64);
            quickOrFilterBar.Padding = UiTheme.Pad(0, 2, 0, 4);

            txtFilter = new TextBox();
            txtFilter.Dock = DockStyle.Bottom;
            TextBox capturedFilter = txtFilter;
            Label lblF = new Label();
            lblF.Text = "筛选:";
            lblF.Dock = DockStyle.Left;
            lblF.Width = UiTheme.S(46);
            lblF.TextAlign = ContentAlignment.MiddleLeft;
            lblF.ForeColor = UiTheme.TextSecondary;

            Panel filterRow = new Panel();
            filterRow.Dock = DockStyle.Bottom;
            filterRow.Height = UiTheme.S(26);
            filterRow.Controls.Add(txtFilter);
            filterRow.Controls.Add(lblF);
            quickOrFilterBar.Controls.Add(filterRow);

            if (!isLocal)
            {
                FlowLayoutPanel qFlow = new FlowLayoutPanel();
                qFlow.Dock = DockStyle.Top;
                qFlow.Height = UiTheme.S(30);
                string[] quickDirs = new string[] { "/DCIM/Camera", "/Download", "/Music", "/Movies", "/Pictures" };
                for (int i = 0; i < quickDirs.Length; i++)
                {
                    string qd = quickDirs[i];
                    Button qb = new Button();
                    qb.Text = qd.TrimStart('/');
                    qb.AutoSize = true;
                    qb.Height = UiTheme.S(25);
                    qb.Padding = UiTheme.Pad(4, 0, 4, 0);
                    qb.Font = UiTheme.SmallFont;
                    UiTheme.StyleSecondaryButton(qb);
                    qb.Click += delegate { NavigateRemotePath(qd); };
                    qFlow.Controls.Add(qb);
                }
                quickOrFilterBar.Controls.Add(qFlow);
            }

            listView = new DoubleBufferedListView();
            listView.Dock = DockStyle.Fill;
            listView.MultiSelect = true;
            listView.Columns.Add("名称", UiTheme.S(185));
            listView.Columns.Add("大小", UiTheme.S(80), HorizontalAlignment.Right);
            listView.Columns.Add("修改时间", UiTheme.S(125));
            listView.Columns.Add("类型", UiTheme.S(55));

            card.Controls.Add(listView);
            card.Controls.Add(quickOrFilterBar);
            card.Controls.Add(navBar);
            card.Controls.Add(topHeader);

            TextBox capturedPath = txtPath;
            ComboBox capturedRoot = cmbRoot;
            DoubleBufferedListView capturedLv = listView;

            if (isLocal)
            {
                DriveInfo[] drives = DriveInfo.GetDrives();
                for (int i = 0; i < drives.Length; i++)
                {
                    if (drives[i].IsReady) cmbRoot.Items.Add(drives[i].Name);
                }
                cmbRoot.SelectedIndexChanged += delegate
                {
                    if (capturedRoot.SelectedItem != null)
                    {
                        LoadLocalDirectory(capturedRoot.SelectedItem.ToString());
                    }
                };
                btnGo.Click += delegate { LoadLocalDirectory(capturedPath.Text); };
                btnRefresh.Click += delegate { LoadLocalDirectory(capturedPath.Text); };
                btnUp.Click += delegate
                {
                    try
                    {
                        DirectoryInfo parent = Directory.GetParent(capturedPath.Text);
                        if (parent != null) LoadLocalDirectory(parent.FullName);
                    }
                    catch { }
                };
                btnNewDir.Click += delegate { CreateLocalFolder(); };
                txtPath.KeyDown += delegate(object s, KeyEventArgs e)
                {
                    if (e.KeyCode == Keys.Enter)
                    {
                        e.SuppressKeyPress = true;
                        LoadLocalDirectory(capturedPath.Text);
                    }
                };
                txtFilter.TextChanged += delegate { RenderLocalList(); };
                capturedLv.DoubleClick += delegate { OnLocalDoubleClick(); };
            }
            else
            {
                cmbRoot.SelectedIndexChanged += delegate
                {
                    StorageRootInfo sr = capturedRoot.SelectedItem as StorageRootInfo;
                    if (sr != null)
                    {
                        _currentRemoteFolderId = sr.ObjectId;
                        _txtRemotePath.Text = "/";
                        LoadRemoteDirectory(sr.ObjectId, "/");
                    }
                };
                btnGo.Click += delegate { NavigateRemotePath(capturedPath.Text); };
                btnRefresh.Click += delegate { RefreshCurrentRemoteDirectory(); };
                btnUp.Click += delegate { NavigateRemoteUp(); };
                btnNewDir.Click += delegate { CreateRemoteFolder(); };
                txtPath.KeyDown += delegate(object s, KeyEventArgs e)
                {
                    if (e.KeyCode == Keys.Enter)
                    {
                        e.SuppressKeyPress = true;
                        NavigateRemotePath(capturedPath.Text);
                    }
                };
                txtFilter.TextChanged += delegate { RenderRemoteList(); };
                capturedLv.DoubleClick += delegate { OnRemoteDoubleClick(); };
                capturedLv.AllowDrop = true;
                capturedLv.DragEnter += delegate(object s, DragEventArgs e)
                {
                    if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
                };
                capturedLv.DragDrop += OnRemoteDragDrop;
            }

            return card;
        }

        private void BuildBackupTab(TabPage page)
        {
            Panel topBar = new Panel();
            topBar.Dock = DockStyle.Top;
            topBar.Height = UiTheme.S(48);
            topBar.BackColor = UiTheme.BgCard;
            topBar.Padding = UiTheme.Pad(8, 7, 8, 7);

            FlowLayoutPanel leftBtns = new FlowLayoutPanel();
            leftBtns.Dock = DockStyle.Fill;
            leftBtns.WrapContents = false;

            Button btnAddRule = new Button();
            btnAddRule.Text = "➕ 添加备份路径";
            btnAddRule.Size = UiTheme.Sz(126, 30);
            UiTheme.StyleSecondaryButton(btnAddRule);
            btnAddRule.Click += delegate { AddBackupRule(); };

            Button btnEditRule = new Button();
            btnEditRule.Text = "✎ 编辑规则";
            btnEditRule.Size = UiTheme.Sz(98, 30);
            UiTheme.StyleSecondaryButton(btnEditRule);
            btnEditRule.Click += delegate { EditSelectedBackupRule(); };

            Button btnDelRule = new Button();
            btnDelRule.Text = "🗑 删除规则";
            btnDelRule.Size = UiTheme.Sz(98, 30);
            UiTheme.StyleDangerButton(btnDelRule);
            btnDelRule.Click += delegate { DeleteSelectedBackupRule(); };

            Label lblAuto = new Label();
            lblAuto.Text = "手机接入时:";
            lblAuto.AutoSize = true;
            lblAuto.Margin = UiTheme.Pad(12, 6, 4, 0);
            lblAuto.ForeColor = UiTheme.TextSecondary;

            _cmbAutoBackup = new ComboBox();
            _cmbAutoBackup.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbAutoBackup.Width = UiTheme.S(185);
            _cmbAutoBackup.Margin = UiTheme.Pad(0, 3, 10, 0);
            _cmbAutoBackup.Items.AddRange(new object[] {
                "仅手动扫描/备份",
                "自动扫描差异并提示",
                "自动开始增量备份"
            });
            _cmbAutoBackup.SelectedIndex = Math.Max(0, Math.Min(2, _config.AutoBackupTriggerIndex));
            _cmbAutoBackup.SelectedIndexChanged += delegate
            {
                _config.AutoBackupTriggerIndex = _cmbAutoBackup.SelectedIndex;
                ConfigStore.SaveConfig(_config);
            };

            leftBtns.Controls.Add(btnAddRule);
            leftBtns.Controls.Add(btnEditRule);
            leftBtns.Controls.Add(btnDelRule);
            leftBtns.Controls.Add(lblAuto);
            leftBtns.Controls.Add(_cmbAutoBackup);

            FlowLayoutPanel rightBtns = new FlowLayoutPanel();
            rightBtns.Dock = DockStyle.Right;
            rightBtns.Width = UiTheme.S(292);
            rightBtns.FlowDirection = FlowDirection.RightToLeft;
            rightBtns.WrapContents = false;

            _btnRunBackup = new Button();
            _btnRunBackup.Text = "▶ 开始增量备份";
            _btnRunBackup.Size = UiTheme.Sz(140, 30);
            UiTheme.StylePrimaryButton(_btnRunBackup);
            _btnRunBackup.Click += delegate { StartIncrementalBackup(); };

            _btnScanBackup = new Button();
            _btnScanBackup.Text = "🔍 扫描增量差异";
            _btnScanBackup.Size = UiTheme.Sz(138, 30);
            UiTheme.StyleSecondaryButton(_btnScanBackup);
            _btnScanBackup.Click += delegate { ScanIncrementalBackupAsync(false); };

            rightBtns.Controls.Add(_btnRunBackup);
            rightBtns.Controls.Add(_btnScanBackup);

            topBar.Controls.Add(leftBtns);
            topBar.Controls.Add(rightBtns);

            SplitContainer split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.Orientation = Orientation.Horizontal;
            split.SplitterDistance = UiTheme.S(180);

            _lvRules = new DoubleBufferedListView();
            _lvRules.Dock = DockStyle.Fill;
            _lvRules.CheckBoxes = true;
            _lvRules.Columns.Add("启用 / 规则名称", UiTheme.S(175));
            _lvRules.Columns.Add("安卓手机源路径", UiTheme.S(225));
            _lvRules.Columns.Add("Windows 备份目标目录", UiTheme.S(310));
            _lvRules.Columns.Add("同步模式 (手机端删文件时)", UiTheme.S(230));
            _lvRules.Columns.Add("上次备份时间 (UTC)", UiTheme.S(155));
            _lvRules.ItemChecked += OnRuleItemChecked;
            _lvRules.DoubleClick += delegate { EditSelectedBackupRule(); };
            split.Panel1.Controls.Add(_lvRules);

            Panel diffPanel = new Panel();
            diffPanel.Dock = DockStyle.Fill;
            diffPanel.BackColor = UiTheme.BgCard;
            diffPanel.Padding = UiTheme.Pad(6, 6, 6, 6);

            Panel summaryBar = new Panel();
            summaryBar.Dock = DockStyle.Top;
            summaryBar.Height = UiTheme.S(34);

            _lblDiffSummary = new Label();
            _lblDiffSummary.Dock = DockStyle.Fill;
            _lblDiffSummary.Font = UiTheme.BoldFont;
            _lblDiffSummary.ForeColor = UiTheme.AccentBlue;
            _lblDiffSummary.TextAlign = ContentAlignment.MiddleLeft;
            _lblDiffSummary.AutoEllipsis = true;
            _lblDiffSummary.Text = "请先添加安卓路径规则，连接手机后点击「扫描增量差异」。";

            _cmbDiffFilter = new ComboBox();
            _cmbDiffFilter.Dock = DockStyle.Right;
            _cmbDiffFilter.Width = UiTheme.S(195);
            _cmbDiffFilter.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbDiffFilter.Items.AddRange(new object[] {
                "仅显示需处理差异项",
                "全部项目 (含未变化)",
                "仅新增与更新",
                "仅镜像清理或保留项"
            });
            _cmbDiffFilter.SelectedIndex = 0;
            _cmbDiffFilter.SelectedIndexChanged += delegate { ApplyDiffFilter(); };

            summaryBar.Controls.Add(_lblDiffSummary);
            summaryBar.Controls.Add(_cmbDiffFilter);

            _lvDiff = new DoubleBufferedListView();
            _lvDiff.Dock = DockStyle.Fill;
            _lvDiff.VirtualMode = true;
            _lvDiff.Columns.Add("操作类型", UiTheme.S(135));
            _lvDiff.Columns.Add("规则", UiTheme.S(125));
            _lvDiff.Columns.Add("相对路径", UiTheme.S(360));
            _lvDiff.Columns.Add("大小", UiTheme.S(95), HorizontalAlignment.Right);
            _lvDiff.Columns.Add("原因说明", UiTheme.S(300));
            _lvDiff.RetrieveVirtualItem += OnRetrieveDiffVirtualItem;

            diffPanel.Controls.Add(_lvDiff);
            diffPanel.Controls.Add(summaryBar);
            split.Panel2.Controls.Add(diffPanel);

            page.Controls.Add(split);
            page.Controls.Add(topBar);
        }

        private void BuildLogsTab(TabPage page)
        {
            Panel topBar = new Panel();
            topBar.Dock = DockStyle.Top;
            topBar.Height = UiTheme.S(44);
            topBar.BackColor = UiTheme.BgCard;
            topBar.Padding = UiTheme.Pad(8, 6, 8, 6);

            _btnRetryFailed = new Button();
            _btnRetryFailed.Text = "🔄 重试全部失败项 (0)";
            _btnRetryFailed.Size = UiTheme.Sz(176, 30);
            _btnRetryFailed.Dock = DockStyle.Left;
            _btnRetryFailed.Enabled = false;
            UiTheme.StylePrimaryButton(_btnRetryFailed);
            _btnRetryFailed.Click += delegate { RetryAllFailed(); };

            Button btnClearLog = new Button();
            btnClearLog.Text = "清空日志";
            btnClearLog.Size = UiTheme.Sz(92, 30);
            btnClearLog.Dock = DockStyle.Right;
            UiTheme.StyleSecondaryButton(btnClearLog);
            btnClearLog.Click += delegate
            {
                _logLines.Clear();
                _txtLog.Clear();
            };

            Button btnExportLog = new Button();
            btnExportLog.Text = "导出日志";
            btnExportLog.Size = UiTheme.Sz(92, 30);
            btnExportLog.Dock = DockStyle.Right;
            UiTheme.StyleSecondaryButton(btnExportLog);
            btnExportLog.Click += ExportLogs;

            topBar.Controls.Add(_btnRetryFailed);
            topBar.Controls.Add(btnExportLog);
            topBar.Controls.Add(btnClearLog);

            SplitContainer split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.Orientation = Orientation.Horizontal;
            split.SplitterDistance = UiTheme.S(180);

            _lvFailed = new DoubleBufferedListView();
            _lvFailed.Dock = DockStyle.Fill;
            _lvFailed.Columns.Add("失败文件", UiTheme.S(280));
            _lvFailed.Columns.Add("方向", UiTheme.S(95));
            _lvFailed.Columns.Add("尝试次数", UiTheme.S(85));
            _lvFailed.Columns.Add("失败原因", UiTheme.S(520));
            split.Panel1.Controls.Add(_lvFailed);

            _txtLog = new TextBox();
            _txtLog.Dock = DockStyle.Fill;
            _txtLog.Multiline = true;
            _txtLog.ReadOnly = true;
            _txtLog.ScrollBars = ScrollBars.Vertical;
            _txtLog.BackColor = Color.White;
            _txtLog.Font = new Font("Consolas", 9F);
            split.Panel2.Controls.Add(_txtLog);

            page.Controls.Add(split);
            page.Controls.Add(topBar);
        }

        private Panel BuildBottomTelemetryBar()
        {
            Panel bar = new Panel();
            bar.Dock = DockStyle.Bottom;
            bar.Height = UiTheme.S(126);
            bar.BackColor = UiTheme.BgCard;
            bar.Padding = UiTheme.Pad(12, 8, 12, 8);

            Panel topLine = new Panel();
            topLine.Dock = DockStyle.Top;
            topLine.Height = 1;
            topLine.BackColor = UiTheme.BorderLight;
            bar.Controls.Add(topLine);

            TableLayoutPanel tlp = new TableLayoutPanel();
            tlp.Dock = DockStyle.Fill;
            tlp.ColumnCount = 3;
            tlp.RowCount = 1;
            tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));
            tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.SF(275f)));
            tlp.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, UiTheme.SF(290f)));

            // Left: progress bars
            Panel progCol = new Panel();
            progCol.Dock = DockStyle.Fill;
            progCol.Padding = UiTheme.Pad(0, 2, 12, 0);

            _lblCurrentFile = new Label();
            _lblCurrentFile.Dock = DockStyle.Top;
            _lblCurrentFile.Height = UiTheme.S(22);
            _lblCurrentFile.AutoEllipsis = true;
            _lblCurrentFile.Text = "当前状态: 就绪";

            _pbCurrent = new ModernProgressBar();
            _pbCurrent.Dock = DockStyle.Top;
            _pbCurrent.Height = UiTheme.S(21);

            Panel gap = new Panel();
            gap.Dock = DockStyle.Top;
            gap.Height = UiTheme.S(6);

            _lblTotalProgress = new Label();
            _lblTotalProgress.Dock = DockStyle.Top;
            _lblTotalProgress.Height = UiTheme.S(22);
            _lblTotalProgress.Font = UiTheme.BoldFont;
            _lblTotalProgress.AutoEllipsis = true;
            _lblTotalProgress.Text = "总进度: 0 / 0 文件 (0 B / 0 B)";

            _pbTotal = new ModernProgressBar();
            _pbTotal.Dock = DockStyle.Top;
            _pbTotal.Height = UiTheme.S(23);

            progCol.Controls.Add(_pbTotal);
            progCol.Controls.Add(_lblTotalProgress);
            progCol.Controls.Add(gap);
            progCol.Controls.Add(_pbCurrent);
            progCol.Controls.Add(_lblCurrentFile);

            // Middle: speed & ETA metrics (4-row TableLayoutPanel prevents overlap at any DPI)
            TableLayoutPanel metricCol = new TableLayoutPanel();
            metricCol.Dock = DockStyle.Fill;
            metricCol.Padding = UiTheme.Pad(6, 2, 8, 2);
            metricCol.ColumnCount = 1;
            metricCol.RowCount = 4;
            metricCol.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            metricCol.RowStyles.Add(new RowStyle(SizeType.Percent, 27f));
            metricCol.RowStyles.Add(new RowStyle(SizeType.Percent, 24f));
            metricCol.RowStyles.Add(new RowStyle(SizeType.Percent, 25f));
            metricCol.RowStyles.Add(new RowStyle(SizeType.Percent, 24f));

            _lblSpeedNow = new Label();
            _lblSpeedNow.Dock = DockStyle.Fill;
            _lblSpeedNow.AutoEllipsis = true;
            _lblSpeedNow.TextAlign = ContentAlignment.MiddleLeft;
            _lblSpeedNow.Font = UiTheme.SpeedFont;
            _lblSpeedNow.ForeColor = UiTheme.AccentBlue;
            _lblSpeedNow.Text = "实时速度: 0.0 MB/s";

            _lblSpeedAvg = new Label();
            _lblSpeedAvg.Dock = DockStyle.Fill;
            _lblSpeedAvg.AutoEllipsis = true;
            _lblSpeedAvg.TextAlign = ContentAlignment.MiddleLeft;
            _lblSpeedAvg.ForeColor = UiTheme.TextSecondary;
            _lblSpeedAvg.Text = "平均速度: 0.0 MB/s";

            _lblEta = new Label();
            _lblEta.Dock = DockStyle.Fill;
            _lblEta.AutoEllipsis = true;
            _lblEta.TextAlign = ContentAlignment.MiddleLeft;
            _lblEta.Font = UiTheme.BoldFont;
            _lblEta.ForeColor = UiTheme.TextPrimary;
            _lblEta.Text = "预计剩余时间: --";

            _lblElapsed = new Label();
            _lblElapsed.Dock = DockStyle.Fill;
            _lblElapsed.AutoEllipsis = true;
            _lblElapsed.TextAlign = ContentAlignment.MiddleLeft;
            _lblElapsed.ForeColor = UiTheme.TextSecondary;
            _lblElapsed.Text = "已用时间: 0秒";

            metricCol.Controls.Add(_lblSpeedNow, 0, 0);
            metricCol.Controls.Add(_lblSpeedAvg, 0, 1);
            metricCol.Controls.Add(_lblEta, 0, 2);
            metricCol.Controls.Add(_lblElapsed, 0, 3);

            // Right: sparkline + pause/stop
            Panel rightCol = new Panel();
            rightCol.Dock = DockStyle.Fill;

            _sparkline = new SpeedSparklineControl();
            _sparkline.Dock = DockStyle.Fill;

            Panel btnCol = new Panel();
            btnCol.Dock = DockStyle.Right;
            btnCol.Width = UiTheme.S(102);
            btnCol.Padding = UiTheme.Pad(8, 6, 0, 4);

            _btnPauseResume = new Button();
            _btnPauseResume.Text = "⏸ 暂停";
            _btnPauseResume.Dock = DockStyle.Top;
            _btnPauseResume.Height = UiTheme.S(38);
            _btnPauseResume.Enabled = false;
            UiTheme.StyleSecondaryButton(_btnPauseResume);
            _btnPauseResume.Click += delegate
            {
                if (_transferEngine.IsPaused)
                {
                    _transferEngine.Resume();
                    _btnPauseResume.Text = "⏸ 暂停";
                }
                else
                {
                    _transferEngine.Pause();
                    _btnPauseResume.Text = "▶ 继续";
                }
            };

            Panel btnGap = new Panel(); btnGap.Dock = DockStyle.Top; btnGap.Height = UiTheme.S(8);

            _btnStop = new Button();
            _btnStop.Text = "⏹ 停止";
            _btnStop.Dock = DockStyle.Top;
            _btnStop.Height = UiTheme.S(38);
            _btnStop.Enabled = false;
            UiTheme.StyleDangerButton(_btnStop);
            _btnStop.Click += delegate
            {
                if (_isScanning && _scanCts != null) _scanCts.Cancel();
                if (_transferEngine.IsRunning) _transferEngine.Cancel();
            };

            btnCol.Controls.Add(_btnStop);
            btnCol.Controls.Add(btnGap);
            btnCol.Controls.Add(_btnPauseResume);

            rightCol.Controls.Add(_sparkline);
            rightCol.Controls.Add(btnCol);

            tlp.Controls.Add(progCol, 0, 0);
            tlp.Controls.Add(metricCol, 1, 0);
            tlp.Controls.Add(rightCol, 2, 0);
            bar.Controls.Add(tlp);
            return bar;
        }

        private void RefreshDevicesAsync(bool isAutoPnP)
        {
            if (_isAutoRefreshingDevices) return;
            _isAutoRefreshingDevices = true;
            _btnRefreshDevices.Enabled = false;

            Thread t = new Thread(delegate()
            {
                List<AndroidDeviceInfo> found = new List<AndroidDeviceInfo>();
                try
                {
                    if (_config.PreferAdbWhenAvailable)
                    {
                        List<AndroidDeviceInfo> adbDevs = AdbBackend.EnumerateDevices(_config.AdbExePath);
                        found.AddRange(adbDevs);
                    }
                    List<AndroidDeviceInfo> wpdDevs = WpdBackend.EnumerateDevices();
                    found.AddRange(wpdDevs);
                }
                catch (Exception ex)
                {
                    AppendLog("扫描设备失败: " + ex.Message);
                }

                SafeInvoke(delegate
                {
                    _isAutoRefreshingDevices = false;
                    _btnRefreshDevices.Enabled = true;

                    string prevId = _activeBackend != null ? _activeBackend.DeviceInfo.DeviceId : string.Empty;
                    _devices.Clear();
                    _devices.AddRange(found);
                    _cmbDevices.Items.Clear();

                    if (_devices.Count == 0)
                    {
                        _cmbDevices.Items.Add("未检测到安卓设备 (请插线并选「传输文件/MTP」)");
                        _cmbDevices.SelectedIndex = 0;
                        DisconnectActiveBackend();
                        _lastAutoTriggeredDeviceId = string.Empty;
                        return;
                    }

                    int selectIdx = 0;
                    for (int i = 0; i < _devices.Count; i++)
                    {
                        _cmbDevices.Items.Add(_devices[i].DisplayLabel);
                        if (!string.IsNullOrEmpty(prevId) && _devices[i].DeviceId == prevId)
                        {
                            selectIdx = i;
                        }
                    }
                    _cmbDevices.SelectedIndex = selectIdx;

                    if (isAutoPnP && _devices.Count > 0 && _devices[selectIdx].DeviceId != _lastAutoTriggeredDeviceId)
                    {
                        _lastAutoTriggeredDeviceId = _devices[selectIdx].DeviceId;
                        HandleAutoBackupOnConnect();
                    }
                });
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }

        private void ConnectSelectedDevice()
        {
            int idx = _cmbDevices.SelectedIndex;
            if (idx < 0 || idx >= _devices.Count)
            {
                DisconnectActiveBackend();
                return;
            }

            AndroidDeviceInfo info = _devices[idx];
            if (_activeBackend != null && _activeBackend.DeviceInfo.DeviceId == info.DeviceId && _activeBackend.IsConnected)
            {
                UpdateUsbSpeedBadge(info.UsbSpeed);
                return;
            }

            DisconnectActiveBackend();
            UpdateUsbSpeedBadge(info.UsbSpeed);
            AppendLog(string.Format("正在连接设备: {0} ({1})", info.DisplayLabel, info.UsbSpeed.DisplayText));

            Thread t = new Thread(delegate()
            {
                try
                {
                    IAndroidBackend backend;
                    if (info.Engine == EngineType.Adb)
                    {
                        string adbExe = AdbBackend.FindAdbExecutable(_config.AdbExePath);
                        backend = new AdbBackend(info, adbExe);
                    }
                    else
                    {
                        backend = new WpdBackend(info);
                    }
                    backend.Connect();
                    List<StorageRootInfo> storages = backend.GetStorages();

                    SafeInvoke(delegate
                    {
                        _activeBackend = backend;
                        _cmbStorages.Items.Clear();
                        for (int s = 0; s < storages.Count; s++)
                        {
                            _cmbStorages.Items.Add(storages[s]);
                        }
                        _cmbStorages.DisplayMember = "DisplayLabel";
                        if (storages.Count > 0)
                        {
                            _lblStorage.Text = storages[0].DisplayLabel;
                            _cmbStorages.SelectedIndex = 0;
                        }
                        else
                        {
                            _lblStorage.Text = "未发现存储卷 (请解锁手机屏幕并允许文件传输)";
                            _lvRemote.Items.Clear();
                        }
                        AppendLog("设备已就绪: " + info.DisplayLabel);
                    });
                }
                catch (Exception ex)
                {
                    SafeInvoke(delegate
                    {
                        AppendLog("连接设备失败: " + ex.Message);
                        _lblStorage.Text = "连接失败 (请检查手机是否已解锁并授权)";
                    });
                }
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }

        private void DisconnectActiveBackend()
        {
            if (_activeBackend != null)
            {
                try { _activeBackend.Dispose(); } catch { }
                _activeBackend = null;
            }
            _cmbStorages.Items.Clear();
            _lvRemote.Items.Clear();
            _remoteItems.Clear();
            _lblStorage.Text = "存储空间: --";
            UpdateUsbSpeedBadge(new UsbSpeedInfo());
        }

        private void UpdateUsbSpeedBadge(UsbSpeedInfo speed)
        {
            if (speed == null) speed = new UsbSpeedInfo();
            string txt = speed.DisplayText ?? string.Empty;
            _lblUsbSpeed.Text = txt.StartsWith("接口速度:") ? txt : ("接口速度: " + txt);
            _toolTip.SetToolTip(_lblUsbSpeed, speed.TooltipDetail);

            if (!speed.Found)
            {
                _lblUsbSpeed.BackColor = Color.FromArgb(240, 242, 245);
                _lblUsbSpeed.ForeColor = UiTheme.TextSecondary;
            }
            else if (speed.IsBottleneckWarning)
            {
                _lblUsbSpeed.BackColor = UiTheme.AccentAmberBg;
                _lblUsbSpeed.ForeColor = UiTheme.AccentAmber;
            }
            else if (speed.UsbSpeedCode >= 3)
            {
                _lblUsbSpeed.BackColor = UiTheme.AccentGreenBg;
                _lblUsbSpeed.ForeColor = UiTheme.AccentGreen;
            }
            else
            {
                _lblUsbSpeed.BackColor = Color.FromArgb(232, 242, 252);
                _lblUsbSpeed.ForeColor = UiTheme.AccentBlue;
            }
        }

        private void LoadLocalDirectory(string path)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(PathUtils.ToLongPath(path)))
            {
                path = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            }
            _txtLocalPath.Text = path;
            _config.LastLocalPath = path;

            _localItems.Clear();
            try
            {
                DirectoryInfo di = new DirectoryInfo(PathUtils.ToLongPath(path));
                DirectoryInfo[] dirs = di.GetDirectories();
                Array.Sort(dirs, delegate(DirectoryInfo a, DirectoryInfo b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
                for (int i = 0; i < dirs.Length; i++)
                {
                    if ((dirs[i].Attributes & FileAttributes.Hidden) != 0 && dirs[i].Name.StartsWith("$")) continue;
                    _localItems.Add(dirs[i]);
                }

                FileInfo[] files = di.GetFiles();
                Array.Sort(files, delegate(FileInfo a, FileInfo b) { return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase); });
                for (int i = 0; i < files.Length; i++)
                {
                    if (files[i].Name.EndsWith(".afb_part", StringComparison.OrdinalIgnoreCase)) continue;
                    _localItems.Add(files[i]);
                }
            }
            catch (Exception ex)
            {
                AppendLog("读取本地目录失败: " + ex.Message);
            }

            RenderLocalList();
        }

        private void RenderLocalList()
        {
            string filter = _txtLocalFilter.Text.Trim();
            _lvLocal.BeginUpdate();
            _lvLocal.Items.Clear();
            for (int i = 0; i < _localItems.Count; i++)
            {
                FileSystemInfo fsi = _localItems[i];
                if (!string.IsNullOrEmpty(filter) && fsi.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }
                bool isDir = fsi is DirectoryInfo;
                ListViewItem lvi = new ListViewItem((isDir ? "📁 " : "📄 ") + fsi.Name);
                lvi.Tag = fsi;
                if (isDir)
                {
                    lvi.SubItems.Add("");
                    lvi.SubItems.Add(fsi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"));
                    lvi.SubItems.Add("文件夹");
                    lvi.ForeColor = UiTheme.AccentBlue;
                }
                else
                {
                    FileInfo fi = (FileInfo)fsi;
                    lvi.SubItems.Add(PathUtils.FormatBytes(fi.Length));
                    lvi.SubItems.Add(fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"));
                    lvi.SubItems.Add(fi.Extension.TrimStart('.').ToUpperInvariant());
                }
                _lvLocal.Items.Add(lvi);
            }
            _lvLocal.EndUpdate();
        }

        private void OnLocalDoubleClick()
        {
            if (_lvLocal.SelectedItems.Count != 1) return;
            DirectoryInfo dir = _lvLocal.SelectedItems[0].Tag as DirectoryInfo;
            if (dir != null)
            {
                LoadLocalDirectory(PathUtils.FromLongPath(dir.FullName));
            }
        }

        private void CreateLocalFolder()
        {
            string name = PromptInput("新建本地文件夹", "请输入文件夹名称:", "NewFolder");
            if (string.IsNullOrEmpty(name)) return;
            try
            {
                string target = Path.Combine(_txtLocalPath.Text, PathUtils.SanitizeFileName(name));
                Directory.CreateDirectory(PathUtils.ToLongPath(target));
                LoadLocalDirectory(_txtLocalPath.Text);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "创建文件夹失败: " + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void NavigateRemotePath(string androidPath)
        {
            if (_activeBackend == null || !_activeBackend.IsConnected) return;
            string norm = PathUtils.NormalizeAndroidAbsolutePath(androidPath);
            Thread t = new Thread(delegate()
            {
                try
                {
                    RemoteEntry resolved = _activeBackend.ResolvePath(norm, false);
                    if (resolved == null)
                    {
                        SafeInvoke(delegate { AppendLog("手机端不存在目录: " + norm); });
                        return;
                    }
                    SafeInvoke(delegate { LoadRemoteDirectory(resolved.ObjectId, norm); });
                }
                catch (Exception ex)
                {
                    SafeInvoke(delegate { AppendLog("打开手机目录失败: " + ex.Message); });
                }
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }

        private void NavigateRemoteUp()
        {
            string cur = PathUtils.NormalizeAndroidAbsolutePath(_txtRemotePath.Text);
            if (cur == "/") return;
            int idx = cur.LastIndexOf('/');
            string parent = idx <= 0 ? "/" : cur.Substring(0, idx);
            NavigateRemotePath(parent);
        }

        private void RefreshCurrentRemoteDirectory()
        {
            if (!string.IsNullOrEmpty(_currentRemoteFolderId))
            {
                LoadRemoteDirectory(_currentRemoteFolderId, _txtRemotePath.Text);
            }
        }

        private void LoadRemoteDirectory(string folderIdOrPath, string displayPath)
        {
            if (_activeBackend == null || !_activeBackend.IsConnected) return;
            _currentRemoteFolderId = folderIdOrPath;
            _txtRemotePath.Text = displayPath;

            Thread t = new Thread(delegate()
            {
                try
                {
                    List<RemoteEntry> children = _activeBackend.ListChildren(folderIdOrPath);
                    children.Sort(delegate(RemoteEntry a, RemoteEntry b)
                    {
                        if (a.IsDirectory != b.IsDirectory) return a.IsDirectory ? -1 : 1;
                        return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                    });
                    string normBase = PathUtils.NormalizeAndroidAbsolutePath(displayPath).TrimEnd('/');
                    for (int i = 0; i < children.Count; i++)
                    {
                        children[i].FullPath = (normBase == "" ? "" : normBase) + "/" + children[i].Name;
                    }

                    SafeInvoke(delegate
                    {
                        _remoteItems = children;
                        RenderRemoteList();
                    });
                }
                catch (Exception ex)
                {
                    SafeInvoke(delegate { AppendLog("读取手机目录失败: " + ex.Message); });
                }
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }

        private void RenderRemoteList()
        {
            string filter = _txtRemoteFilter.Text.Trim();
            _lvRemote.BeginUpdate();
            _lvRemote.Items.Clear();
            for (int i = 0; i < _remoteItems.Count; i++)
            {
                RemoteEntry re = _remoteItems[i];
                if (!string.IsNullOrEmpty(filter) && re.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }
                ListViewItem lvi = new ListViewItem((re.IsDirectory ? "📁 " : "📄 ") + re.Name);
                lvi.Tag = re;
                if (re.IsDirectory)
                {
                    lvi.SubItems.Add("");
                    lvi.SubItems.Add(re.ModifiedUtc > DateTime.MinValue ? re.ModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "--");
                    lvi.SubItems.Add("文件夹");
                    lvi.ForeColor = UiTheme.AccentBlue;
                }
                else
                {
                    lvi.SubItems.Add(PathUtils.FormatBytes(re.Size));
                    lvi.SubItems.Add(re.ModifiedUtc > DateTime.MinValue ? re.ModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : "--");
                    lvi.SubItems.Add(Path.GetExtension(re.Name).TrimStart('.').ToUpperInvariant());
                }
                _lvRemote.Items.Add(lvi);
            }
            _lvRemote.EndUpdate();
        }

        private void OnRemoteDoubleClick()
        {
            if (_lvRemote.SelectedItems.Count != 1) return;
            RemoteEntry re = _lvRemote.SelectedItems[0].Tag as RemoteEntry;
            if (re != null && re.IsDirectory)
            {
                string nextPath = string.IsNullOrEmpty(re.FullPath)
                    ? PathUtils.NormalizeAndroidAbsolutePath(_txtRemotePath.Text).TrimEnd('/') + "/" + re.Name
                    : re.FullPath;
                LoadRemoteDirectory(re.ObjectId, nextPath);
            }
        }

        private void CreateRemoteFolder()
        {
            if (_activeBackend == null || !_activeBackend.IsConnected) return;
            string name = PromptInput("新建手机文件夹", "请输入文件夹名称:", "NewFolder");
            if (string.IsNullOrEmpty(name)) return;
            try
            {
                _activeBackend.CreateFolder(_currentRemoteFolderId, name);
                RefreshCurrentRemoteDirectory();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "创建手机文件夹失败: " + ex.Message, "错误", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnRemoteDragDrop(object sender, DragEventArgs e)
        {
            if (_activeBackend == null || !_activeBackend.IsConnected)
            {
                MessageBox.Show(this, "请先连接安卓设备。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string[] paths = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (paths == null || paths.Length == 0) return;
            EnqueueLocalPathsPush(paths);
        }

        private void QueuePushSelected()
        {
            if (_activeBackend == null || !_activeBackend.IsConnected)
            {
                MessageBox.Show(this, "请先连接安卓设备。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (_transferEngine.IsRunning)
            {
                MessageBox.Show(this, "已有传输任务正在进行，请等待完成或停止后再试。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (_lvLocal.SelectedItems.Count == 0)
            {
                MessageBox.Show(this, "请在左侧选择要推送到手机的文件或文件夹。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            List<string> paths = new List<string>();
            for (int i = 0; i < _lvLocal.SelectedItems.Count; i++)
            {
                FileSystemInfo fsi = _lvLocal.SelectedItems[i].Tag as FileSystemInfo;
                if (fsi != null) paths.Add(PathUtils.FromLongPath(fsi.FullName));
            }
            EnqueueLocalPathsPush(paths.ToArray());
        }

        private void EnqueueLocalPathsPush(string[] localPaths)
        {
            if (_transferEngine.IsRunning)
            {
                MessageBox.Show(this, "当前有传输任务正在运行。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string targetRemoteParent = _currentRemoteFolderId;
            if (string.IsNullOrEmpty(targetRemoteParent)) targetRemoteParent = "/";

            SetControlsRunningState(true);
            _lblCurrentFile.Text = "正在统计待推送文件...";
            AppendLog("开始收集本地待推送文件...");

            Thread prep = new Thread(delegate()
            {
                try
                {
                    List<TransferJobItem> jobs = new List<TransferJobItem>();
                    for (int i = 0; i < localPaths.Length; i++)
                    {
                        CollectLocalPushJobsRecursive(localPaths[i], targetRemoteParent, jobs);
                    }
                    if (jobs.Count == 0)
                    {
                        SafeInvoke(delegate
                        {
                            SetControlsRunningState(false);
                            AppendLog("没有可推送的文件。");
                        });
                        return;
                    }

                    SafeInvoke(delegate
                    {
                        _sparkline.ClearSamples();
                        AppendLog(string.Format("共准备 {0} 个文件推送到手机 ({1})。", jobs.Count, _txtRemotePath.Text));
                        _transferEngine.StartJobs(
                            _activeBackend,
                            jobs,
                            (ConflictPolicy)_cmbConflict.SelectedIndex,
                            (int)_numRetries.Value,
                            null,
                            delegate { SafeInvoke(delegate { RefreshCurrentRemoteDirectory(); }); });
                    });
                }
                catch (Exception ex)
                {
                    SafeInvoke(delegate
                    {
                        SetControlsRunningState(false);
                        AppendLog("准备推送任务失败: " + ex.Message);
                    });
                }
            });
            prep.IsBackground = true;
            prep.SetApartmentState(ApartmentState.MTA);
            prep.Start();
        }

        private void CollectLocalPushJobsRecursive(string localPath, string remoteParentId, List<TransferJobItem> jobs)
        {
            string longPath = PathUtils.ToLongPath(localPath);
            if (File.Exists(longPath))
            {
                FileInfo fi = new FileInfo(longPath);
                TransferJobItem job = new TransferJobItem();
                job.Direction = TransferDirection.PushToPhone;
                job.SourcePath = localPath;
                job.RemoteTargetParentId = remoteParentId;
                job.RemoteTargetFileName = fi.Name;
                job.DisplayName = fi.Name;
                job.FileSize = fi.Length;
                job.SourceModifiedUtc = fi.LastWriteTimeUtc;
                jobs.Add(job);
            }
            else if (Directory.Exists(longPath))
            {
                DirectoryInfo di = new DirectoryInfo(longPath);
                string subParentId = EnsureRemoteChildFolder(remoteParentId, di.Name);
                FileInfo[] files = di.GetFiles();
                for (int i = 0; i < files.Length; i++)
                {
                    CollectLocalPushJobsRecursive(PathUtils.FromLongPath(files[i].FullName), subParentId, jobs);
                }
                DirectoryInfo[] dirs = di.GetDirectories();
                for (int i = 0; i < dirs.Length; i++)
                {
                    CollectLocalPushJobsRecursive(PathUtils.FromLongPath(dirs[i].FullName), subParentId, jobs);
                }
            }
        }

        private string EnsureRemoteChildFolder(string parentIdOrPath, string folderName)
        {
            List<RemoteEntry> children = _activeBackend.ListChildren(parentIdOrPath);
            for (int i = 0; i < children.Count; i++)
            {
                if (children[i].IsDirectory && string.Equals(children[i].Name, folderName, StringComparison.OrdinalIgnoreCase))
                {
                    return children[i].ObjectId;
                }
            }
            return _activeBackend.CreateFolder(parentIdOrPath, folderName);
        }

        private void QueuePullSelected()
        {
            if (_activeBackend == null || !_activeBackend.IsConnected)
            {
                MessageBox.Show(this, "请先连接安卓设备。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (_transferEngine.IsRunning)
            {
                MessageBox.Show(this, "已有传输任务正在进行。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (_lvRemote.SelectedItems.Count == 0)
            {
                MessageBox.Show(this, "请在右侧选择要拉取到电脑的手机文件或文件夹。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            List<RemoteEntry> selected = new List<RemoteEntry>();
            for (int i = 0; i < _lvRemote.SelectedItems.Count; i++)
            {
                RemoteEntry re = _lvRemote.SelectedItems[i].Tag as RemoteEntry;
                if (re != null) selected.Add(re);
            }
            string localDestRoot = _txtLocalPath.Text;

            SetControlsRunningState(true);
            _lblCurrentFile.Text = "正在枚举待拉取手机文件...";
            AppendLog("开始收集手机端待拉取文件...");

            Thread prep = new Thread(delegate()
            {
                try
                {
                    List<TransferJobItem> jobs = new List<TransferJobItem>();
                    for (int i = 0; i < selected.Count; i++)
                    {
                        RemoteEntry item = selected[i];
                        if (!item.IsDirectory)
                        {
                            TransferJobItem job = new TransferJobItem();
                            job.Direction = TransferDirection.PullToPc;
                            job.RemoteSource = item;
                            job.TargetPath = Path.Combine(localDestRoot, PathUtils.SanitizeFileName(item.Name));
                            job.DisplayName = item.Name;
                            job.FileSize = item.Size;
                            job.SourceModifiedUtc = item.ModifiedUtc;
                            jobs.Add(job);
                        }
                        else
                        {
                            string baseSub = Path.Combine(localDestRoot, PathUtils.SanitizeFileName(item.Name));
                            int ignored;
                            List<RemoteEntry> nested = _activeBackend.EnumerateRecursive(
                                item.FullPath,
                                false,
                                null,
                                CancellationToken.None,
                                out ignored);
                            for (int n = 0; n < nested.Count; n++)
                            {
                                RemoteEntry nf = nested[n];
                                TransferJobItem job = new TransferJobItem();
                                job.Direction = TransferDirection.PullToPc;
                                job.RemoteSource = nf;
                                job.TargetPath = PathUtils.CombineWindowsRelative(baseSub, nf.RelativePath);
                                job.DisplayName = item.Name + "/" + nf.RelativePath;
                                job.FileSize = nf.Size;
                                job.SourceModifiedUtc = nf.ModifiedUtc;
                                jobs.Add(job);
                            }
                        }
                    }

                    if (jobs.Count == 0)
                    {
                        SafeInvoke(delegate
                        {
                            SetControlsRunningState(false);
                            AppendLog("选中的手机目录中没有可拉取的文件。");
                        });
                        return;
                    }

                    SafeInvoke(delegate
                    {
                        _sparkline.ClearSamples();
                        AppendLog(string.Format("共准备 {0} 个文件拉取到 {1}。", jobs.Count, localDestRoot));
                        _transferEngine.StartJobs(
                            _activeBackend,
                            jobs,
                            (ConflictPolicy)_cmbConflict.SelectedIndex,
                            (int)_numRetries.Value,
                            null,
                            delegate { SafeInvoke(delegate { LoadLocalDirectory(_txtLocalPath.Text); }); });
                    });
                }
                catch (Exception ex)
                {
                    SafeInvoke(delegate
                    {
                        SetControlsRunningState(false);
                        AppendLog("准备拉取任务失败: " + ex.Message);
                    });
                }
            });
            prep.IsBackground = true;
            prep.SetApartmentState(ApartmentState.MTA);
            prep.Start();
        }

        private void DeleteSelectedRemote()
        {
            if (_activeBackend == null || !_activeBackend.IsConnected || _lvRemote.SelectedItems.Count == 0) return;
            if (MessageBox.Show(this,
                string.Format("确定永久删除手机上选中的 {0} 个项目吗？此操作不可恢复。", _lvRemote.SelectedItems.Count),
                "确认删除", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                return;
            }
            for (int i = 0; i < _lvRemote.SelectedItems.Count; i++)
            {
                RemoteEntry re = _lvRemote.SelectedItems[i].Tag as RemoteEntry;
                if (re != null)
                {
                    try { _activeBackend.DeleteObject(re); }
                    catch (Exception ex) { AppendLog("删除失败 (" + re.Name + "): " + ex.Message); }
                }
            }
            RefreshCurrentRemoteDirectory();
        }

        private void PopulateRulesList()
        {
            _lvRules.BeginUpdate();
            _lvRules.Items.Clear();
            for (int i = 0; i < _config.BackupRules.Count; i++)
            {
                BackupRule r = _config.BackupRules[i];
                ListViewItem lvi = new ListViewItem(r.Name);
                lvi.Checked = r.Enabled;
                lvi.Tag = r;
                lvi.SubItems.Add(r.AndroidPath);
                lvi.SubItems.Add(r.WindowsPath);
                lvi.SubItems.Add(r.Mode == BackupMode.Mirror
                    ? "完全一致镜像 (手机删则电脑删)"
                    : "保留已有备份 (手机删也保留)");
                lvi.SubItems.Add(string.IsNullOrEmpty(r.LastBackupTimeUtc) ? "从未备份" : r.LastBackupTimeUtc);
                _lvRules.Items.Add(lvi);
            }
            _lvRules.EndUpdate();
        }

        private void OnRuleItemChecked(object sender, ItemCheckedEventArgs e)
        {
            BackupRule r = e.Item.Tag as BackupRule;
            if (r != null && r.Enabled != e.Item.Checked)
            {
                r.Enabled = e.Item.Checked;
                ConfigStore.SaveConfig(_config);
            }
        }

        private void AddBackupRule()
        {
            using (BackupRuleDialog dlg = new BackupRuleDialog(_activeBackend, null))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _config.BackupRules.Add(dlg.ResultRule);
                    ConfigStore.SaveConfig(_config);
                    PopulateRulesList();
                }
            }
        }

        private void EditSelectedBackupRule()
        {
            if (_lvRules.SelectedItems.Count != 1) return;
            BackupRule target = _lvRules.SelectedItems[0].Tag as BackupRule;
            if (target == null) return;

            using (BackupRuleDialog dlg = new BackupRuleDialog(_activeBackend, target))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    int idx = _config.BackupRules.IndexOf(target);
                    if (idx >= 0) _config.BackupRules[idx] = dlg.ResultRule;
                    ConfigStore.SaveConfig(_config);
                    PopulateRulesList();
                }
            }
        }

        private void DeleteSelectedBackupRule()
        {
            if (_lvRules.SelectedItems.Count != 1) return;
            BackupRule target = _lvRules.SelectedItems[0].Tag as BackupRule;
            if (target == null) return;

            if (MessageBox.Show(this, "确定删除备份规则 [" + target.Name + "] 吗？(不会删除电脑上已备份的文件)",
                "确认", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                _config.BackupRules.Remove(target);
                ConfigStore.SaveConfig(_config);
                PopulateRulesList();
            }
        }

        private void HandleAutoBackupOnConnect()
        {
            AutoBackupTrigger trig = (AutoBackupTrigger)_config.AutoBackupTriggerIndex;
            if (trig == AutoBackupTrigger.ManualOnly || _config.BackupRules.Count == 0) return;

            bool hasEnabled = false;
            for (int i = 0; i < _config.BackupRules.Count; i++)
            {
                if (_config.BackupRules[i].Enabled) { hasEnabled = true; break; }
            }
            if (!hasEnabled) return;

            AppendLog("检测到手机已接入，按设置触发自动增量扫描...");
            _tabs.SelectedIndex = 1;
            ScanIncrementalBackupAsync(trig == AutoBackupTrigger.AutoStartOnConnect);
        }

        private void ScanIncrementalBackupAsync(bool autoRunAfterScan)
        {
            if (_activeBackend == null || !_activeBackend.IsConnected)
            {
                MessageBox.Show(this, "请先连接安卓设备并选择「文件传输 / MTP」。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (_isScanning || _transferEngine.IsRunning) return;

            _isScanning = true;
            _scanCts = new CancellationTokenSource();
            CancellationToken token = _scanCts.Token;
            SetControlsRunningState(true);
            _lblCurrentFile.Text = "正在扫描手机与本地增量差异...";
            _lblDiffSummary.Text = "正在扫描中，请保持手机屏幕常亮或数据线稳定...";

            Thread t = new Thread(delegate()
            {
                try
                {
                    IncrementalBackupScanResult res = IncrementalBackupEngine.ScanRules(
                        _activeBackend,
                        _config.BackupRules,
                        AppendLog,
                        delegate(int count, string curPath)
                        {
                            SafeInvoke(delegate
                            {
                                _lblCurrentFile.Text = string.Format("正在扫描 ({0} 个文件): {1}", count, curPath);
                            });
                        },
                        token);

                    SafeInvoke(delegate
                    {
                        _isScanning = false;
                        SetControlsRunningState(false);
                        _allDiffItems = res.Items;
                        _lastSummary = res.Summary;
                        UpdateDiffSummaryLabel(res.Summary);
                        ApplyDiffFilter();
                        _lblCurrentFile.Text = "增量扫描完成。";

                        if (autoRunAfterScan)
                        {
                            if (res.Summary.HasPendingChanges)
                            {
                                StartIncrementalBackup();
                            }
                            else
                            {
                                AppendLog("自动扫描完成：所有备份路径均已是最新状态，无需传输。");
                            }
                        }
                        else if (_config.AutoBackupTriggerIndex == (int)AutoBackupTrigger.ScanAndPromptOnConnect && res.Summary.HasPendingChanges)
                        {
                            if (MessageBox.Show(this,
                                string.Format("增量扫描发现变化：新增 {0} 个、更新 {1} 个、镜像清理 {2} 个，共需传输 {3}。\n是否立即开始增量备份？",
                                    res.Summary.AddCount, res.Summary.UpdateCount, res.Summary.DeleteLocalCount,
                                    PathUtils.FormatBytes(res.Summary.TransferBytes)),
                                "自动增量备份提示", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                            {
                                StartIncrementalBackup();
                            }
                        }
                    });
                }
                catch (OperationCanceledException)
                {
                    SafeInvoke(delegate
                    {
                        _isScanning = false;
                        SetControlsRunningState(false);
                        _lblDiffSummary.Text = "扫描已取消。";
                        _lblCurrentFile.Text = "就绪";
                    });
                }
                catch (Exception ex)
                {
                    SafeInvoke(delegate
                    {
                        _isScanning = false;
                        SetControlsRunningState(false);
                        _lblDiffSummary.Text = "扫描失败: " + ex.Message;
                        AppendLog("增量扫描失败: " + ex.Message);
                    });
                }
            });
            t.IsBackground = true;
            t.SetApartmentState(ApartmentState.MTA);
            t.Start();
        }

        private void UpdateDiffSummaryLabel(DiffSummary s)
        {
            _lblDiffSummary.Text = string.Format(
                "手机共 {0:N0} 文件 ({1}) | 新增 {2} ({3}) | 更新 {4} ({5}) | 跳过未变 {6:N0} | 镜像待删 {7} | 保留已删 {8}",
                s.TotalRemoteFiles, PathUtils.FormatBytes(s.TotalRemoteBytes),
                s.AddCount, PathUtils.FormatBytes(s.AddBytes),
                s.UpdateCount, PathUtils.FormatBytes(s.UpdateBytes),
                s.SkipUnchangedCount, s.DeleteLocalCount, s.KeepLocalDeletedCount);
        }

        private void ApplyDiffFilter()
        {
            int mode = _cmbDiffFilter.SelectedIndex;
            _filteredDiffItems = new List<DiffItem>();
            for (int i = 0; i < _allDiffItems.Count; i++)
            {
                DiffItem d = _allDiffItems[i];
                if (mode == 0)
                {
                    if (d.Action != DiffAction.SkipUnchanged) _filteredDiffItems.Add(d);
                }
                else if (mode == 1)
                {
                    _filteredDiffItems.Add(d);
                }
                else if (mode == 2)
                {
                    if (d.Action == DiffAction.Add || d.Action == DiffAction.Update) _filteredDiffItems.Add(d);
                }
                else if (mode == 3)
                {
                    if (d.Action == DiffAction.DeleteLocal || d.Action == DiffAction.KeepLocalDeleted) _filteredDiffItems.Add(d);
                }
            }
            _lvDiff.VirtualListSize = _filteredDiffItems.Count;
            _lvDiff.Invalidate();
        }

        private void OnRetrieveDiffVirtualItem(object sender, RetrieveVirtualItemEventArgs e)
        {
            if (e.ItemIndex < 0 || e.ItemIndex >= _filteredDiffItems.Count) return;
            DiffItem d = _filteredDiffItems[e.ItemIndex];

            string actionText;
            Color fg = UiTheme.TextPrimary;
            if (d.Action == DiffAction.Add) { actionText = "➕ 新增拉取"; fg = UiTheme.AccentBlue; }
            else if (d.Action == DiffAction.Update) { actionText = "🔄 覆盖更新"; fg = Color.FromArgb(0, 78, 152); }
            else if (d.Action == DiffAction.DeleteLocal) { actionText = "🗑 镜像删除"; fg = UiTheme.AccentRed; }
            else if (d.Action == DiffAction.KeepLocalDeleted) { actionText = "🛡 保留已删"; fg = UiTheme.AccentGreen; }
            else { actionText = "⏭ 未变化"; fg = UiTheme.TextSecondary; }

            ListViewItem lvi = new ListViewItem(actionText);
            lvi.ForeColor = fg;
            lvi.SubItems.Add(d.Rule != null ? d.Rule.Name : "");
            lvi.SubItems.Add(d.RelativePath);
            long sz = d.Action == DiffAction.DeleteLocal || d.Action == DiffAction.KeepLocalDeleted ? d.LocalSize : d.RemoteSize;
            lvi.SubItems.Add(PathUtils.FormatBytes(sz));
            lvi.SubItems.Add(d.Reason);
            e.Item = lvi;
        }

        private void StartIncrementalBackup()
        {
            if (_activeBackend == null || !_activeBackend.IsConnected)
            {
                MessageBox.Show(this, "请先连接安卓设备。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (_transferEngine.IsRunning) return;

            if (_allDiffItems.Count == 0)
            {
                ScanIncrementalBackupAsync(true);
                return;
            }

            if (!_lastSummary.HasPendingChanges)
            {
                MessageBox.Show(this, "所有路径均已是最新状态，没有需要新增、更新或镜像清理的文件。", "增量备份", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            List<TransferJobItem> jobs = IncrementalBackupEngine.BuildTransferJobs(_allDiffItems);
            Dictionary<string, Dictionary<string, ManifestEntry>> manCache = IncrementalBackupEngine.PrepareManifestLookup(_config.BackupRules);
            Dictionary<string, int> dirtyCounters = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            SetControlsRunningState(true);
            _sparkline.ClearSamples();
            AppendLog(string.Format("开始执行增量备份: 传输 {0} 个文件 ({1})，镜像清理 {2} 个文件。",
                jobs.Count, PathUtils.FormatBytes(_lastSummary.TransferBytes), _lastSummary.DeleteLocalCount));

            _transferEngine.StartJobs(
                _activeBackend,
                jobs,
                ConflictPolicy.OverwriteAll,
                (int)_numRetries.Value,
                delegate(TransferJobItem succeeded)
                {
                    IncrementalBackupEngine.RecordSucceededBackupItem(succeeded, manCache, dirtyCounters, false);
                },
                delegate
                {
                    IncrementalBackupEngine.ApplyMirrorDeletionsAndFinalize(_config.BackupRules, _allDiffItems, manCache, AppendLog);
                    ConfigStore.SaveConfig(_config);
                    SafeInvoke(delegate
                    {
                        PopulateRulesList();
                        _allDiffItems.Clear();
                        _filteredDiffItems.Clear();
                        _lvDiff.VirtualListSize = 0;
                        _lblDiffSummary.Text = "增量备份已完成！可随时再次点击「扫描增量差异」验证。";
                    });
                });
        }

        private void OnTransferProgress(TransferProgressSnapshot snap)
        {
            SafeInvoke(delegate
            {
                if (snap.IsRunning)
                {
                    _lblCurrentFile.Text = string.Format("{0}: {1}", snap.PhaseText, snap.CurrentFileName);
                    int curPct = snap.CurrentFileTotalBytes > 0
                        ? (int)Math.Min(1000, snap.CurrentFileBytesDone * 1000L / snap.CurrentFileTotalBytes)
                        : 0;
                    _pbCurrent.Value = curPct;
                    _pbCurrent.OverlayText = snap.CurrentFileTotalBytes > 0
                        ? string.Format("{0} / {1} ({2:F1}%)",
                            PathUtils.FormatBytes(snap.CurrentFileBytesDone),
                            PathUtils.FormatBytes(snap.CurrentFileTotalBytes),
                            curPct / 10.0)
                        : "处理中...";

                    int totPct = snap.TotalBytes > 0
                        ? (int)Math.Min(1000, snap.TotalBytesDone * 1000L / snap.TotalBytes)
                        : (snap.TotalFiles > 0 ? snap.CompletedFiles * 1000 / snap.TotalFiles : 0);
                    _pbTotal.Value = totPct;
                    _pbTotal.BarColor = snap.IsPaused ? UiTheme.AccentAmber : UiTheme.AccentBlue;
                    _pbTotal.OverlayText = string.Format("{0:F1}%", totPct / 10.0);

                    _lblTotalProgress.Text = string.Format("总进度: {0}/{1} 文件 ({2} / {3}) | 跳过 {4} | 失败 {5}",
                        snap.CompletedFiles, snap.TotalFiles,
                        PathUtils.FormatBytes(snap.TotalBytesDone), PathUtils.FormatBytes(snap.TotalBytes),
                        snap.SkippedFiles, snap.FailedFiles);

                    _lblSpeedNow.Text = "实时速度: " + PathUtils.FormatSpeed(snap.InstantSpeedBytesPerSec);
                    _lblSpeedAvg.Text = "平均速度: " + PathUtils.FormatSpeed(snap.AverageSpeedBytesPerSec);
                    _lblElapsed.Text = "已用时间: " + PathUtils.FormatDuration(snap.Elapsed);
                    _lblEta.Text = snap.HasValidEta
                        ? "预计剩余时间: " + PathUtils.FormatDuration(snap.EstimatedRemaining)
                        : "预计剩余时间: 计算中...";

                    _sparkline.AddSample(snap.InstantSpeedBytesPerSec);
                }
                else
                {
                    _lblCurrentFile.Text = "状态: " + snap.PhaseText;
                    _pbCurrent.Value = snap.FailedFiles == 0 && snap.TotalFiles > 0 ? 1000 : 0;
                    _pbCurrent.OverlayText = snap.PhaseText;

                    int totPct = snap.TotalBytes > 0
                        ? (int)Math.Min(1000, snap.TotalBytesDone * 1000L / snap.TotalBytes)
                        : (snap.TotalFiles > 0 ? 1000 : 0);
                    _pbTotal.Value = totPct;
                    _pbTotal.BarColor = snap.FailedFiles > 0 ? UiTheme.AccentAmber : UiTheme.AccentGreen;
                    _pbTotal.OverlayText = string.Format("{0:F1}%", totPct / 10.0);

                    _lblTotalProgress.Text = string.Format("总进度: {0}/{1} 文件 ({2} / {3}) | 跳过 {4} | 失败 {5}",
                        snap.CompletedFiles, snap.TotalFiles,
                        PathUtils.FormatBytes(snap.TotalBytesDone), PathUtils.FormatBytes(snap.TotalBytes),
                        snap.SkippedFiles, snap.FailedFiles);

                    _lblSpeedNow.Text = "实时速度: 0.0 MB/s";
                    _lblSpeedAvg.Text = "平均速度: " + PathUtils.FormatSpeed(snap.AverageSpeedBytesPerSec);
                    _lblElapsed.Text = "总耗时: " + PathUtils.FormatDuration(snap.Elapsed);
                    _lblEta.Text = "预计剩余时间: 0秒";
                }
            });
        }

        private void OnBatchCompleted(List<FailedTransferItem> failures, bool cancelled)
        {
            SafeInvoke(delegate
            {
                SetControlsRunningState(false);

                _failedItems.Clear();
                if (failures != null) _failedItems.AddRange(failures);
                RefreshFailedListView();

                if (cancelled)
                {
                    AppendLog("任务已被用户停止。");
                }
                else if (_failedItems.Count > 0)
                {
                    AppendLog(string.Format("任务结束，有 {0} 个文件失败，可在「传输日志与失败重试」页一键重试。", _failedItems.Count));
                    _tabs.SelectedIndex = 2;
                }
                else
                {
                    AppendLog("全部传输任务已顺利完成！");
                }
            });
        }

        private void RefreshFailedListView()
        {
            _lvFailed.BeginUpdate();
            _lvFailed.Items.Clear();
            for (int i = 0; i < _failedItems.Count; i++)
            {
                FailedTransferItem f = _failedItems[i];
                ListViewItem lvi = new ListViewItem(f.Job.DisplayName);
                lvi.SubItems.Add(f.Job.Direction == TransferDirection.PullToPc ? "手机 -> 电脑" : "电脑 -> 手机");
                lvi.SubItems.Add(f.Attempts.ToString());
                lvi.SubItems.Add(f.ErrorMessage);
                lvi.ForeColor = UiTheme.AccentRed;
                _lvFailed.Items.Add(lvi);
            }
            _lvFailed.EndUpdate();
            _btnRetryFailed.Text = string.Format("🔄 重试全部失败项 ({0})", _failedItems.Count);
            _btnRetryFailed.Enabled = _failedItems.Count > 0 && !_transferEngine.IsRunning;
        }

        private void RetryAllFailed()
        {
            if (_failedItems.Count == 0 || _activeBackend == null || _transferEngine.IsRunning) return;
            List<TransferJobItem> retryJobs = new List<TransferJobItem>();
            for (int i = 0; i < _failedItems.Count; i++)
            {
                retryJobs.Add(_failedItems[i].Job);
            }
            SetControlsRunningState(true);
            _sparkline.ClearSamples();
            AppendLog(string.Format("开始重试 {0} 个失败文件...", retryJobs.Count));
            _transferEngine.StartJobs(
                _activeBackend,
                retryJobs,
                ConflictPolicy.OverwriteAll,
                (int)_numRetries.Value,
                null,
                null);
        }

        private void SetControlsRunningState(bool running)
        {
            _btnPush.Enabled = !running;
            _btnPull.Enabled = !running;
            _btnDeleteSelected.Enabled = !running;
            _btnScanBackup.Enabled = !running;
            _btnRunBackup.Enabled = !running;
            _btnRefreshDevices.Enabled = !running;
            _cmbDevices.Enabled = !running;
            _btnPauseResume.Enabled = running && !_isScanning;
            _btnPauseResume.Text = "⏸ 暂停";
            _btnStop.Enabled = running;
            _btnRetryFailed.Enabled = !running && _failedItems.Count > 0;
        }

        private void UpdateTelemetryIdle()
        {
            _pbCurrent.Value = 0;
            _pbCurrent.OverlayText = "0%";
            _pbTotal.Value = 0;
            _pbTotal.OverlayText = "0%";
        }

        private void AppendLog(string msg)
        {
            string line = string.Format("[{0}] {1}", DateTime.Now.ToString("HH:mm:ss"), msg);
            SafeInvoke(delegate
            {
                _logLines.Add(line);
                if (_logLines.Count > 500) _logLines.RemoveAt(0);
                _txtLog.AppendText(line + Environment.NewLine);
            });
        }

        private void ExportLogs(object sender, EventArgs e)
        {
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "日志文件 (*.txt)|*.txt";
                sfd.FileName = "AndroidFastBridge_Log_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt";
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    File.WriteAllLines(sfd.FileName, _logLines.ToArray(), Encoding.UTF8);
                    MessageBox.Show(this, "日志已导出。", "完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
        }

        private void OnAdbSettingsClick(object sender, EventArgs e)
        {
            string detected = AdbBackend.FindAdbExecutable(_config.AdbExePath);
            string msg = string.Format(
                "当前自动检测到的 adb.exe 路径:\n{0}\n\n是否开启「检测到 ADB 时优先使用 ADB 高速引擎」？\n(点击「是」启用，点击「否」仅使用免配置的 MTP 直连；点击「取消」保持不变并可手动指定路径)",
                string.IsNullOrEmpty(detected) ? "未检测到 adb.exe (将使用免配置 MTP 直连)" : detected);

            DialogResult dr = MessageBox.Show(this, msg, "ADB 高速引擎设置", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Information);
            if (dr == DialogResult.Yes)
            {
                _config.PreferAdbWhenAvailable = true;
                if (string.IsNullOrEmpty(detected))
                {
                    using (OpenFileDialog ofd = new OpenFileDialog())
                    {
                        ofd.Title = "选择 adb.exe (可选)";
                        ofd.Filter = "adb.exe|adb.exe|所有文件|*.*";
                        if (ofd.ShowDialog(this) == DialogResult.OK)
                        {
                            _config.AdbExePath = ofd.FileName;
                        }
                    }
                }
                ConfigStore.SaveConfig(_config);
                RefreshDevicesAsync(false);
            }
            else if (dr == DialogResult.No)
            {
                _config.PreferAdbWhenAvailable = false;
                ConfigStore.SaveConfig(_config);
                RefreshDevicesAsync(false);
            }
        }

        private string PromptInput(string title, string prompt, string defaultValue)
        {
            using (Form f = new Form())
            {
                f.AutoScaleMode = AutoScaleMode.None;
                f.Text = title;
                f.ClientSize = UiTheme.Sz(390, 125);
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterParent;
                f.MaximizeBox = false;
                f.MinimizeBox = false;
                f.Font = UiTheme.MainFont;

                Label lbl = new Label(); lbl.Text = prompt; lbl.SetBounds(UiTheme.S(14), UiTheme.S(14), UiTheme.S(360), UiTheme.S(22));
                TextBox txt = new TextBox(); txt.Text = defaultValue; txt.SetBounds(UiTheme.S(14), UiTheme.S(40), UiTheme.S(360), UiTheme.S(26));
                Button ok = new Button(); ok.Text = "确定"; ok.SetBounds(UiTheme.S(198), UiTheme.S(80), UiTheme.S(84), UiTheme.S(30)); ok.DialogResult = DialogResult.OK;
                Button cancel = new Button(); cancel.Text = "取消"; cancel.SetBounds(UiTheme.S(290), UiTheme.S(80), UiTheme.S(84), UiTheme.S(30)); cancel.DialogResult = DialogResult.Cancel;
                UiTheme.StylePrimaryButton(ok);
                UiTheme.StyleSecondaryButton(cancel);
                f.Controls.AddRange(new Control[] { lbl, txt, ok, cancel });
                f.AcceptButton = ok;
                f.CancelButton = cancel;
                return f.ShowDialog(this) == DialogResult.OK ? txt.Text.Trim() : string.Empty;
            }
        }

        private void SafeInvoke(Action action)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(action); } catch { }
            }
            else
            {
                action();
            }
        }

        private void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (_transferEngine.IsRunning)
            {
                if (MessageBox.Show(this, "传输任务正在进行中，确定停止并退出吗？", "确认退出",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
                _transferEngine.Cancel();
            }
            if (_scanCts != null) _scanCts.Cancel();
            ConfigStore.SaveConfig(_config);
            DisconnectActiveBackend();
        }
    }
}
