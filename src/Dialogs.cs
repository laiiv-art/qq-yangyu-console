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
            Theme.SetupForm(this);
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
                int w = _rows.ClientSize.Width - Theme.S(_rows, 36) - (VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0);
                foreach (var row in _rowControls) row.Width = Math.Max(Theme.S(_rows, 420), w);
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
            _footer.TabStop = false;
            btnRecheck.TabIndex = 0;
            btnRecheck.AccessibleName = "重新检查环境";
            btnClose.TabIndex = 1;
            btnClose.AccessibleName = "关闭环境自检";
            footer.Controls.Add(_footer);
            footer.Controls.Add(btnRecheck);
            footer.Controls.Add(btnClose);
            footer.Resize += delegate
            {
                btnClose.Location = new Point(footer.Width - Theme.S(footer, 20) - btnClose.Width, Theme.S(footer, 14));
                btnRecheck.Location = new Point(btnClose.Left - Theme.S(footer, 8) - btnRecheck.Width, Theme.S(footer, 14));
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
            Theme.ApplyTestScale(this);
        }

        private void LayoutChrome(Control header, Control footer)
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            int headerH = Theme.S(this, 84);
            int footerH = Theme.S(this, 58);
            header.SetBounds(0, 0, w, headerH);
            footer.SetBounds(0, h - footerH, w, footerH);
            _rows.SetBounds(0, headerH, w, Math.Max(0, h - headerH - footerH));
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
                    fix.Location = new Point(Width - Theme.S(this, 104), Theme.S(this, 18));
                    level.Location = new Point(Width - Theme.S(this, 158), Theme.S(this, 21));
                    detail.Width = Math.Max(Theme.S(this, 120), Width - Theme.S(this, 260));
                };
            }
            else
            {
                Resize += delegate
                {
                    level.Location = new Point(Width - Theme.S(this, 64), Theme.S(this, 21));
                    detail.Width = Math.Max(Theme.S(this, 120), Width - Theme.S(this, 120));
                };
            }
            Resize += delegate
            {
                title.Width = Math.Max(Theme.S(this, 120), Width - Theme.S(this, 200));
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

    // ── 外部组件：单行进度条 / 组件行 / 首次使用对话框 ──────────────────────

    internal class LineProgress : Control
    {
        private double _value;

        public LineProgress()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Height = 8;
            TabStop = false;
        }

        public void SetValue(double value)
        {
            if (value < 0) value = 0;
            if (value > 1) value = 1;
            _value = value;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Backdrop.Clear(g, this);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float h = Height - 1;
            float r = h / 2f;
            using (var track = new SolidBrush(Color.FromArgb(226, 232, 240)))
            using (var path = Theme.RoundRect(new RectangleF(0, 0, Width - 1, h), r))
                g.FillPath(track, path);
            if (_value > 0.001)
            {
                float w = Math.Max(h, (float)((Width - 1) * _value));
                using (var fill = new SolidBrush(Theme.Primary))
                using (var path = Theme.RoundRect(new RectangleF(0, 0, w, h), r))
                    g.FillPath(fill, path);
            }
        }
    }

    internal class ComponentRow : CardPanel
    {
        private readonly ComponentDef _def;
        private readonly Label _title, _detail, _badge;
        private readonly CheckBox _check;
        private readonly ModernButton _action;
        private readonly ToolTip _tip = new ToolTip();
        private bool _actionVisible;

        public ComponentState State;
        public string Error;
        public event EventHandler CheckedChanged;
        public event EventHandler ActionClicked;

        public ComponentDef Def { get { return _def; } }
        public bool Selected { get { return _check.Checked; } }
        public void SetSelected(bool value) { _check.Checked = value; }

        public ComponentRow(ComponentDef def)
        {
            _def = def;
            Height = 66;
            Margin = new Padding(0, 0, 0, 8);
            Radius = 10;
            AccessibleRole = AccessibleRole.Grouping;
            AccessibleName = def.DisplayName;
            BackColor = Color.White;

            _check = new CheckBox
            {
                AccessibleRole = AccessibleRole.CheckButton,
                AutoSize = false,
                Size = new Size(20, 20),
                Location = new Point(12, 23),
                BackColor = Color.White,
                Text = "",
                TabStop = true,
            };
            _check.CheckedChanged += delegate { var h = CheckedChanged; if (h != null) h(this, EventArgs.Empty); };
            _title = new Label
            {
                AutoSize = false,
                AutoEllipsis = true,
                Font = Theme.F9B,
                ForeColor = Theme.Text,
                BackColor = Color.White,
                TextAlign = ContentAlignment.MiddleLeft,
            };
            _detail = new Label
            {
                AutoSize = false,
                AutoEllipsis = true,
                Font = Theme.F85,
                ForeColor = Theme.Muted,
                BackColor = Color.White,
                TextAlign = ContentAlignment.MiddleLeft,
            };
            _badge = new Label
            {
                AutoSize = false,
                Font = Theme.F85,
                BackColor = Color.White,
                TextAlign = ContentAlignment.MiddleRight,
                Size = new Size(86, 20),
            };
            _action = new ModernButton { Size = new Size(78, 26), Font = Theme.F85, Visible = false };
            _action.MakeOutline(Theme.Border, Theme.Primary);
            _action.Click += delegate { var h = ActionClicked; if (h != null) h(this, EventArgs.Empty); };

            Controls.Add(_check);
            Controls.Add(_title);
            Controls.Add(_detail);
            Controls.Add(_badge);
            Controls.Add(_action);
        }

        private static string BadgeText(ComponentState st)
        {
            if (st.Ready) return "● 已就绪";
            if (st.Def.IsManual) return "● 需手动";
            return "● 未安装";
        }

        private static Color BadgeColor(ComponentState st)
        {
            if (st.Ready) return Theme.Green;
            if (st.Def.IsManual) return Theme.Amber;
            return Theme.Red;
        }

        public void RefreshState(ComponentState st)
        {
            State = st;
            bool needCheck = !st.Ready && !st.Def.IsManual && !string.IsNullOrEmpty(st.Def.AssetUrl);
            _check.Visible = needCheck;
            if (!needCheck) _check.Checked = false;

            _check.AccessibleName = "选择下载 " + st.Def.DisplayName;
            _action.AccessibleName = "对 " + st.Def.DisplayName + " 执行操作";
            _badge.Text = BadgeText(st);
            _badge.ForeColor = BadgeColor(st);
            _title.Text = st.Def.DisplayName;

            string detail = st.Def.Role;
            string size = Setup.FormatSize(st.Def.SizeBytes);
            if (!string.IsNullOrEmpty(size) && detail.IndexOf("约 ", StringComparison.Ordinal) < 0)
                detail += " · 约 " + size;
            if (!string.IsNullOrEmpty(Error))
            {
                detail = "上次失败：" + Error;
                _detail.ForeColor = Theme.Red;
            }
            else
            {
                _detail.ForeColor = Theme.Muted;
            }
            _detail.Text = detail;

            bool showAction = false;
            string actionText = "";
            if (!st.Ready && st.Def.IsManual)
            {
                showAction = true;
                actionText = "手动下载";
            }
            else if (!st.Ready && !string.IsNullOrEmpty(Error))
            {
                showAction = true;
                actionText = "重试";
            }
            _action.Text = actionText;
            _actionVisible = showAction;
            _action.Visible = showAction;

            var sb = new StringBuilder();
            sb.AppendLine(st.Def.DisplayName + (string.IsNullOrEmpty(st.Def.Version) ? "" : "  " + st.Def.Version));
            sb.AppendLine("作用：" + st.Def.Role);
            sb.AppendLine("安装位置：" + st.Dir);
            if (st.Def.Ports != null && st.Def.Ports.Count > 0)
                sb.AppendLine("端口：" + string.Join(" / ", st.Def.Ports.Select(delegate (int p) { return p.ToString(); }).ToArray()));
            if (st.Def.IsManual && !st.Ready)
                sb.AppendLine("获取方式：" + st.Def.DownloadPage + "（勾选「手动下载」打开）");
            if (!string.IsNullOrEmpty(st.Def.License)) sb.AppendLine("许可：" + st.Def.License);
            if (!string.IsNullOrEmpty(st.Def.Notes)) sb.AppendLine(st.Def.Notes);
            if (st.Missing != null && st.Missing.Count > 0 && !st.Ready)
                sb.AppendLine("缺少：" + string.Join("、", st.Missing.ToArray()));
            if (!string.IsNullOrEmpty(Error)) sb.AppendLine("上次失败：" + Error);
            string tip = sb.ToString();
            _tip.SetToolTip(this, tip);
            _tip.SetToolTip(_title, tip);
            _tip.SetToolTip(_detail, tip);
            _tip.SetToolTip(_badge, tip);

            Enabled = true;
            LayoutChildren();
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutChildren();
        }

        private void LayoutChildren()
        {
            if (_title == null || _detail == null || _badge == null || _check == null || _action == null) return;
            int right = Width - Theme.S(this, 14);
            if (_actionVisible)
            {
                _action.SetBounds(right - _action.Width, (Height - _action.Height) / 2, _action.Width, _action.Height);
                right = _action.Left - Theme.S(this, 10);
            }
            _badge.SetBounds(right - _badge.Width, Theme.S(this, 11), _badge.Width, Theme.S(this, 20));
            int left = Theme.S(this, _check.Visible ? 42 : 18);
            int textRight = _badge.Left - Theme.S(this, 10);
            int textWidth = Math.Max(Theme.S(this, 60), textRight - left);
            _title.SetBounds(left, Theme.S(this, 9), textWidth, Theme.S(this, 20));
            _detail.SetBounds(left, Theme.S(this, 31), textWidth, Theme.S(this, 18));
        }
    }

    internal class FirstRunDialog : Form, IShotReady
    {
        private readonly AppSettings _settings;
        private readonly List<ComponentDef> _rowsDefs = new List<ComponentDef>();
        private readonly List<ComponentRow> _rows = new List<ComponentRow>();
        private readonly Dictionary<string, ComponentRow> _rowById = new Dictionary<string, ComponentRow>();
        private readonly string _source;

        private Panel _header, _footer, _progressPanel;
        private FlowLayoutPanel _rowsPanel;
        private Label _summary, _progressLabel;
        private LineProgress _bar;
        private ModernButton _btnDoc, _btnCancel, _btnAll, _btnSelected;

        private bool _busy;
        private bool _settingsChanged;
        private bool _closeRequested;
        private CancellationTokenSource _cts;
        private string _lastResult;
        private int _lastFailCount;
        private int _batchSuccess, _batchSkipped, _batchFailed;

        private string _autoSpec, _autoOut;
        private System.Windows.Forms.Timer _testCancelTimer;

        public bool SettingsChanged { get { return _settingsChanged; } }

        public FirstRunDialog(AppSettings settings)
        {
            _settings = settings ?? new AppSettings();
            _rowsDefs = Setup.LoadCatalog(out _source);
            Theme.SetupForm(this);

            Text = "首次使用 · 外部组件";
            Font = Theme.F9;
            BackColor = Theme.Bg;
            ClientSize = new Size(760, 560);
            MinimumSize = new Size(700, 520);
            StartPosition = FormStartPosition.CenterParent;
            Icon = SystemIcons.Information;
            DoubleBuffered = true;

            _header = new Panel { BackColor = Color.White };
            _header.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Theme.Border, 1))
                    e.Graphics.DrawLine(pen, 0, _header.Height - 1, _header.Width, _header.Height - 1);
            };
            var title = new Label
            {
                Text = "第一次使用 · 检查外部组件",
                Font = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold),
                ForeColor = Theme.Text,
                BackColor = Color.White,
                AutoSize = true,
                Location = new Point(22, 12),
            };
            _summary = new Label
            {
                Text = "",
                Font = Theme.F85,
                ForeColor = Theme.Muted,
                BackColor = Color.White,
                AutoSize = false,
                AutoEllipsis = true,
                Location = new Point(24, 47),
                Size = new Size(700, 20),
            };
            _header.Controls.Add(title);
            _header.Controls.Add(_summary);

            _rowsPanel = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoScroll = true,
                TabStop = false,
                BackColor = Theme.Bg,
                Padding = new Padding(18, 14, 18, 14),
            };
            _rowsPanel.Resize += delegate { LayoutRows(); };

            _progressPanel = new Panel { BackColor = Color.White, Visible = false };
            _progressPanel.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Theme.Border, 1))
                    e.Graphics.DrawLine(pen, 0, 0, _progressPanel.Width, 0);
            };
            _progressLabel = new Label
            {
                Font = Theme.F85,
                ForeColor = Theme.Muted,
                BackColor = Color.White,
                AutoSize = false,
                AutoEllipsis = true,
                Location = new Point(22, 8),
                Size = new Size(700, 18),
            };
            _bar = new LineProgress { Location = new Point(22, 30), Height = 8, BackColor = Color.White };
            _progressPanel.Controls.Add(_progressLabel);
            _progressPanel.Controls.Add(_bar);

            _footer = new Panel { BackColor = Color.White };
            _footer.Paint += delegate(object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Theme.Border, 1))
                    e.Graphics.DrawLine(pen, 0, 0, _footer.Width, 0);
            };
            _btnDoc = new ModernButton { Text = "打开安装说明", Size = new Size(112, 30), Font = Theme.F9 };
            _btnDoc.MakeOutline(Theme.Border, Color.FromArgb(51, 65, 85));
            _btnDoc.AccessibleName = "打开外部组件安装说明";
            _btnDoc.Click += delegate { OpenGuide(); };
            _btnCancel = new ModernButton { Text = "取消下载", Size = new Size(88, 30), Font = Theme.F9, Visible = false };
            _btnCancel.MakeOutline(Theme.Border, Theme.Red);
            _btnCancel.AccessibleName = "取消当前下载";
            _btnCancel.Click += delegate { CancelBatch(); };
            _btnAll = new ModernButton { Text = "一键下载全部", Size = new Size(114, 30), Font = Theme.F9 };
            _btnAll.MakeOutline(Theme.Border, Theme.Primary);
            _btnAll.AccessibleName = "一键下载全部缺失的外部组件（语音包除外）";
            _btnAll.Click += delegate { StartBatch(CollectMissing(false)); };
            _btnSelected = new ModernButton { Text = "下载所选（0）", Size = new Size(118, 30), Font = Theme.F9 };
            _btnSelected.FillColor = Theme.Primary;
            _btnSelected.AccessibleName = "下载选中的外部组件";
            _btnSelected.Click += delegate { StartBatch(CollectMissing(true)); };
            _footer.Controls.Add(_btnDoc);
            _footer.Controls.Add(_btnCancel);
            _footer.Controls.Add(_btnAll);
            _footer.Controls.Add(_btnSelected);
            _footer.Resize += delegate { LayoutFooter(); };

            Controls.Add(_rowsPanel);
            Controls.Add(_progressPanel);
            Controls.Add(_footer);
            Controls.Add(_header);
            Resize += delegate { LayoutChrome(); };
            LayoutChrome();

            foreach (var def in _rowsDefs)
            {
                var row = new ComponentRow(def) { Width = 660 };
                row.CheckedChanged += delegate { UpdateButtons(); };
                row.ActionClicked += delegate { OnRowAction(row); };
                _rows.Add(row);
                _rowById[def.Id] = row;
                _rowsPanel.Controls.Add(row);
            }

            Load += delegate { RefreshAll(); UpdateSummary(); UpdateButtons(); };
            Shown += delegate { if (!string.IsNullOrEmpty(_autoSpec)) BeginAutomation(); };
            FormClosing += OnClosing;
            Theme.ApplyTestScale(this);
        }

        public void SetAutomation(string spec, string outPath)
        {
            _autoSpec = spec ?? "";
            _autoOut = outPath ?? "";
        }

        public void PrepareForShot()
        {
            _lastResult = null;
            RefreshAll();
            UpdateSummary();
            UpdateButtons();
        }

        private void LayoutChrome()
        {
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            if (w <= 0 || h <= 0) return;
            int hh = Theme.S(this, 78);
            int fh = Theme.S(this, 58);
            _header.SetBounds(0, 0, w, hh);
            _footer.SetBounds(0, h - fh, w, fh);
            int progressH = _progressPanel.Visible ? Theme.S(this, 48) : 0;
            _progressPanel.SetBounds(0, h - fh - progressH, w, progressH);
            _rowsPanel.SetBounds(0, hh, w, Math.Max(0, h - hh - fh - progressH));
            _summary.Width = Math.Max(Theme.S(this, 200), w - Theme.S(this, 48));
            _progressLabel.Width = Math.Max(Theme.S(this, 200), w - Theme.S(this, 44));
            _bar.Width = Math.Max(Theme.S(this, 200), w - Theme.S(this, 44));
            LayoutFooter();
            LayoutRows();
        }

        private void LayoutFooter()
        {
            int w = _footer.Width;
            if (w <= 0) return;
            int right = w - Theme.S(_footer, 20);
            _btnSelected.Location = new Point(right - _btnSelected.Width, Theme.S(_footer, 14));
            right = _btnSelected.Left - Theme.S(_footer, 8);
            _btnAll.Location = new Point(right - _btnAll.Width, Theme.S(_footer, 14));
            right = _btnAll.Left - Theme.S(_footer, 8);
            if (_btnCancel.Visible)
            {
                _btnCancel.Location = new Point(right - _btnCancel.Width, Theme.S(_footer, 14));
                right = _btnCancel.Left - Theme.S(_footer, 8);
            }
            _btnDoc.Location = new Point(Theme.S(_footer, 20), Theme.S(_footer, 14));
        }

        private void LayoutRows()
        {
            int width = _rowsPanel.ClientSize.Width - Theme.S(_rowsPanel, 36) - SystemInformation.VerticalScrollBarWidth;
            int minWidth = Theme.S(_rowsPanel, 420);
            if (width < minWidth) width = minWidth;
            foreach (var row in _rows) row.Width = width;
        }

        private void RefreshAll()
        {
            foreach (var row in _rows)
            {
                var st = Setup.Inspect(row.Def, _settings);
                row.RefreshState(st);
            }
        }

        private void UpdateSummary()
        {
            if (_busy) return;
            int missing = 0, manual = 0;
            foreach (var row in _rows)
            {
                if (row.State.Ready) continue;
                missing++;
                if (row.Def.IsManual) manual++;
            }
            string baseText;
            if (missing == 0)
            {
                baseText = "全部组件已就绪，可以一键启动。";
            }
            else
            {
                int autoCount = missing - manual;
                baseText = "还有 " + missing + " 项未就绪";
                if (autoCount > 0)
                    baseText += "（" + autoCount + " 项可自动下载" + (manual > 0 ? "，" + manual + " 项需手动获取" : "") + "）";
                else
                    baseText += "（均需手动获取，见安装说明）";
                baseText += "。";
            }
            if (!string.IsNullOrEmpty(_lastResult))
            {
                _summary.Text = _lastResult + " · " + baseText;
                _summary.ForeColor = _lastFailCount > 0 ? Theme.Red : Theme.Green;
            }
            else
            {
                _summary.Text = baseText;
                _summary.ForeColor = missing == 0 ? Theme.Green : Theme.Muted;
            }
        }

        private void UpdateButtons()
        {
            if (_busy)
            {
                _btnSelected.Enabled = false;
                _btnAll.Enabled = false;
                _btnDoc.Enabled = false;
                return;
            }
            var selected = CollectMissing(true);
            var all = CollectMissing(false);
            bool manualMissing = false;
            foreach (var row in _rows)
                if (!row.State.Ready && row.Def.IsManual) { manualMissing = true; break; }
            _btnSelected.Text = "下载所选（" + selected.Count + "）";
            _btnSelected.Enabled = selected.Count > 0;
            _btnAll.Enabled = all.Count > 0;
            if (all.Count > 0) _btnAll.Text = "一键下载全部";
            else _btnAll.Text = manualMissing ? "仅剩手动项" : "全部已就绪";
            _btnDoc.Enabled = true;
            LayoutFooter();
        }

        private List<ComponentDef> CollectMissing(bool selectedOnly)
        {
            var list = new List<ComponentDef>();
            foreach (var row in _rows)
            {
                if (row.State.Ready || row.Def.IsManual) continue;
                if (string.IsNullOrEmpty(row.Def.AssetUrl)) continue;
                if (selectedOnly && !row.Selected) continue;
                list.Add(row.Def);
            }
            return list;
        }

        private void StartBatch(List<ComponentDef> items)
        {
            if (_busy || items == null || items.Count == 0) return;
            foreach (var row in _rows)
                if (items.Contains(row.Def)) row.Error = null;
            _batchSuccess = 0;
            _batchSkipped = 0;
            _batchFailed = 0;
            _lastResult = null;
            _lastFailCount = 0;
            RefreshAll();
            _busy = true;
            _cts = new CancellationTokenSource();
            _btnCancel.Visible = true;
            _btnCancel.Enabled = true;
            _progressPanel.Visible = true;
            _progressLabel.Text = "准备下载 " + items.Count + " 个组件…";
            _bar.SetValue(0);
            foreach (var row in _rows) row.Enabled = false;
            UpdateButtons();
            LayoutChrome();
            var token = _cts.Token;
            var list = new List<ComponentDef>(items);
            int cancelMs;
            if (int.TryParse(Environment.GetEnvironmentVariable("SABER_TEST_CANCEL_MS") ?? "", out cancelMs) && cancelMs > 0)
            {
                _testCancelTimer = new System.Windows.Forms.Timer { Interval = cancelMs };
                _testCancelTimer.Tick += delegate
                {
                    _testCancelTimer.Stop();
                    CancelBatch();
                };
                _testCancelTimer.Start();
            }
            var thread = new Thread(delegate () { RunBatch(list, token); });
            thread.IsBackground = true;
            thread.Start();
        }

        private void CancelBatch()
        {
            if (!_busy || _cts == null) return;
            _btnCancel.Enabled = false;
            _progressLabel.Text = "正在取消…";
            try { _cts.Cancel(); } catch { }
        }

        private void Ui(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                if (InvokeRequired) BeginInvoke(action);
                else action();
            }
            catch { }
        }

        private void UiSync(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                if (InvokeRequired) Invoke(action);
                else action();
            }
            catch { }
        }

        private void RunBatch(List<ComponentDef> items, CancellationToken token)
        {
            long totalBytes = 0;
            foreach (var d in items) if (d.SizeBytes > 0) totalBytes += d.SizeBytes;
            long finishedBytes = 0;
            foreach (var def in items)
            {
                if (token.IsCancellationRequested)
                {
                    UiSync(delegate { _batchSkipped++; });
                    break;
                }
                var defLocal = def;
                long defSize = def.SizeBytes;
                double baseBytes = finishedBytes;
                int lastPct = -1;
                Action<string> status = delegate (string msg)
                {
                    Ui(delegate { if (!IsDisposed) _progressLabel.Text = msg; });
                };
                Action<long, long> progress = delegate (long got, long tot)
                {
                    int pct = tot > 0 ? (int)(got * 100 / tot) : 0;
                    if (pct == lastPct) return;
                    lastPct = pct;
                    double overall;
                    if (totalBytes > 0)
                    {
                        overall = (baseBytes + (defSize > 0 ? Math.Min(got, defSize) : got)) / totalBytes;
                        if (overall > 1) overall = 1;
                    }
                    else overall = tot > 0 ? (double)got / tot : 0;
                    string text = "正在下载 " + defLocal.Name + "… " + pct + "%";
                    Ui(delegate
                    {
                        if (IsDisposed) return;
                        _bar.SetValue(overall);
                        _progressLabel.Text = text;
                    });
                };
                InstallOutcome outcome;
                try
                {
                    outcome = Setup.Install(defLocal, _settings, status, progress, AskOpenInstaller, token);
                }
                catch (Exception ex)
                {
                    outcome = new InstallOutcome { Message = "未知错误：" + ex.Message };
                }
                UiSync(delegate
                {
                    ComponentRow row;
                    if (_rowById.TryGetValue(defLocal.Id, out row))
                    {
                        if (outcome.Success)
                        {
                            bool changed = Setup.ApplyInstalledPath(defLocal, outcome.Dir, _settings);
                            if (changed)
                            {
                                try
                                {
                                    SettingsStore.Save(_settings);
                                    _settingsChanged = true;
                                }
                                catch (Exception ex)
                                {
                                    Log.App("保存组件路径失败：" + ex.Message);
                                }
                            }
                            row.Error = null;
                            _batchSuccess++;
                        }
                        else if (outcome.Canceled)
                        {
                            _batchSkipped++;
                        }
                        else
                        {
                            row.Error = outcome.Message;
                            _batchFailed++;
                        }
                        row.State = Setup.Inspect(defLocal, _settings);
                        row.RefreshState(row.State);
                    }
                    _lastFailCount = _batchFailed;
                });
                finishedBytes += Math.Max(0, defSize);
                if (outcome.Canceled) break;
            }
            Ui(delegate { FinishBatch(); });
        }

        private bool AskOpenInstaller(ComponentDef def, string file)
        {
            bool result = false;
            UiSync(delegate
            {
                var r = MessageBox.Show(this,
                    def.Name + " 安装包已下载并通过校验：\n" + file +
                    "\n\n是否现在打开安装程序？\n安装完成后回到控制台即可；如安装目录不在默认位置，请在「设置」里填写 DSH 安装目录。",
                    "外部组件", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                result = r == DialogResult.Yes;
            });
            return result;
        }

        private void FinishBatch()
        {
            if (_cts != null)
            {
                try { _cts.Dispose(); } catch { }
                _cts = null;
            }
            if (_testCancelTimer != null)
            {
                try { _testCancelTimer.Stop(); _testCancelTimer.Dispose(); } catch { }
                _testCancelTimer = null;
            }
            _busy = false;
            _lastResult = "完成：" + _batchSuccess + " 成功 · " + _batchSkipped + " 跳过 · " + _batchFailed + " 失败";
            _lastFailCount = _batchFailed;
            _btnCancel.Visible = false;
            _btnCancel.Enabled = true;
            _progressPanel.Visible = false;
            foreach (var row in _rows) row.Enabled = true;
            RefreshAll();
            UpdateSummary();
            UpdateButtons();
            LayoutChrome();
            if (!string.IsNullOrEmpty(_autoSpec))
            {
                WriteAuto();
                string shotAfter = Environment.GetEnvironmentVariable("SABER_SHOT_AFTER");
                if (!string.IsNullOrEmpty(shotAfter))
                {
                    try { Program.ShotDialog(this, shotAfter); } catch { }
                }
                BeginInvoke(new Action(delegate { Close(); }));
                return;
            }
            if (_closeRequested)
            {
                _closeRequested = false;
                Close();
            }
        }

        private void WriteAuto()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("source=" + _source);
                sb.AppendLine("spec=" + _autoSpec);
                sb.AppendLine("result=" + (_lastResult ?? "none"));
                sb.AppendLine("settingsChanged=" + (_settingsChanged ? "true" : "false"));
                foreach (var row in _rows)
                    sb.AppendLine("row=" + row.Def.Id + "|" + row.State.Badge + "|" + row.State.Dir + "|" + (row.Error ?? ""));
                if (!string.IsNullOrEmpty(_autoOut))
                {
                    try { File.WriteAllText(_autoOut, sb.ToString(), new UTF8Encoding(false)); } catch { }
                }
            }
            catch { }
        }

        private void BeginAutomation()
        {
            bool all = string.Equals(_autoSpec, "all", StringComparison.OrdinalIgnoreCase);
            bool selected = string.Equals(_autoSpec, "selected", StringComparison.OrdinalIgnoreCase);
            bool only = _autoSpec.StartsWith("only:", StringComparison.OrdinalIgnoreCase);
            var items = new List<ComponentDef>();
            if (only)
            {
                foreach (var raw in _autoSpec.Substring(5).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    ComponentRow row;
                    if (_rowById.TryGetValue(raw.Trim(), out row) && !row.State.Ready && !row.Def.IsManual &&
                        !string.IsNullOrEmpty(row.Def.AssetUrl))
                        row.SetSelected(true);
                }
                items = CollectMissing(true);
            }
            else if (all || selected)
            {
                items = CollectMissing(selected);
            }
            else
            {
                var ids = _autoSpec.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (var raw in ids)
                {
                    ComponentRow row;
                    if (_rowById.TryGetValue(raw.Trim(), out row) && !row.State.Ready && !row.Def.IsManual &&
                        !string.IsNullOrEmpty(row.Def.AssetUrl))
                        items.Add(row.Def);
                }
            }
            if (items.Count == 0)
            {
                _lastResult = "完成：0 成功 · 0 跳过 · 0 失败";
                WriteAuto();
                BeginInvoke(new Action(delegate { Close(); }));
                return;
            }
            StartBatch(items);
        }

        private void OnRowAction(ComponentRow row)
        {
            if (_busy) return;
            if (!row.State.Ready && row.Def.IsManual)
            {
                OpenUrl(row.Def.DownloadPage);
                return;
            }
            if (!string.IsNullOrEmpty(row.Error))
            {
                row.Error = null;
                RefreshAll();
                UpdateSummary();
                StartBatch(new List<ComponentDef> { row.Def });
            }
        }

        private void OpenUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                try
                {
                    Process.Start(url);
                }
                catch
                {
                    MessageBox.Show(this, "打开链接失败：" + ex.Message + "\n" + url,
                        "外部组件", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void OpenGuide()
        {
            try
            {
                string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                foreach (var rel in new[] { @"docs\首次使用.md", "使用说明.md" })
                {
                    string path = Path.Combine(exeDir, rel);
                    if (!File.Exists(path)) continue;
                    try
                    {
                        Process.Start("notepad.exe", "\"" + path + "\"");
                        return;
                    }
                    catch
                    {
                        try
                        {
                            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                            return;
                        }
                        catch { }
                    }
                }
                OpenUrl("https://github.com/laiiv-art/qq-yangyu-console/blob/main/docs/%E9%A6%96%E6%AC%A1%E4%BD%BF%E7%94%A8.md");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "打开安装说明失败：" + ex.Message,
                    "外部组件", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (_busy)
            {
                e.Cancel = true;
                _closeRequested = true;
                CancelBatch();
            }
        }
    }


    /// <summary>检查更新窗：只读检查程序新版本与外部组件清单，不自动下载安装。</summary>
    internal class UpdateDialog : Form, IShotReady
    {
        private readonly Label _appStatus;
        private readonly Label _appDetail;
        private readonly Label _catStatus;
        private readonly Label _catDetail;
        private readonly ModernButton _btnOpen;
        private readonly ModernButton _btnRefresh;
        private readonly ModernButton _btnClose;
        private readonly Panel _content;
        private UpdateInfo _lastUpdate;
        private bool _busy;

        public UpdateDialog()
        {
            Theme.SetupForm(this);
            Text = "检查更新";
            Font = Theme.F9;
            BackColor = Color.White;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ShowIcon = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(640, 382);

            var header = new Panel { BackColor = Color.White, Dock = DockStyle.Top, Height = 76 };
            header.Paint += delegate(object s2, PaintEventArgs e)
            {
                using (var pen = new Pen(Theme.Border, 1))
                    e.Graphics.DrawLine(pen, 0, header.Height - 1, header.Width, header.Height - 1);
            };
            var title = new Label
            {
                Text = "检查更新",
                Font = new Font("Microsoft YaHei UI", 13f, FontStyle.Bold),
                ForeColor = Theme.Text, BackColor = Color.White,
                AutoSize = false, Location = new Point(20, 14), Size = new Size(560, 30)
            };
            var subtitle = new Label
            {
                Text = "只检查 GitHub 公开信息，不会自动下载或安装。",
                Font = Theme.F85, ForeColor = Theme.Muted, BackColor = Color.White,
                AutoSize = false, Location = new Point(20, 46), Size = new Size(580, 20)
            };
            header.Controls.Add(title);
            header.Controls.Add(subtitle);

            _content = new Panel { BackColor = Color.FromArgb(245, 246, 248), Dock = DockStyle.Fill };

            var cardApp = new Panel { BackColor = Color.White, Location = new Point(20, 14), Size = new Size(600, 112) };
            cardApp.Paint += delegate(object s2, PaintEventArgs e) { using (var pen = new Pen(Theme.Border, 1)) e.Graphics.DrawRectangle(pen, 0, 0, cardApp.Width - 1, cardApp.Height - 1); };
            var l1 = new Label { Text = "程序版本", Font = Theme.F9B, ForeColor = Theme.Text, BackColor = Color.White, AutoSize = false, Location = new Point(16, 12), Size = new Size(200, 22) };
            _appStatus = new Label { Text = "正在检查…", Font = Theme.F9, ForeColor = Theme.Muted, BackColor = Color.White, AutoSize = false, AutoEllipsis = true, Location = new Point(16, 40), Size = new Size(440, 22) };
            _appDetail = new Label { Text = "", Font = Theme.F85, ForeColor = Theme.Muted, BackColor = Color.White, AutoSize = false, AutoEllipsis = true, Location = new Point(16, 68), Size = new Size(440, 20) };
            _btnOpen = new ModernButton { Text = "打开发布页", Size = new Size(112, 30), Font = Theme.F9 };
            _btnOpen.MakeOutline(Theme.Border, Theme.Primary);
            _btnOpen.Location = new Point(470, 40);
            _btnOpen.AccessibleName = "打开发布页";
            _btnOpen.Click += delegate { OpenReleasePage(); };
            cardApp.Controls.Add(l1);
            cardApp.Controls.Add(_appStatus);
            cardApp.Controls.Add(_appDetail);
            cardApp.Controls.Add(_btnOpen);

            var cardCat = new Panel { BackColor = Color.White, Location = new Point(20, 140), Size = new Size(600, 112) };
            cardCat.Paint += delegate(object s2, PaintEventArgs e) { using (var pen = new Pen(Theme.Border, 1)) e.Graphics.DrawRectangle(pen, 0, 0, cardCat.Width - 1, cardCat.Height - 1); };
            var l2 = new Label { Text = "外部组件清单", Font = Theme.F9B, ForeColor = Theme.Text, BackColor = Color.White, AutoSize = false, Location = new Point(16, 12), Size = new Size(220, 22) };
            _catStatus = new Label { Text = "正在读取…", Font = Theme.F9, ForeColor = Theme.Muted, BackColor = Color.White, AutoSize = false, AutoEllipsis = true, Location = new Point(16, 40), Size = new Size(440, 22) };
            _catDetail = new Label { Text = "", Font = Theme.F85, ForeColor = Theme.Muted, BackColor = Color.White, AutoSize = false, AutoEllipsis = true, Location = new Point(16, 68), Size = new Size(440, 20) };
            _btnRefresh = new ModernButton { Text = "刷新清单", Size = new Size(112, 30), Font = Theme.F9 };
            _btnRefresh.MakeOutline(Theme.Border, Theme.Primary);
            _btnRefresh.Location = new Point(470, 40);
            _btnRefresh.AccessibleName = "刷新外部组件清单";
            _btnRefresh.Click += delegate { RefreshCatalogAsync(); };
            cardCat.Controls.Add(l2);
            cardCat.Controls.Add(_catStatus);
            cardCat.Controls.Add(_catDetail);
            cardCat.Controls.Add(_btnRefresh);

            _content.Controls.Add(cardApp);
            _content.Controls.Add(cardCat);

            var footer = new Panel { BackColor = Color.White, Dock = DockStyle.Bottom, Height = 58 };
            footer.Paint += delegate(object s2, PaintEventArgs e)
            {
                using (var pen = new Pen(Theme.Border, 1))
                    e.Graphics.DrawLine(pen, 0, 0, footer.Width, 0);
            };
            var tip = new Label
            {
                Text = "新版本需手动到发布页下载；清单刷新只更新组件下载地址与校验值。",
                Font = Theme.F85, ForeColor = Theme.Muted, BackColor = Color.White,
                AutoSize = false, AutoEllipsis = true, Location = new Point(20, 20), Size = new Size(460, 20)
            };
            _btnClose = new ModernButton { Text = "关闭", Size = new Size(88, 30), Font = Theme.F9 };
            _btnClose.FillColor = Theme.Primary;
            _btnClose.Location = new Point(532, 14);
            _btnClose.AccessibleName = "关闭检查更新窗口";
            _btnClose.Click += delegate { Close(); };
            footer.Controls.Add(tip);
            footer.Controls.Add(_btnClose);

            Controls.Add(_content);
            Controls.Add(footer);
            Controls.Add(header);
            CancelButton = _btnClose;

            UpdateCatalogStatus();
            Shown += delegate { CheckAppAsync(); };
            FormClosing += delegate { _busy = true; };
            Theme.ApplyTestScale(this);
        }

        public void PrepareForShot()
        {
            CheckAppSync();
            UpdateCatalogStatus();
        }

        private void CheckAppAsync()
        {
            if (_busy) return;
            _appStatus.Text = "正在检查…";
            _appStatus.ForeColor = Theme.Muted;
            ThreadPool.QueueUserWorkItem(delegate
            {
                var info = Setup.CheckForUpdate();
                Ui(delegate { ApplyUpdate(info); });
            });
        }

        private void CheckAppSync()
        {
            _appStatus.Text = "正在检查…";
            Application.DoEvents();
            ApplyUpdate(Setup.CheckForUpdate());
        }

        private void ApplyUpdate(UpdateInfo info)
        {
            _lastUpdate = info;
            if (info == null) return;
            if (!info.Ok)
            {
                _appStatus.Text = info.Message;
                _appStatus.ForeColor = Theme.Red;
                _appDetail.Text = "可手动到发布页查看最新版本。";
                _btnOpen.Enabled = true;
                return;
            }
            _btnOpen.Enabled = true;
            if (info.HasUpdate)
            {
                _appStatus.Text = "发现新版本 " + info.Tag + "（当前 v" + info.CurrentVersion + "）";
                _appStatus.ForeColor = Theme.Primary;
                string notes = (info.Notes ?? "").Replace("\\r", " ").Replace("\\n", " ").Replace("\r", " ").Replace("\n", " ");
                if (notes.Length > 70) notes = notes.Substring(0, 70) + "…";
                _appDetail.Text = string.IsNullOrEmpty(notes) ? "详情与下载见发布页。" : notes;
                _btnOpen.Text = "打开发布页";
            }
            else
            {
                _appStatus.Text = "已是最新版本（当前 v" + info.CurrentVersion + "）";
                _appStatus.ForeColor = Theme.Green;
                _appDetail.Text = "发布页：" + info.Url;
                _btnOpen.Text = "打开发布页";
            }
        }

        private void UpdateCatalogStatus()
        {
            var info = Setup.LoadCatalogInfo();
            string upd = string.IsNullOrEmpty(info.Updated) ? "updated 未标注" : "updated " + info.Updated;
            _catStatus.Text = upd + " · " + info.Components.Count + " 项组件";
            _catStatus.ForeColor = string.IsNullOrEmpty(info.Updated) ? Theme.Muted : Theme.Green;
            string src = "内置清单";
            if (info.FromCache) src = "缓存清单（" + info.Source + "）";
            else if (!string.IsNullOrEmpty(info.Source) && info.Source != "内置清单" && !info.Source.StartsWith("备用列表")) src = "自定义清单（" + info.Source + "）";
            else if (info.Source.StartsWith("备用列表")) src = info.Source;
            _catDetail.Text = "来源：" + src;
        }

        private void RefreshCatalogAsync()
        {
            if (_busy) return;
            _busy = true;
            _btnRefresh.Enabled = false;
            _catDetail.Text = "正在刷新清单…";
            _catDetail.ForeColor = Theme.Muted;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string msg;
                bool ok = Setup.RefreshCatalog(out msg);
                Ui(delegate
                {
                    _busy = false;
                    _btnRefresh.Enabled = true;
                    UpdateCatalogStatus();
                    if (!ok)
                    {
                        _catDetail.Text = msg;
                        _catDetail.ForeColor = Theme.Red;
                    }
                    else
                    {
                        _catDetail.Text = msg;
                        _catDetail.ForeColor = Theme.Green;
                    }
                });
            });
        }

        private void OpenReleasePage()
        {
            string url = (_lastUpdate != null && !string.IsNullOrEmpty(_lastUpdate.Url)) ? _lastUpdate.Url : Setup.DefaultReleasePage;
            if (!Setup.IsSafeRemoteUrl(url)) return;
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch { }
        }

        private void Ui(Action action)
        {
            if (IsDisposed) return;
            try
            {
                if (InvokeRequired) BeginInvoke(action);
                else action();
            }
            catch { }
        }
    }

    /// <summary>DSH 候选选择窗：多个强候选或仅有弱候选时让用户手动选择。</summary>
    internal class DshPickerDialog : Form
    {
        private readonly ListBox _list;
        private DshCandidate _result;

        private class Item
        {
            public DshCandidate Candidate;
            public override string ToString() { return Candidate.Describe(); }
        }

        private DshPickerDialog(IWin32Window owner, List<DshCandidate> candidates, bool multiple)
        {
            Theme.SetupForm(this);
            Text = "选择 DSH 实例";
            Font = Theme.F9;
            BackColor = Color.White;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ShowIcon = false;
            StartPosition = owner == null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
            ClientSize = new Size(620, 330);

            var title = new Label
            {
                Text = multiple ? "发现多个可确认的 DSH 实例" : "只发现待确认的 DSH 候选",
                Font = new Font("Microsoft YaHei UI", 12f, FontStyle.Bold),
                ForeColor = Theme.Text,
                BackColor = Color.White,
                AutoSize = false,
                Location = new Point(20, 16),
                Size = new Size(580, 26)
            };
            var hint = new Label
            {
                Text = multiple ? "请选择要连接的实例（不会自动切换到其他实例）：" : "未能确认进程身份，请确认后再选择要连接的地址：",
                Font = Theme.F85,
                ForeColor = Theme.Muted,
                BackColor = Color.White,
                AutoSize = false,
                Location = new Point(20, 46),
                Size = new Size(580, 22)
            };
            _list = new ListBox
            {
                Font = Theme.F9,
                Location = new Point(20, 76),
                Size = new Size(580, 190),
                IntegralHeight = false,
                AccessibleName = "DSH 候选"
            };
            foreach (var c in candidates)
                _list.Items.Add(new Item { Candidate = c });
            if (_list.Items.Count > 0) _list.SelectedIndex = 0;
            _list.DoubleClick += delegate { AcceptChoice(); };

            var btnOk = new ModernButton { Text = "连接此实例", Size = new Size(104, 32), Font = Theme.F9 };
            btnOk.FillColor = Theme.Primary;
            btnOk.Click += delegate { AcceptChoice(); };
            var btnCancel = new ModernButton { Text = "取消", Size = new Size(80, 32), Font = Theme.F9 };
            btnCancel.MakeOutline(Theme.Border, Color.FromArgb(51, 65, 85));
            btnCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            btnOk.Location = new Point(620 - 20 - btnOk.Width, 330 - 20 - btnOk.Height);
            btnCancel.Location = new Point(btnOk.Left - 10 - btnCancel.Width, btnOk.Top);

            Controls.Add(title);
            Controls.Add(hint);
            Controls.Add(_list);
            Controls.Add(btnOk);
            Controls.Add(btnCancel);
            AcceptButton = btnOk;
            CancelButton = btnCancel;
            btnOk.AccessibleName = "连接所选 DSH 实例";
            btnCancel.AccessibleName = "取消选择 DSH 实例";
            Theme.ApplyTestScale(this);
        }

        private void AcceptChoice()
        {
            var item = _list.SelectedItem as Item;
            if (item != null) _result = item.Candidate;
            DialogResult = DialogResult.OK;
            Close();
        }

        internal static DshPickerDialog CreateForShot(List<DshCandidate> candidates, bool multiple)
        {
            return new DshPickerDialog(null, candidates, multiple);
        }

        public static DshCandidate Pick(IWin32Window owner, List<DshCandidate> candidates, bool multiple)
        {
            if (candidates == null || candidates.Count == 0) return null;
            using (var d = new DshPickerDialog(owner, candidates, multiple))
            {
                d.ShowDialog(owner);
                return d._result;
            }
        }
    }
}
