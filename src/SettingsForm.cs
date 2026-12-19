using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Saber
{
    internal class SettingsForm : Form
    {
        public AppSettings Result;
        private readonly AppSettings _draft;
        private readonly TextBox _txtSnow;
        private readonly TextBox _txtSurf;
        private readonly TextBox _txtVoice;
        private readonly TextBox _txtNode;
        private readonly TextBox _txtDsh;
        private readonly CheckBox _chkOpenQQ;
        private readonly CheckBox _chkAutoRestart;
        private readonly CheckBox _chkCloseTray;
        private readonly CheckBox _chkMinTray;
        private readonly CheckBox _chkShowArt;
        private readonly CheckBox _chkChatter;
        private bool _componentsChanged;

        public bool ComponentsChanged { get { return _componentsChanged; } }

        public SettingsForm(AppSettings current, string portSummary)
        {
            _draft = Clone(current);
            Theme.SetupForm(this);
            Text = "设置";
            Font = Theme.F9;
            BackColor = Theme.Bg;
            ClientSize = new Size(720, 664);
            MinimumSize = new Size(680, 600);
            StartPosition = FormStartPosition.CenterParent;
            Icon = SystemIcons.Application;
            DoubleBuffered = true;

            var header = new Panel { Dock = DockStyle.Top, Height = 72, BackColor = Color.White };
            header.Paint += delegate (object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Theme.Border, 1))
                    e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
            };
            var title = new Label
            {
                Text = "设置",
                Font = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold),
                ForeColor = Theme.Text,
                BackColor = Color.White,
                AutoSize = true,
                Location = new Point(22, 10)
            };
            var sub = new Label
            {
                Text = "路径改动后立即生效；端口从各配置文件读取，无需在这里改。",
                Font = Theme.F85,
                ForeColor = Theme.Muted,
                BackColor = Color.White,
                AutoSize = true,
                Location = new Point(24, 44)
            };
            header.Controls.Add(title);
            header.Controls.Add(sub);

            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg, Padding = new Padding(22, 14, 22, 14) };
            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 3,
                RowCount = 17,
                BackColor = Theme.Bg
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 452));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));

            int row = 0;
            AddSection(table, "程序路径", ref row);
            _txtSnow = AddPathRow(table, ref row, "SnowLuma", _draft.Paths.SnowLuma, true);
            _txtSurf = AddPathRow(table, ref row, "SurfCore", _draft.Paths.SurfCore, true);
            _txtVoice = AddPathRow(table, ref row, "语音包", _draft.Paths.VoicePack, true);
            _txtNode = AddPathRow(table, ref row, "Node 可执行", _draft.Paths.Node, false);
            _txtDsh = AddPathRow(table, ref row, "DSH 安装目录", _draft.Paths.DshDesktop, true);

            AddSection(table, "启动行为", ref row);
            _chkOpenQQ = AddCheck(table, ref row, "启动完成后打开 QQ 网页（WebUI 5099）", _draft.OpenQQOnStart);
            _chkAutoRestart = AddCheck(table, ref row, "桥接意外退出时自动重启（最多 5 次）", _draft.AutoRestartBridge);
            _chkCloseTray = AddCheck(table, ref row, "点关闭按钮时最小化到系统托盘", _draft.CloseToTray);
            _chkMinTray = AddCheck(table, ref row, "最小化时收进系统托盘", _draft.MinimizeToTray);

            AddSection(table, "外观与互动", ref row);
            _chkShowArt = AddCheck(table, ref row, "显示背景插画与头像（assets\\saber.jpg）", _draft.ShowArt);
            _chkChatter = AddCheck(table, ref row, "允许 Saber 冒泡说话（情境提示与摸头）", _draft.SaberChatter);

            AddSection(table, "端口", ref row);
            var portLabel = new Label
            {
                Text = portSummary + "\n这些端口由 SurfCore/语音包的配置文件决定；要改端口请改对应配置，再重启控制台。",
                Font = Theme.F85,
                ForeColor = Theme.Muted,
                BackColor = Theme.Bg,
                AutoSize = false,
                Height = 40,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 0, 10)
            };
            table.Controls.Add(portLabel, 0, row);
            table.SetColumnSpan(portLabel, 3);
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            row++;

            scroll.Controls.Add(table);

            var footer = new Panel { Dock = DockStyle.Bottom, Height = 60, BackColor = Color.White };
            footer.Paint += delegate (object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Theme.Border, 1))
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };
            var btnDetect = new ModernButton { Text = "自动检测", Size = new Size(92, 30), Font = Theme.F9 };
            btnDetect.MakeOutline(Theme.Border, Color.FromArgb(51, 65, 85));
            btnDetect.Click += delegate { AutoDetect(); };
            var btnComponents = new ModernButton { Text = "获取外部组件", Size = new Size(108, 30), Font = Theme.F9 };
            btnComponents.MakeOutline(Theme.Border, Theme.Primary);
            btnComponents.Click += delegate { OpenComponents(); };
            btnDetect.AccessibleName = "自动检测组件路径";
            btnComponents.AccessibleName = "获取外部组件";
            footer.Controls.Add(btnComponents);
            var btnCancel = new ModernButton { Text = "取消", Size = new Size(80, 30), Font = Theme.F9 };
            btnCancel.MakeOutline(Theme.Border, Color.FromArgb(51, 65, 85));
            btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            var btnSave = new ModernButton { Text = "保存", Size = new Size(80, 30), Font = Theme.F9 };
            btnSave.FillColor = Theme.Primary;
            btnSave.Click += delegate { SaveAndClose(); };
            btnCancel.AccessibleName = "取消设置";
            btnSave.AccessibleName = "保存设置";
            footer.Controls.Add(btnDetect);
            footer.Controls.Add(btnCancel);
            footer.Controls.Add(btnSave);
            footer.Resize += delegate
            {
                btnSave.Location = new Point(footer.Width - Theme.S(footer, 20) - btnSave.Width, Theme.S(footer, 14));
                btnCancel.Location = new Point(btnSave.Left - Theme.S(footer, 8) - btnCancel.Width, Theme.S(footer, 14));
                btnDetect.Location = new Point(Theme.S(footer, 20), Theme.S(footer, 14));
                btnComponents.Location = new Point(btnDetect.Right + Theme.S(footer, 8), Theme.S(footer, 14));
            };

            Controls.Add(scroll);
            Controls.Add(footer);
            Controls.Add(header);
            CancelButton = btnCancel;
            AcceptButton = btnSave;
            Theme.ApplyTestScale(this);
        }

        private static AppSettings Clone(AppSettings s)
        {
            var c = new AppSettings();
            if (s.Paths != null)
            {
                c.Paths.SnowLuma = s.Paths.SnowLuma;
                c.Paths.SurfCore = s.Paths.SurfCore;
                c.Paths.VoicePack = s.Paths.VoicePack;
                c.Paths.Node = s.Paths.Node;
                c.Paths.DshDesktop = s.Paths.DshDesktop;
            }
            c.OpenQQOnStart = s.OpenQQOnStart;
            c.AutoRestartBridge = s.AutoRestartBridge;
            c.CloseToTray = s.CloseToTray;
            c.MinimizeToTray = s.MinimizeToTray;
            c.ShowArt = s.ShowArt;
            c.SaberChatter = s.SaberChatter;
            c.Bond = s.Bond;
            c.LastDshUrl = s.LastDshUrl;
            return c;
        }

        private void AddSection(TableLayoutPanel table, string text, ref int row)
        {
            var label = new Label
            {
                Text = text.ToUpperInvariant(),
                Font = Theme.F85,
                ForeColor = Theme.Slate,
                BackColor = Theme.Bg,
                AutoSize = false,
                Height = 16,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, row == 0 ? 0 : 12, 0, 8)
            };
            table.Controls.Add(label, 0, row);
            table.SetColumnSpan(label, 3);
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            row++;
        }

        private TextBox AddPathRow(TableLayoutPanel table, ref int row, string label, string value, bool folder)
        {
            var lbl = new Label
            {
                Text = label,
                Font = Theme.F9,
                ForeColor = Theme.Text,
                BackColor = Theme.Bg,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 8, 0)
            };
            var box = new TextBox
            {
                Text = value ?? "",
                Font = Theme.F85,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 6, 4),
                BorderStyle = BorderStyle.FixedSingle
            };
            var btn = new ModernButton { Text = "浏览", Size = new Size(58, 26), Font = Theme.F85, Dock = DockStyle.Fill, Margin = new Padding(0, 1, 0, 3) };
            btn.MakeOutline(Theme.Border, Color.FromArgb(51, 65, 85));
            btn.Click += delegate
            {
                if (folder)
                {
                    using (var d = new FolderBrowserDialog())
                    {
                        d.Description = "选择" + label + "目录";
                        d.SelectedPath = Directory.Exists(box.Text) ? box.Text : "";
                        if (d.ShowDialog(this) == DialogResult.OK) box.Text = d.SelectedPath;
                    }
                }
                else
                {
                    using (var d = new OpenFileDialog())
                    {
                        d.Title = "选择 node.exe";
                        d.Filter = "node.exe|node.exe|可执行文件|*.exe";
                        if (File.Exists(box.Text)) d.InitialDirectory = Path.GetDirectoryName(box.Text);
                        if (d.ShowDialog(this) == DialogResult.OK) box.Text = d.FileName;
                    }
                }
            };
            box.AccessibleName = label + "路径";
            btn.AccessibleName = "浏览 " + label + " 路径";
            table.Controls.Add(lbl, 0, row);
            table.Controls.Add(box, 1, row);
            table.Controls.Add(btn, 2, row);
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            row++;
            return box;
        }

        private CheckBox AddCheck(TableLayoutPanel table, ref int row, string text, bool value)
        {
            var chk = new CheckBox
            {
                AccessibleRole = AccessibleRole.CheckButton,
                Text = text,
                Checked = value,
                Font = Theme.F9,
                ForeColor = Theme.Text,
                BackColor = Theme.Bg,
                AutoSize = false,
                Height = 26,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 2)
            };
            table.Controls.Add(chk, 0, row);
            table.SetColumnSpan(chk, 3);
            table.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            row++;
            return chk;
        }

        private void AutoDetect()
        {
            var p = SettingsStore.DetectAll();
            _txtSnow.Text = p.SnowLuma;
            _txtSurf.Text = p.SurfCore;
            _txtVoice.Text = p.VoicePack;
            _txtNode.Text = p.Node;
            _txtDsh.Text = p.DshDesktop;
        }

        private void SyncDraftFromFields()
        {
            _draft.Paths.SnowLuma = _txtSnow.Text.Trim().Trim('"');
            _draft.Paths.SurfCore = _txtSurf.Text.Trim().Trim('"');
            _draft.Paths.VoicePack = _txtVoice.Text.Trim().Trim('"');
            _draft.Paths.Node = _txtNode.Text.Trim().Trim('"');
            _draft.Paths.DshDesktop = _txtDsh.Text.Trim().Trim('"');
            _draft.OpenQQOnStart = _chkOpenQQ.Checked;
            _draft.AutoRestartBridge = _chkAutoRestart.Checked;
            _draft.CloseToTray = _chkCloseTray.Checked;
            _draft.ShowArt = _chkShowArt.Checked;
            _draft.SaberChatter = _chkChatter.Checked;
            _draft.MinimizeToTray = _chkMinTray.Checked;
        }

        private void SyncFieldsFromDraft()
        {
            _txtSnow.Text = _draft.Paths.SnowLuma ?? "";
            _txtSurf.Text = _draft.Paths.SurfCore ?? "";
            _txtVoice.Text = _draft.Paths.VoicePack ?? "";
            _txtNode.Text = _draft.Paths.Node ?? "";
            _txtDsh.Text = _draft.Paths.DshDesktop ?? "";
        }

        private void OpenComponents()
        {
            SyncDraftFromFields();
            string warning;
            var live = SettingsStore.Load(out warning);
            using (var dlg = new FirstRunDialog(live))
            {
                dlg.ShowDialog(this);
                if (!dlg.SettingsChanged) return;
                _componentsChanged = true;
                if (live.Paths != null)
                {
                    _draft.Paths.SnowLuma = live.Paths.SnowLuma;
                    _draft.Paths.SurfCore = live.Paths.SurfCore;
                    _draft.Paths.VoicePack = live.Paths.VoicePack;
                    _draft.Paths.Node = live.Paths.Node;
                    _draft.Paths.DshDesktop = live.Paths.DshDesktop;
                }
                SyncFieldsFromDraft();
            }
        }

        private void SaveAndClose()
        {
            SyncDraftFromFields();

            if (string.IsNullOrEmpty(_draft.Paths.SnowLuma) || string.IsNullOrEmpty(_draft.Paths.SurfCore) ||
                string.IsNullOrEmpty(_draft.Paths.VoicePack) || string.IsNullOrEmpty(_draft.Paths.Node))
            {
                MessageBox.Show(this, "SnowLuma、SurfCore、语音包、Node 这四项不能为空。", "设置",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var missing = new List<string>();
            if (!Directory.Exists(_draft.Paths.SnowLuma)) missing.Add("SnowLuma 目录");
            if (!Directory.Exists(_draft.Paths.SurfCore)) missing.Add("SurfCore 目录");
            if (!Directory.Exists(_draft.Paths.VoicePack)) missing.Add("语音包目录");
            if (!File.Exists(_draft.Paths.Node)) missing.Add("node.exe");
            if (missing.Count > 0)
            {
                var r = MessageBox.Show(this, "以下路径不存在：\n" + string.Join("\n", missing) +
                    "\n\n仍要保存吗？", "设置", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (r != DialogResult.Yes) return;
            }
            Result = _draft;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

}
