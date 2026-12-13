using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace AndroidFastBridge
{
    public class BackupRuleDialog : Form
    {
        private readonly IAndroidBackend _backend;
        private readonly TextBox _txtName;
        private readonly TextBox _txtAndroidPath;
        private readonly TextBox _txtWindowsPath;
        private readonly RadioButton _rbAdditive;
        private readonly RadioButton _rbMirror;
        private readonly CheckBox _chkRecycleBin;
        private readonly CheckBox _chkIgnoreTemp;
        private readonly CheckBox _chkEnabled;

        public BackupRule ResultRule { get; private set; }

        public BackupRuleDialog(IAndroidBackend backend, BackupRule existing)
        {
            _backend = backend;
            ResultRule = existing != null ? existing.Clone() : new BackupRule();

            this.AutoScaleMode = AutoScaleMode.None;
            this.Text = existing != null ? "编辑增量备份路径规则" : "添加增量备份路径规则";
            this.ClientSize = UiTheme.Sz(620, 480);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.StartPosition = FormStartPosition.CenterParent;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.Font = UiTheme.MainFont;
            this.BackColor = UiTheme.BgWindow;

            int y = UiTheme.S(16);
            int lblX = UiTheme.S(18);
            int lblW = UiTheme.S(130);
            int inpX = UiTheme.S(152);
            int inpW = UiTheme.S(330);
            int btnX = UiTheme.S(490);
            int btnW = UiTheme.S(110);

            Label lblName = new Label();
            lblName.Text = "规则名称:";
            lblName.SetBounds(lblX, y + UiTheme.S(3), lblW, UiTheme.S(24));
            _txtName = new TextBox();
            _txtName.SetBounds(inpX, y, inpW + UiTheme.S(118), UiTheme.S(26));
            _txtName.Text = ResultRule.Name;
            this.Controls.Add(lblName);
            this.Controls.Add(_txtName);
            y += UiTheme.S(38);

            Label lblAndroid = new Label();
            lblAndroid.Text = "安卓手机源路径:";
            lblAndroid.SetBounds(lblX, y + UiTheme.S(3), lblW, UiTheme.S(24));
            _txtAndroidPath = new TextBox();
            _txtAndroidPath.SetBounds(inpX, y, inpW, UiTheme.S(26));
            _txtAndroidPath.Text = ResultRule.AndroidPath;

            Button btnBrowseRemote = new Button();
            btnBrowseRemote.Text = "浏览手机...";
            btnBrowseRemote.SetBounds(btnX, y - UiTheme.S(1), btnW, UiTheme.S(28));
            UiTheme.StyleSecondaryButton(btnBrowseRemote);
            btnBrowseRemote.Enabled = (_backend != null && _backend.IsConnected);
            btnBrowseRemote.Click += delegate
            {
                using (RemoteFolderPickerDialog dlg = new RemoteFolderPickerDialog(_backend, _txtAndroidPath.Text))
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK)
                    {
                        _txtAndroidPath.Text = dlg.SelectedAndroidPath;
                        if (_txtName.Text == "新建备份规则" || string.IsNullOrEmpty(_txtName.Text.Trim()))
                        {
                            _txtName.Text = PathUtils.NormalizeAndroidRelativePath(dlg.SelectedAndroidPath);
                        }
                    }
                }
            };
            this.Controls.Add(lblAndroid);
            this.Controls.Add(_txtAndroidPath);
            this.Controls.Add(btnBrowseRemote);
            y += UiTheme.S(32);

            FlowLayoutPanel presetPanel = new FlowLayoutPanel();
            presetPanel.SetBounds(inpX - UiTheme.S(2), y, UiTheme.S(450), UiTheme.S(30));
            string[] presets = new string[] { "/DCIM/Camera", "/Pictures", "/Movies", "/Music", "/Download" };
            for (int i = 0; i < presets.Length; i++)
            {
                string p = presets[i];
                Button pb = new Button();
                pb.Text = p;
                pb.AutoSize = true;
                pb.Height = UiTheme.S(24);
                pb.Padding = UiTheme.Pad(4, 0, 4, 0);
                pb.Font = UiTheme.SmallFont;
                UiTheme.StyleSecondaryButton(pb);
                pb.Click += delegate
                {
                    _txtAndroidPath.Text = p;
                    if (_txtName.Text == "新建备份规则" || string.IsNullOrEmpty(_txtName.Text.Trim()))
                    {
                        _txtName.Text = p.TrimStart('/');
                    }
                };
                presetPanel.Controls.Add(pb);
            }
            this.Controls.Add(presetPanel);
            y += UiTheme.S(36);

            Label lblWin = new Label();
            lblWin.Text = "Windows 目标目录:";
            lblWin.SetBounds(lblX, y + UiTheme.S(3), lblW, UiTheme.S(24));
            _txtWindowsPath = new TextBox();
            _txtWindowsPath.SetBounds(inpX, y, inpW, UiTheme.S(26));
            _txtWindowsPath.Text = ResultRule.WindowsPath;

            Button btnBrowseWin = new Button();
            btnBrowseWin.Text = "选择目录...";
            btnBrowseWin.SetBounds(btnX, y - UiTheme.S(1), btnW, UiTheme.S(28));
            UiTheme.StyleSecondaryButton(btnBrowseWin);
            btnBrowseWin.Click += delegate
            {
                using (FolderBrowserDialog fbd = new FolderBrowserDialog())
                {
                    fbd.Description = "选择 Windows 增量备份存放文件夹";
                    if (Directory.Exists(_txtWindowsPath.Text)) fbd.SelectedPath = _txtWindowsPath.Text;
                    if (fbd.ShowDialog(this) == DialogResult.OK)
                    {
                        _txtWindowsPath.Text = fbd.SelectedPath;
                    }
                }
            };
            this.Controls.Add(lblWin);
            this.Controls.Add(_txtWindowsPath);
            this.Controls.Add(btnBrowseWin);
            y += UiTheme.S(42);

            GroupBox grpMode = new GroupBox();
            grpMode.Text = "增量备份策略选项 (手机端删除文件时的处理方式)";
            grpMode.SetBounds(lblX, y, UiTheme.S(582), UiTheme.S(168));
            grpMode.Font = UiTheme.BoldFont;
            grpMode.BackColor = UiTheme.BgCard;

            _rbAdditive = new RadioButton();
            _rbAdditive.Font = UiTheme.BoldFont;
            _rbAdditive.ForeColor = UiTheme.AccentBlue;
            _rbAdditive.Text = "选项二：保留 Windows 上已有的备份 (即使手机端后来删除了文件)";
            _rbAdditive.SetBounds(UiTheme.S(14), UiTheme.S(26), UiTheme.S(552), UiTheme.S(24));

            Label lblAdditiveDesc = new Label();
            lblAdditiveDesc.Font = UiTheme.SmallFont;
            lblAdditiveDesc.ForeColor = UiTheme.TextSecondary;
            lblAdditiveDesc.Text = "仅将手机上新增或修改的文件增量复制到 Windows，永不删除电脑上已经备份过的文件。适合照片/视频长期归档。";
            lblAdditiveDesc.SetBounds(UiTheme.S(34), UiTheme.S(52), UiTheme.S(532), UiTheme.S(36));

            _rbMirror = new RadioButton();
            _rbMirror.Font = UiTheme.BoldFont;
            _rbMirror.ForeColor = UiTheme.AccentAmber;
            _rbMirror.Text = "选项一：保持和手机端目标文件夹完全一致 (双向镜像同步)";
            _rbMirror.SetBounds(UiTheme.S(14), UiTheme.S(92), UiTheme.S(552), UiTheme.S(24));

            Label lblMirrorDesc = new Label();
            lblMirrorDesc.Font = UiTheme.SmallFont;
            lblMirrorDesc.ForeColor = UiTheme.TextSecondary;
            lblMirrorDesc.Text = "增量备份后，如果手机端删除了某些文件，Windows 备份目录中的对应文件也会同步清理，确保两端完全一致。";
            lblMirrorDesc.SetBounds(UiTheme.S(34), UiTheme.S(118), UiTheme.S(532), UiTheme.S(36));

            grpMode.Controls.Add(_rbAdditive);
            grpMode.Controls.Add(lblAdditiveDesc);
            grpMode.Controls.Add(_rbMirror);
            grpMode.Controls.Add(lblMirrorDesc);
            this.Controls.Add(grpMode);
            y += UiTheme.S(178);

            _chkRecycleBin = new CheckBox();
            _chkRecycleBin.Text = "镜像清理时优先移入 Windows 回收站 (防止误删无法恢复)";
            _chkRecycleBin.SetBounds(lblX + UiTheme.S(4), y, UiTheme.S(540), UiTheme.S(24));
            _chkRecycleBin.Checked = ResultRule.UseRecycleBin;
            this.Controls.Add(_chkRecycleBin);
            y += UiTheme.S(28);

            _chkIgnoreTemp = new CheckBox();
            _chkIgnoreTemp.Text = "自动忽略手机系统临时文件 (.trashed-* 回收站缓存 / .pending-* 传输中文件)";
            _chkIgnoreTemp.SetBounds(lblX + UiTheme.S(4), y, UiTheme.S(570), UiTheme.S(24));
            _chkIgnoreTemp.Checked = ResultRule.IgnoreTrashedAndPending;
            this.Controls.Add(_chkIgnoreTemp);
            y += UiTheme.S(28);

            _chkEnabled = new CheckBox();
            _chkEnabled.Text = "启用此备份规则";
            _chkEnabled.SetBounds(lblX + UiTheme.S(4), y, UiTheme.S(260), UiTheme.S(24));
            _chkEnabled.Checked = ResultRule.Enabled;
            this.Controls.Add(_chkEnabled);

            if (ResultRule.Mode == BackupMode.Mirror) _rbMirror.Checked = true;
            else _rbAdditive.Checked = true;

            _chkRecycleBin.Enabled = _rbMirror.Checked;
            _rbMirror.CheckedChanged += delegate { _chkRecycleBin.Enabled = _rbMirror.Checked; };

            Button btnSave = new Button();
            btnSave.Text = "保存规则";
            btnSave.SetBounds(UiTheme.S(406), UiTheme.S(432), UiTheme.S(98), UiTheme.S(32));
            UiTheme.StylePrimaryButton(btnSave);
            btnSave.Click += OnSaveClick;

            Button btnCancel = new Button();
            btnCancel.Text = "取消";
            btnCancel.SetBounds(UiTheme.S(512), UiTheme.S(432), UiTheme.S(88), UiTheme.S(32));
            UiTheme.StyleSecondaryButton(btnCancel);
            btnCancel.Click += delegate
            {
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            };

            this.Controls.Add(btnSave);
            this.Controls.Add(btnCancel);
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            string androidPath = PathUtils.NormalizeAndroidAbsolutePath(_txtAndroidPath.Text);
            string winPath = _txtWindowsPath.Text.Trim();

            if (string.IsNullOrEmpty(androidPath) || androidPath == "/")
            {
                MessageBox.Show(this, "请填写有效的安卓手机源路径，例如 /DCIM/Camera。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (string.IsNullOrEmpty(winPath))
            {
                MessageBox.Show(this, "请选择 Windows 本地备份目标文件夹。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            ResultRule.Name = string.IsNullOrEmpty(_txtName.Text.Trim())
                ? PathUtils.NormalizeAndroidRelativePath(androidPath)
                : _txtName.Text.Trim();
            ResultRule.AndroidPath = androidPath;
            ResultRule.WindowsPath = winPath;
            ResultRule.Mode = _rbMirror.Checked ? BackupMode.Mirror : BackupMode.AdditivePreserve;
            ResultRule.UseRecycleBin = _chkRecycleBin.Checked;
            ResultRule.IgnoreTrashedAndPending = _chkIgnoreTemp.Checked;
            ResultRule.Enabled = _chkEnabled.Checked;

            this.DialogResult = DialogResult.OK;
            this.Close();
        }
    }
}
