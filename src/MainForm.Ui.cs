using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace Saber
{
    internal partial class MainForm
    {
        private void BuildUi()
        {
            SuspendLayout();

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = Color.Transparent,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            root.Controls.Add(BuildHeader(), 0, 0);
            root.Controls.Add(BuildToolbar(), 0, 1);
            root.Controls.Add(BuildContent(), 0, 2);

            _status = BuildStatusStrip();
            Controls.Add(root);
            Controls.Add(_status);
            ResumeLayout(true);
        }

        private Panel BuildHeader()
        {
            _header = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = new Padding(0) };
            _header.Paint += delegate (object s, PaintEventArgs e)
            {
                var g = e.Graphics;
                // 背景插画已铺满整窗，这里不再单独叠 hero，避免与窗口背景出现拼接缝。
                // 左白右透：标题区保持干净，右侧让插画透出来
                int w = Math.Max(1, _header.Width);
                using (var brush = new LinearGradientBrush(new Rectangle(0, 0, w, 2), Color.White, Color.Transparent, LinearGradientMode.Horizontal))
                {
                    var blend = new ColorBlend(5);
                    blend.Colors = new[]
                    {
                        Color.FromArgb(250, 255, 255, 255),
                        Color.FromArgb(246, 255, 255, 255),
                        Color.FromArgb(180, 255, 255, 255),
                        Color.FromArgb(0, 255, 255, 255),
                        Color.FromArgb(0, 255, 255, 255)
                    };
                    blend.Positions = new[] { 0f, 0.42f, 0.62f, 0.9f, 1f };
                    brush.InterpolationColors = blend;
                    g.FillRectangle(brush, 0, 0, w, _header.Height);
                }
                using (var pen = new Pen(Theme.Border, 1))
                    g.DrawLine(pen, 0, _header.Height - 1, _header.Width, _header.Height - 1);
            };

            _mascot = new SaberMascot { Location = new Point(20, 20) };
            _mascot.Poked += delegate { PokeSaber(); };
            _tips.SetToolTip(_mascot, "摸摸头（会记住的）");

            var title = new Label
            {
                Text = AppInfo.ProductName,
                Font = Theme.F16B,
                ForeColor = Theme.Text,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(106, 16)
            };
            var subtitle = new Label
            {
                Text = "QQ 机器人 · 语音合成 · 桥接 一体化启动器",
                Font = Theme.F85,
                ForeColor = Theme.Muted,
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(108, 52)
            };
            _bondLabel = new Label
            {
                Text = "❤ 羁绊 0 · 摸摸头",
                Font = Theme.F8,
                ForeColor = Color.FromArgb(180, 132, 46),
                BackColor = Color.Transparent,
                AutoSize = true,
                Location = new Point(108, 78),
                Cursor = Cursors.Hand
            };
            _bondLabel.Click += delegate { PokeSaber(); };
            _tips.SetToolTip(_bondLabel, "点一下也算摸头");

            _dshPill = new Pill { Size = new Size(148, 30), Text = "DSH 检测中" };
            _dshPill.Click += delegate { OpenDsh(); };

            _btnSettings = new ModernButton { Text = "设置", Size = new Size(72, 30) };
            _btnSettings.MakeOutline(Theme.Border, Color.FromArgb(51, 65, 85));
            _btnSettings.AccessibleName = "打开设置";
            _btnSettings.Click += delegate { ShowSettings(); };

            _header.Controls.Add(_mascot);
            _header.Controls.Add(title);
            _header.Controls.Add(subtitle);
            _header.Controls.Add(_bondLabel);
            _header.Controls.Add(_dshPill);
            _header.Controls.Add(_btnSettings);
            _header.Resize += delegate { LayoutHeaderRight(); };
            LayoutHeaderRight();
            return _header;
        }

        private void RefreshScaledLayout()
        {
            LayoutHeaderRight();
            if (_layoutToolbar != null) _layoutToolbar();
            if (_layoutQuickCard != null) _layoutQuickCard();
            if (_layoutLogHead != null) _layoutLogHead();
        }

        private void LayoutHeaderRight()
        {
            if (_header == null || _dshPill == null) return;
            int top = Theme.S(_header, 24);
            _dshPill.Location = new Point(_header.Width - Theme.S(_header, 20) - _dshPill.Width, top);
            _btnSettings.Location = new Point(_dshPill.Left - Theme.S(_header, 10) - _btnSettings.Width, top);
        }

        private void SetupBackdrop()
        {
            _backdropTimer = new System.Windows.Forms.Timer { Interval = 180 };
            _backdropTimer.Tick += delegate { _backdropTimer.Stop(); RefreshBackdrop(); };
            Resize += delegate
            {
                if (_bubble != null) _bubble.HideBubble();
                if (_backdropTimer == null) return;
                _backdropTimer.Stop();
                _backdropTimer.Start();
            };
            RefreshBackdrop();
        }

        private void RefreshBackdrop()
        {
            if (IsDisposed) return;
            if (!_settings.ShowArt || !Backdrop.Available)
            {
                var oldClear = BackgroundImage;
                BackgroundImage = null;
                if (oldClear != null) _oldBackdrops.Add(oldClear);
                Invalidate(true);
                return;
            }
            var bmp = Backdrop.Compose(ClientSize);
            var old = BackgroundImage;
            BackgroundImage = bmp;
            BackgroundImageLayout = ImageLayout.None;
            if (old != null) _oldBackdrops.Add(old);
            Invalidate(true);
        }

        private Panel BuildToolbar()
        {
            var bar = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = new Padding(0) };

            _btnStartAll = new ModernButton { Text = "一键启动", Size = new Size(112, 34), Location = new Point(20, 10) };
            _btnStartAll.Font = Theme.F9B;
            _btnStartAll.Click += async delegate { await StartAllAsync(false); };

            _btnStopAll = new ModernButton { Text = "全部停止", Size = new Size(88, 34), Location = new Point(140, 10) };
            _btnStopAll.MakeDangerOutline();
            _btnStopAll.Click += delegate { StopAllClicked(); };

            _btnRestart = new ModernButton { Text = "重启后端", Size = new Size(88, 34), Location = new Point(236, 10) };
            _btnRestart.MakeOutline(Theme.Border, Color.FromArgb(51, 65, 85));
            _btnRestart.Click += async delegate { await RestartBackendAsync(); };

            _btnCheck = new ModernButton { Text = "自检", Size = new Size(72, 34), Location = new Point(332, 10) };
            _btnCheck.MakeOutline(Theme.Border, Color.FromArgb(51, 65, 85));
            _btnCheck.Click += delegate { ShowCheckDialog(); };

            _btnMenu = new ModernButton { Text = "菜单", Size = new Size(72, 34), Location = new Point(412, 10) };
            _btnMenu.MakeOutline(Theme.Border, Color.FromArgb(51, 65, 85));
            _btnMenu.Click += delegate { ShowMenu(); };

            _autoRefresh = new CheckBox
            {
                Text = "自动刷新",
                Checked = true,
                AutoSize = true,
                Font = Theme.F85,
                ForeColor = Theme.Muted,
                BackColor = Color.Transparent,
                AccessibleRole = AccessibleRole.CheckButton,
                AccessibleName = "自动刷新状态"
            };
            _autoRefresh.CheckedChanged += delegate
            {
                if (_autoRefresh.Checked) RefreshStatus();
            };
            _lastCheckLabel = new Label
            {
                Text = "尚未检查",
                Font = Theme.F85,
                ForeColor = Theme.Slate,
                BackColor = Color.Transparent,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleRight
            };

            bar.Controls.Add(_btnStartAll);
            bar.Controls.Add(_btnStopAll);
            bar.Controls.Add(_btnRestart);
            bar.Controls.Add(_btnCheck);
            bar.Controls.Add(_btnMenu);
            bar.Controls.Add(_autoRefresh);
            bar.Controls.Add(_lastCheckLabel);

            _layoutToolbar = delegate
            {
                _autoRefresh.Location = new Point(bar.Width - Theme.S(bar, 20) - _autoRefresh.Width, Theme.S(bar, 17));
                _lastCheckLabel.SetBounds(_autoRefresh.Left - Theme.S(bar, 10) - Theme.S(bar, 150), Theme.S(bar, 16), Theme.S(bar, 150), Theme.S(bar, 20));
            };
            bar.Resize += delegate { if (_layoutToolbar != null) _layoutToolbar(); };
            return bar;
        }

        private Panel BuildContent()
        {
            var content = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(20, 14, 20, 14), Margin = new Padding(0) };
            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                BackColor = Color.Transparent,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 342));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 12));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _cardsGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 3,
                BackColor = Color.Transparent,
                Margin = new Padding(0),
                Padding = new Padding(0)
            };
            _cardsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            _cardsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            for (int i = 0; i < 3; i++)
                _cardsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 33.333f));

            var snow = MakeCard("snow", "SnowLuma", "QQ 网关 · :3000 / :3001");
            var gsv = MakeCard("gsv", "GPT-SoVITS", "语音合成 · :9880");
            var voxd = MakeCard("voxd", "voxd", "语音前端 · :8765");
            var bridge = MakeCard("bridge", "SurfCore 桥接", "QQ ↔ DSH · 控制台 :3100");
            var dsh = MakeCard("dsh", "DeepSeek Harness", "DSH 桌面端");
            var quick = BuildQuickCard();

            AddCard(snow, 0, 0, true);
            AddCard(gsv, 1, 0, false);
            AddCard(voxd, 0, 1, true);
            AddCard(bridge, 1, 1, false);
            AddCard(dsh, 0, 2, true);
            AddCard(quick, 1, 2, false);

            _logCard = BuildLogCard();

            grid.Controls.Add(_cardsGrid, 0, 0);
            grid.Controls.Add(new Panel { BackColor = Color.Transparent, Dock = DockStyle.Fill, Margin = new Padding(0) }, 0, 1);
            grid.Controls.Add(_logCard, 0, 2);
            content.Controls.Add(grid);
            return content;
        }

        private ServiceCard MakeCard(string id, string title, string subtitle)
        {
            var card = new ServiceCard(id, title, subtitle) { Dock = DockStyle.Fill };
            card.ActionClick += delegate
            {
                if (id == "dsh")
                {
                    if (_dshAlive) OpenDsh();
                    else SyncDshClicked();
                    return;
                }
                if (IsServiceUp(id))
                {
                    Cursor = Cursors.WaitCursor;
                    StopOneCore(id, false);
                    Cursor = Cursors.Default;
                }
                else
                {
                    _supervisor.Launch(id, false);
                    RefreshStatus();
                }
            };
            card.CardClick += delegate { SelectLogForCard(id); };
            _cards[id] = card;
            _tips.SetToolTip(card, "点击卡片在下方查看该服务日志");
            return card;
        }

        private void AddCard(Control card, int col, int row, bool left)
        {
            card.Margin = new Padding(0, 0, left ? 12 : 0, 12);
            _cardsGrid.Controls.Add(card, col, row);
        }

        private CardPanel BuildQuickCard()
        {
            var card = new CardPanel { Dock = DockStyle.Fill };
            var title = new Label
            {
                Text = "快捷入口",
                Font = Theme.F105B,
                ForeColor = Theme.Text,
                BackColor = Color.White,
                AutoSize = true,
                Location = new Point(22, 13)
            };
            _summaryCount = new Label
            {
                Text = "0 / 5 运行中",
                Font = Theme.F9B,
                ForeColor = Theme.Slate,
                BackColor = Color.White,
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleRight,
                Location = new Point(300, 15),
                Size = new Size(160, 18)
            };
            var hint = new Label
            {
                Text = "点左侧卡片可查看对应日志",
                Font = Theme.F85,
                ForeColor = Theme.Muted,
                BackColor = Color.White,
                AutoSize = true,
                Location = new Point(22, 39)
            };

            var b1 = QuickButton("QQ 网页", 18, delegate { OpenUrl(_webuiUrl); });
            var b2 = QuickButton("桥接控制台", 128, delegate { OpenUrl("http://127.0.0.1:" + _consolePort); });
            var b3 = QuickButton("语音日志", 238, delegate { OpenVoiceLog(); });
            var b4 = QuickButton("打开 DSH", 348, delegate { OpenDsh(); });

            card.Controls.Add(title);
            card.Controls.Add(_summaryCount);
            card.Controls.Add(hint);
            card.Controls.Add(b1);
            card.Controls.Add(b2);
            card.Controls.Add(b3);
            card.Controls.Add(b4);
            _layoutQuickCard = delegate
            {
                _summaryCount.SetBounds(card.Width - Theme.S(card, 182), Theme.S(card, 15), Theme.S(card, 160), Theme.S(card, 18));
                int y = Math.Max(Theme.S(card, 58), card.Height - Theme.S(card, 42));
                int bw = Theme.S(card, 100), bh = Theme.S(card, 26), gap = Theme.S(card, 10);
                b1.SetBounds(Theme.S(card, 18), y, bw, bh);
                b2.SetBounds(b1.Right + gap, y, bw, bh);
                b3.SetBounds(b2.Right + gap, y, bw, bh);
                b4.SetBounds(b3.Right + gap, y, bw, bh);
            };
            card.Resize += delegate { if (_layoutQuickCard != null) _layoutQuickCard(); };
            return card;
        }

        private ModernButton QuickButton(string text, int x, EventHandler click)
        {
            var b = new ModernButton { Text = text, Location = new Point(x, 70), Size = new Size(100, 26), Font = Theme.F85 };
            b.MakeOutline(Theme.Border, Color.FromArgb(51, 65, 85));
            b.Click += click;
            return b;
        }

        private CardPanel BuildLogCard()
        {
            var card = new CardPanel { Dock = DockStyle.Fill, Padding = new Padding(0), Margin = new Padding(0) };
            var body = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(12, 0, 12, 12) };
            _logBox = new RichTextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                BackColor = Theme.LogBg,
                ForeColor = Theme.LogText,
                Font = Theme.Mono,
                ReadOnly = true,
                WordWrap = false,
                ScrollBars = RichTextBoxScrollBars.Both,
                DetectUrls = false,
                HideSelection = false,
                Text = ""
            };
            _logBox.Enter += delegate { };
            body.Controls.Add(_logBox);

            var head = new Panel { Dock = DockStyle.Top, Height = 42, BackColor = Color.White };
            var caption = new Label
            {
                Text = "运行日志",
                Font = Theme.F10B,
                ForeColor = Theme.Text,
                BackColor = Color.White,
                AutoSize = true,
                Location = new Point(16, 11)
            };
            _logSource = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = Theme.F85,
                Size = new Size(132, 26),
                Location = new Point(126, 8),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White
            };
            _logSource.AccessibleName = "选择要查看的日志来源";
            _logSource.Items.AddRange(new object[] { "应用", "桥接", "SnowLuma", "GPT-SoVITS", "voxd" });
            _logSource.SelectedIndex = 1;
            _logSource.SelectedIndexChanged += delegate { ReloadLog(true); };

            _logAuto = new CheckBox
            {
                Text = "自动刷新",
                Checked = true,
                AutoSize = true,
                Font = Theme.F85,
                ForeColor = Theme.Muted,
                BackColor = Color.White,
                Location = new Point(272, 12),
                AccessibleRole = AccessibleRole.CheckButton,
                AccessibleName = "自动刷新日志"
            };

            var btnRefresh = new ModernButton { Text = "刷新", Size = new Size(56, 26), Font = Theme.F85 };
            btnRefresh.MakeOutline(Theme.Border, Color.FromArgb(51, 65, 85));
            btnRefresh.Click += delegate { ReloadLog(true); };
            var btnFolder = new ModernButton { Text = "打开目录", Size = new Size(78, 26), Font = Theme.F85 };
            btnFolder.MakeOutline(Theme.Border, Color.FromArgb(51, 65, 85));
            btnFolder.Click += delegate { OpenFolder(Log.Dir); };

            head.Controls.Add(caption);
            head.Controls.Add(_logSource);
            head.Controls.Add(_logAuto);
            head.Controls.Add(btnRefresh);
            head.Controls.Add(btnFolder);
            _layoutLogHead = delegate
            {
                btnFolder.Location = new Point(head.Width - Theme.S(head, 16) - btnFolder.Width, Theme.S(head, 8));
                btnRefresh.Location = new Point(btnFolder.Left - Theme.S(head, 8) - btnRefresh.Width, Theme.S(head, 8));
            };
            head.Resize += delegate { if (_layoutLogHead != null) _layoutLogHead(); };

            card.Controls.Add(body);
            card.Controls.Add(head);
            return card;
        }

        private StatusStrip BuildStatusStrip()
        {
            var strip = new StatusStrip
            {
                BackColor = Color.FromArgb(250, 247, 238),
                SizingGrip = false,
                Font = Theme.F85,
                Padding = new Padding(10, 0, 10, 0),
                Height = 26
            };
            strip.Paint += delegate (object s, PaintEventArgs e)
            {
                using (var pen = new Pen(Theme.Border, 1))
                    e.Graphics.DrawLine(pen, 0, 0, strip.Width, 0);
            };
            _progress = new ToolStripProgressBar
            {
                Style = ProgressBarStyle.Marquee,
                Visible = false,
                Size = new Size(110, 14),
                Margin = new Padding(0, 5, 10, 0)
            };
            _statusText = new ToolStripStatusLabel("就绪") { ForeColor = Theme.Muted, Spring = false };
            _statusVersion = new ToolStripStatusLabel("v" + AppVersion) { ForeColor = Theme.Slate, Spring = true, TextAlign = ContentAlignment.MiddleRight };
            strip.Items.Add(_progress);
            strip.Items.Add(_statusText);
            strip.Items.Add(_statusVersion);
            return strip;
        }
    }
}
