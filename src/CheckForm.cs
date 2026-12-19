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

}
