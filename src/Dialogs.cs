using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Saber
{
    internal class CheckItem
    {
        public string Level;
        public string Title;
        public string Detail;
        public string Fix;
        public string FixText;

        public static CheckItem Ok(string title, string detail)
        {
            return new CheckItem { Level = "ok", Title = title, Detail = detail };
        }

        public static CheckItem Info(string title, string detail, string fix, string fixText)
        {
            return new CheckItem { Level = "info", Title = title, Detail = detail, Fix = fix, FixText = fixText };
        }

        public static CheckItem Warn(string title, string detail)
        {
            return new CheckItem { Level = "warn", Title = title, Detail = detail };
        }

        public static CheckItem Warn(string title, string detail, string fix, string fixText)
        {
            return new CheckItem { Level = "warn", Title = title, Detail = detail, Fix = fix, FixText = fixText };
        }

        public static CheckItem Err(string title, string detail)
        {
            return new CheckItem { Level = "error", Title = title, Detail = detail };
        }

        public static CheckItem Err(string title, string detail, string fix)
        {
            return new CheckItem { Level = "error", Title = title, Detail = detail, Fix = fix, FixText = "去处理" };
        }

        public static CheckItem Err(string title, string detail, string fix, string fixText)
        {
            return new CheckItem { Level = "error", Title = title, Detail = detail, Fix = fix, FixText = fixText };
        }

        public Color Color
        {
            get
            {
                if (Level == "error") return Theme.Red;
                if (Level == "warn") return Theme.Amber;
                if (Level == "info") return Theme.Primary;
                return Theme.Green;
            }
        }

        public string LevelText
        {
            get
            {
                if (Level == "error") return "错误";
                if (Level == "warn") return "提醒";
                if (Level == "info") return "可选";
                return "正常";
            }
        }
    }

    internal class CheckForm : Form
    {
        private readonly Func<List<CheckItem>> _runner;
        private readonly Action<string> _fixer;
        private FlowLayoutPanel _rows;
        private Label _summary;
        private Label _footer;
        private readonly List<CheckRow> _rowControls = new List<CheckRow>();
        private bool _running;

        public CheckForm(Func<List<CheckItem>> runner, Action<string> fixer)
        {
            _runner = runner;
            _fixer = fixer;
            Text = "环境自检";
            Font = Theme.F9;
            BackColor = Theme.Bg;
            ClientSize = new Size(760, 620);
            MinimumSize = new Size(680, 520);
            StartPosition = FormStartPosition.CenterParent;
            Icon = SystemIcons.Information;
            DoubleBuffered = true;

            var header = new Panel { Dock = DockStyle.None, Height = 84, BackColor = Color.White };
            header.Paint += delegate (object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Theme.Border, 1))
                    e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
            };
            var title = new Label
            {
                Text = "环境自检",
                Font = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold),
                ForeColor = Theme.Text,
                BackColor = Color.White,
                AutoSize = true,
                Location = new Point(22, 12)
            };
            _summary = new Label
            {
                Text = "检查中…",
                Font = Theme.F85,
                ForeColor = Theme.Muted,
                BackColor = Color.White,
                AutoSize = true,
                Location = new Point(24, 50)
            };
            header.Controls.Add(title);
            header.Controls.Add(_summary);

            _rows = new FlowLayoutPanel
            {
                Dock = DockStyle.None,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                TabStop = false,
                BackColor = Theme.Bg,
                Padding = new Padding(18, 14, 18, 14)
            };
            _rows.Resize += delegate
            {
                int w = _rows.ClientSize.Width - 36 - (VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0);
                foreach (var row in _rowControls) row.Width = Math.Max(420, w);
            };

            var footer = new Panel { Dock = DockStyle.None, Height = 58, BackColor = Color.White };
            footer.Paint += delegate (object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Theme.Border, 1))
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };
            _footer = new Label
            {
                Text = "",
                Font = Theme.F85,
                ForeColor = Theme.Muted,
                BackColor = Color.White,
                AutoSize = true,
                Location = new Point(22, 20)
            };
            var btnRecheck = new ModernButton { Text = "重新检查", Size = new Size(92, 30), Font = Theme.F9 };
            btnRecheck.MakeOutline(Theme.Border, Color.FromArgb(51, 65, 85));
            btnRecheck.Click += delegate { ReloadChecks(); };
            var btnClose = new ModernButton { Text = "关闭", Size = new Size(80, 30), Font = Theme.F9 };
            btnClose.FillColor = Theme.Primary;
            btnClose.Click += delegate { Close(); };
            footer.Controls.Add(_footer);
            footer.Controls.Add(btnRecheck);
            footer.Controls.Add(btnClose);
            footer.Resize += delegate
            {
                btnClose.Location = new Point(footer.Width - 20 - btnClose.Width, 14);
                btnRecheck.Location = new Point(btnClose.Left - 8 - btnRecheck.Width, 14);
            };

            Controls.Add(_rows);
            Controls.Add(footer);
            Controls.Add(header);
            Resize += delegate { LayoutChrome(header, footer); };
            LayoutChrome(header, footer);
            AcceptButton = btnClose;
            Load += delegate
            {
                ReloadChecks();
                ActiveControl = btnClose;
            };
            Shown += delegate
            {
                _rows.AutoScrollPosition = new Point(0, 0);
            };
        }

        private void LayoutChrome(Control header, Control footer)
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            header.SetBounds(0, 0, w, 84);
            footer.SetBounds(0, h - 58, w, 58);
            _rows.SetBounds(0, 84, w, Math.Max(0, h - 84 - 58));
        }

        internal string DescribeLayout()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("checkform client=" + ClientSize + " autoScale=" + AutoScaleMode);
            sb.AppendLine("  rows=" + _rows.Bounds + " client=" + _rows.ClientSize + " display=" + _rows.DisplayRectangle
                          + " vscroll=" + _rows.VerticalScroll.Visible + " hscroll=" + _rows.HorizontalScroll.Visible);
            sb.AppendLine("  count=" + _rowControls.Count);
            if (_rowControls.Count > 0)
            {
                sb.AppendLine("  first=" + _rowControls[0].Bounds);
                sb.AppendLine("  last=" + _rowControls[_rowControls.Count - 1].Bounds);
            }
            foreach (Control c in Controls) sb.AppendLine("  child " + c.GetType().Name + " " + c.Bounds);
            return sb.ToString();
        }

        private void ReloadChecks()
        {
            if (_running) return;
            _running = true;
            Cursor = Cursors.WaitCursor;
            _rows.SuspendLayout();
            foreach (var row in _rowControls) row.Dispose();
            _rowControls.Clear();
            _rows.Controls.Clear();
            List<CheckItem> items;
            try { items = _runner(); }
            catch (Exception ex)
            {
                items = new List<CheckItem> { CheckItem.Err("自检异常", ex.Message) };
            }
            int errors = items.Count(i => i.Level == "error");
            int warns = items.Count(i => i.Level == "warn");
            _summary.Text = errors == 0 && warns == 0
                ? "全部正常，可以开始使用。"
                : "发现 " + errors + " 个错误、" + warns + " 个提醒。";
            _summary.ForeColor = errors > 0 ? Theme.Red : (warns > 0 ? Theme.Amber : Theme.Green);
            _footer.Text = "共 " + items.Count + " 项 · 正常 " + items.Count(i => i.Level == "ok") +
                           " · 提醒 " + warns + " · 错误 " + errors;

            int width = Math.Max(420, _rows.ClientSize.Width - 36);
            foreach (var item in items)
            {
                var row = new CheckRow(item);
                row.Width = width;
                row.FixClicked += delegate
                {
                    if (item.Fix == null) return;
                    try { _fixer(item.Fix); }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, "处理失败：" + ex.Message, "自检", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    ReloadChecks();
                };
                _rowControls.Add(row);
                _rows.Controls.Add(row);
            }
            _rows.ResumeLayout(true);
            bool needScroll = items.Count * 68 + 28 > _rows.ClientSize.Height;
            int fit = Math.Max(420, _rows.ClientSize.Width - 36 - (needScroll ? SystemInformation.VerticalScrollBarWidth : 0));
            foreach (var row in _rowControls) row.Width = fit;
            _rows.AutoScrollPosition = new Point(0, 0);
            Cursor = Cursors.Default;
            _running = false;
        }
    }

    internal class CheckRow : CardPanel
    {
        public event EventHandler FixClicked;

        public CheckRow(CheckItem item)
        {
            Height = 62;
            Margin = new Padding(0, 0, 0, 8);
            Radius = 10;

            var dot = new StatusDot { DotColor = item.Color, Location = new Point(16, 24) };
            var title = new Label
            {
                Text = item.Title,
                Font = Theme.F9B,
                ForeColor = Theme.Text,
                BackColor = Color.White,
                AutoSize = false,
                Location = new Point(36, 10),
                Size = new Size(400, 20)
            };
            var detail = new Label
            {
                Text = item.Detail,
                Font = Theme.F85,
                ForeColor = Theme.Muted,
                BackColor = Color.White,
                AutoSize = false,
                Location = new Point(36, 32),
                Size = new Size(560, 18),
                AutoEllipsis = true
            };
            var level = new Label
            {
                Text = item.LevelText,
                Font = Theme.F8,
                ForeColor = item.Color,
                BackColor = Color.White,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleRight,
                Size = new Size(44, 18)
            };

            Controls.Add(dot);
            Controls.Add(title);
            Controls.Add(detail);
            Controls.Add(level);

            if (item.Fix != null)
            {
                var fix = new ModernButton
                {
                    Text = item.FixText ?? "处理",
                    Size = new Size(88, 26),
                    Font = Theme.F85,
                    TabStop = false
                };
                fix.MakeOutline(Theme.Border, Theme.Primary);
                fix.Click += delegate { if (FixClicked != null) FixClicked(this, EventArgs.Empty); };
                Controls.Add(fix);
                Resize += delegate
                {
                    fix.Location = new Point(Width - 104, 18);
                    level.Location = new Point(Width - 158, 21);
                    detail.Width = Math.Max(120, Width - 260);
                };
            }
            else
            {
                Resize += delegate
                {
                    level.Location = new Point(Width - 64, 21);
                    detail.Width = Math.Max(120, Width - 120);
                };
            }
            Resize += delegate
            {
                title.Width = Math.Max(120, Width - 200);
            };
            var tip = new ToolTip();
            tip.SetToolTip(detail, item.Detail);
        }
    }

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

        public SettingsForm(AppSettings current, string portSummary)
        {
            _draft = Clone(current);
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
            var btnCancel = new ModernButton { Text = "取消", Size = new Size(80, 30), Font = Theme.F9 };
            btnCancel.MakeOutline(Theme.Border, Color.FromArgb(51, 65, 85));
            btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            var btnSave = new ModernButton { Text = "保存", Size = new Size(80, 30), Font = Theme.F9 };
            btnSave.FillColor = Theme.Primary;
            btnSave.Click += delegate { SaveAndClose(); };
            footer.Controls.Add(btnDetect);
            footer.Controls.Add(btnCancel);
            footer.Controls.Add(btnSave);
            footer.Resize += delegate
            {
                btnSave.Location = new Point(footer.Width - 20 - btnSave.Width, 14);
                btnCancel.Location = new Point(btnSave.Left - 8 - btnCancel.Width, 14);
                btnDetect.Location = new Point(20, 14);
            };

            Controls.Add(scroll);
            Controls.Add(footer);
            Controls.Add(header);
            CancelButton = btnCancel;
            AcceptButton = btnSave;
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

        private void SaveAndClose()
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
