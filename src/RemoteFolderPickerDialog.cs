using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace AndroidFastBridge
{
    public class RemoteFolderPickerDialog : Form
    {
        private readonly IAndroidBackend _backend;
        private readonly TreeView _tree;
        private readonly TextBox _txtPath;
        private readonly Label _lblStatus;

        public string SelectedAndroidPath { get; private set; }

        public RemoteFolderPickerDialog(IAndroidBackend backend, string initialPath)
        {
            _backend = backend;
            SelectedAndroidPath = PathUtils.NormalizeAndroidAbsolutePath(initialPath);

            this.AutoScaleMode = AutoScaleMode.None;
            this.Text = "选择安卓手机目录";
            this.Size = UiTheme.Sz(560, 500);
            this.StartPosition = FormStartPosition.CenterParent;
            this.Font = UiTheme.MainFont;
            this.BackColor = UiTheme.BgWindow;
            this.MinimizeBox = false;
            this.MaximizeBox = false;

            Panel topPanel = new Panel();
            topPanel.Dock = DockStyle.Top;
            topPanel.Height = UiTheme.S(76);
            topPanel.Padding = UiTheme.Pad(12, 10, 12, 6);
            topPanel.BackColor = UiTheme.BgCard;

            Label lblHint = new Label();
            lblHint.Text = "快捷常用目录 (也可在下方展开选择任意目录):";
            lblHint.Dock = DockStyle.Top;
            lblHint.Height = UiTheme.S(22);
            lblHint.ForeColor = UiTheme.TextSecondary;

            FlowLayoutPanel quickBar = new FlowLayoutPanel();
            quickBar.Dock = DockStyle.Fill;
            quickBar.FlowDirection = FlowDirection.LeftToRight;
            string[] presets = new string[] { "/DCIM/Camera", "/Pictures", "/Movies", "/Music", "/Download" };
            for (int i = 0; i < presets.Length; i++)
            {
                string p = presets[i];
                Button qb = new Button();
                qb.Text = p;
                qb.AutoSize = true;
                qb.Height = UiTheme.S(28);
                qb.Padding = UiTheme.Pad(6, 0, 6, 0);
                UiTheme.StyleSecondaryButton(qb);
                qb.Click += delegate
                {
                    _txtPath.Text = p;
                };
                quickBar.Controls.Add(qb);
            }

            topPanel.Controls.Add(quickBar);
            topPanel.Controls.Add(lblHint);

            _tree = new TreeView();
            _tree.Dock = DockStyle.Fill;
            _tree.BorderStyle = BorderStyle.FixedSingle;
            _tree.HideSelection = false;
            _tree.ItemHeight = UiTheme.S(22);
            _tree.BeforeExpand += OnBeforeExpand;
            _tree.AfterSelect += OnAfterSelect;

            Panel bottomPanel = new Panel();
            bottomPanel.Dock = DockStyle.Bottom;
            bottomPanel.Height = UiTheme.S(98);
            bottomPanel.Padding = UiTheme.Pad(12, 8, 12, 10);
            bottomPanel.BackColor = UiTheme.BgCard;

            _txtPath = new TextBox();
            _txtPath.Dock = DockStyle.Top;
            _txtPath.Text = SelectedAndroidPath;

            _lblStatus = new Label();
            _lblStatus.Dock = DockStyle.Top;
            _lblStatus.Height = UiTheme.S(22);
            _lblStatus.Padding = UiTheme.Pad(0, 3, 0, 0);
            _lblStatus.ForeColor = UiTheme.TextSecondary;
            _lblStatus.Text = "正在加载手机存储根目录...";

            FlowLayoutPanel btnPanel = new FlowLayoutPanel();
            btnPanel.Dock = DockStyle.Bottom;
            btnPanel.Height = UiTheme.S(36);
            btnPanel.FlowDirection = FlowDirection.RightToLeft;

            Button btnOk = new Button();
            btnOk.Text = "确定选择";
            btnOk.Size = UiTheme.Sz(102, 30);
            UiTheme.StylePrimaryButton(btnOk);
            btnOk.Click += delegate
            {
                SelectedAndroidPath = PathUtils.NormalizeAndroidAbsolutePath(_txtPath.Text);
                this.DialogResult = DialogResult.OK;
                this.Close();
            };

            Button btnCancel = new Button();
            btnCancel.Text = "取消";
            btnCancel.Size = UiTheme.Sz(84, 30);
            UiTheme.StyleSecondaryButton(btnCancel);
            btnCancel.Click += delegate
            {
                this.DialogResult = DialogResult.Cancel;
                this.Close();
            };

            btnPanel.Controls.Add(btnOk);
            btnPanel.Controls.Add(btnCancel);

            bottomPanel.Controls.Add(btnPanel);
            bottomPanel.Controls.Add(_lblStatus);
            bottomPanel.Controls.Add(_txtPath);

            this.Controls.Add(_tree);
            this.Controls.Add(topPanel);
            this.Controls.Add(bottomPanel);

            this.Shown += delegate { LoadRoots(); };
        }

        private class NodeTag
        {
            public string ObjectId;
            public string RelativePath;
            public bool Loaded;
        }

        private void LoadRoots()
        {
            _tree.Nodes.Clear();
            try
            {
                List<StorageRootInfo> storages = _backend.GetStorages();
                for (int i = 0; i < storages.Count; i++)
                {
                    StorageRootInfo s = storages[i];
                    TreeNode node = new TreeNode(s.DisplayLabel);
                    NodeTag tag = new NodeTag();
                    tag.ObjectId = s.ObjectId;
                    tag.RelativePath = storages.Count > 1 && i > 0 ? "/" + s.Name : string.Empty;
                    tag.Loaded = false;
                    node.Tag = tag;
                    node.Nodes.Add(new TreeNode("加载中..."));
                    _tree.Nodes.Add(node);
                }
                if (_tree.Nodes.Count > 0)
                {
                    _tree.Nodes[0].Expand();
                }
                _lblStatus.Text = "请选择手机上的目标文件夹。";
            }
            catch (Exception ex)
            {
                _lblStatus.Text = "读取手机目录失败: " + ex.Message;
            }
        }

        private void OnBeforeExpand(object sender, TreeViewCancelEventArgs e)
        {
            NodeTag tag = e.Node.Tag as NodeTag;
            if (tag == null || tag.Loaded) return;

            e.Node.Nodes.Clear();
            try
            {
                Cursor.Current = Cursors.WaitCursor;
                List<RemoteEntry> children = _backend.ListChildren(tag.ObjectId);
                for (int i = 0; i < children.Count; i++)
                {
                    if (!children[i].IsDirectory) continue;
                    TreeNode child = new TreeNode(children[i].Name);
                    NodeTag ctag = new NodeTag();
                    ctag.ObjectId = children[i].ObjectId;
                    ctag.RelativePath = string.IsNullOrEmpty(tag.RelativePath)
                        ? "/" + children[i].Name
                        : tag.RelativePath + "/" + children[i].Name;
                    ctag.Loaded = false;
                    child.Tag = ctag;
                    child.Nodes.Add(new TreeNode("加载中..."));
                    e.Node.Nodes.Add(child);
                }
                tag.Loaded = true;
            }
            catch (Exception ex)
            {
                _lblStatus.Text = "展开目录失败: " + ex.Message;
            }
            finally
            {
                Cursor.Current = Cursors.Default;
            }
        }

        private void OnAfterSelect(object sender, TreeViewEventArgs e)
        {
            NodeTag tag = e.Node.Tag as NodeTag;
            if (tag == null) return;
            _txtPath.Text = string.IsNullOrEmpty(tag.RelativePath) ? "/" : tag.RelativePath;
        }
    }
}
