using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Saber
{
    internal class MainForm : Form
    {
        public const string AppVersion = "1.5.0";

        private AppSettings _settings;
        private SurfConfig _cfg;
        private readonly bool _shotMode;

        private int _consolePort = 3100;
        private int _gsvPort = 9880;
        private int _voxdPort = 8765;
        private int _snowHttpPort = 3000;
        private int _snowWsPort = 3001;
        private int _webuiPort = 5099;
        private string _snowHttpUrl = "";
        private string _snowWsUrl = "";
        private string _snowToken = "";
        private string _webuiUrl = "";
        private string _dshUrl = "";
        private string _ownerQQ = "";
        private string _snowLogin = null;

        private readonly List<ServiceDef> _defs = new List<ServiceDef>();
        private readonly Dictionary<string, ServiceCard> _cards = new Dictionary<string, ServiceCard>();
        private readonly Dictionary<string, Process> _procs = new Dictionary<string, Process>();
        private readonly Dictionary<string, DateTime> _pending = new Dictionary<string, DateTime>();
        private readonly Dictionary<string, int> _pendingSeconds = new Dictionary<string, int>();
        private readonly Dictionary<string, string> _pendingHint = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _errors = new Dictionary<string, string>();

        private bool _busy;
        private bool _stopping;
        private bool _allowClose;
        private bool _exiting;
        private bool _trayHintShown;
        private bool _probeBusy;
        private bool _dshAlive;
        private bool _bridgeWanted;
        private int _bridgeRestarts;
        private DateTime _lastBridgeExit = DateTime.MinValue;
        private DateTime _lastProbe = DateTime.MinValue;
        private CancellationTokenSource _cts;

        private Panel _header;
        private Action _layoutToolbar, _layoutQuickCard, _layoutLogHead;
        private Pill _dshPill;
        private ModernButton _btnSettings;
        private ModernButton _btnStartAll;
        private ModernButton _btnStopAll;
        private ModernButton _btnRestart;
        private ModernButton _btnCheck;
        private ModernButton _btnMenu;
        private CheckBox _autoRefresh;
        private Label _lastCheckLabel;
        private Label _summaryCount;
        private TableLayoutPanel _cardsGrid;
        private CardPanel _logCard;
        private RichTextBox _logBox;
        private ComboBox _logSource;
        private CheckBox _logAuto;
        private StatusStrip _status;
        private ToolStripStatusLabel _statusText;
        private ToolStripStatusLabel _statusVersion;
        private ToolStripProgressBar _progress;
        private NotifyIcon _tray;
        private System.Windows.Forms.Timer _tick;
        private System.Windows.Forms.Timer _logTick;
        private ToolTip _tips;
        private EventWaitHandle _activateEvent;
        private Thread _activateThread;
        private bool _activateCreated;
        private SaberMascot _mascot;
        private Label _bondLabel;
        private SpeechBubble _bubble;
        private System.Windows.Forms.Timer _bubbleTimer;
        private System.Windows.Forms.Timer _chatterTimer;
        private System.Windows.Forms.Timer _backdropTimer;
        private readonly List<Image> _oldBackdrops = new List<Image>();
        private Action _bubbleAction;

        private class ServiceDef
        {
            public string Id;
            public string Title;
            public int[] Ports;
            public string[] Names;
            public string[] CmdHints;
            public string Hint;
        }

        public MainForm(AppSettings settings, bool shotMode)
        {
            _settings = settings ?? new AppSettings();
            _shotMode = shotMode;
            Theme.SetupForm(this);

            _tips = new ToolTip();
            _tips.AutoPopDelay = 12000;

            Text = "QQ养鱼一体化控制台";
            Font = Theme.F9;
            BackColor = Theme.Bg;
            ClientSize = new Size(1020, 762);
            MinimumSize = new Size(980, 740);
            StartPosition = FormStartPosition.CenterScreen;
            DoubleBuffered = true;
            ShowInTaskbar = true;
            Icon = LoadAppIcon();

            ReloadConfig();
            BuildUi();
            ApplyDefinitions();
            SetupBackdrop();
            StartChatter();
            Theme.ApplyTestScale(this);
            RefreshScaledLayout();

            _tick = new System.Windows.Forms.Timer();
            _tick.Interval = 1500;
            _tick.Tick += delegate { OnTick(); };
            _tick.Start();

            _logTick = new System.Windows.Forms.Timer();
            _logTick.Interval = 3000;
            _logTick.Tick += delegate
            {
                if (_logAuto != null && _logAuto.Checked) ReloadLog(false);
            };
            _logTick.Start();

            Shown += delegate
            {
                RefreshScaledLayout();
                UpdateBondLabel();
                if (_shotMode) return;
                EnsureTrayVisible();
                InitialProbe();
            };

            Resize += delegate
            {
                if (WindowState == FormWindowState.Minimized && _settings.MinimizeToTray && _tray != null)
                {
                    Hide();
                    if (!_trayHintShown)
                    {
                        try
                        {
                            _tray.ShowBalloonTip(2500, "QQ养鱼一体化控制台",
                                "已收到托盘区，双击托盘图标可以重新打开；双击桌面快捷方式也能把它叫出来。",
                                ToolTipIcon.Info);
                        }
                        catch { }
                        _trayHintShown = true;
                    }
                }
            };

            if (!_shotMode)
            {
                BuildTray();
                StartActivationListener();
            }
        }

        // 第二个实例会把事件置位，这里收到后把窗口拉到前台（哪怕它藏在托盘里）。
        private void StartActivationListener()
        {
            try
            {
                _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset,
                    "Local\\SnowLumaConsole_Activate_7f2c1e36", out _activateCreated);
                _activateCreated = true;
            }
            catch (Exception ex)
            {
                Log.App("创建唤醒事件失败：" + ex.Message);
                _activateEvent = null;
                return;
            }
            _activateThread = new Thread(ActivateLoop);
            _activateThread.IsBackground = true;
            _activateThread.Start();
        }

        private void ActivateLoop()
        {
            while (!_disposed)
            {
                bool signaled = false;
                try { signaled = _activateEvent.WaitOne(800); }
                catch { break; }
                if (!signaled) continue;
                if (_disposed) break;
                try
                {
                    if (IsDisposed) break;
                    BeginInvoke(new Action(delegate
                    {
                        Log.App("收到二次启动信号，恢复窗口显示");
                        ShowFromTray();
                    }));
                }
                catch { break; }
            }
        }

        private void EnsureTrayVisible()
        {
            if (_tray == null) return;
            try
            {
                _tray.Visible = true;
                Log.App("托盘图标已创建（Visible=true）");
            }
            catch (Exception ex)
            {
                Log.App("托盘图标创建失败：" + ex.Message);
            }
        }

        // ───────────────────────────── UI ─────────────────────────────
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
                Text = "QQ养鱼一体化控制台",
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

        // ─────────────────────── 背景 / 互动 ───────────────────────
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

        private void StartChatter()
        {
            _chatterTimer = new System.Windows.Forms.Timer { Interval = 5 * 60 * 1000 };
            _chatterTimer.Tick += delegate
            {
                if (!_settings.SaberChatter || _busy || _stopping) return;
                if (_bubble != null && _bubble.Visible) return;
                SayContextual();
            };
            _chatterTimer.Start();
        }

        private void UpdateBondLabel()
        {
            if (_bondLabel == null) return;
            _bondLabel.Text = "❤ 羁绊 " + _settings.Bond + " · 摸摸头";
        }

        private void PokeSaber()
        {
            _settings.Bond = Math.Min(9999, _settings.Bond + 1);
            UpdateBondLabel();
            try { SettingsStore.Save(_settings); } catch { }
            string line;
            switch (_settings.Bond)
            {
                case 1: line = "唔……第一次摸我的头？记住你了。"; break;
                case 10: line = "十次了。你这个人，还挺有毅力的。"; break;
                case 50: line = "五十次……你是不是有点太闲了？不过，我不讨厌。"; break;
                case 100: line = "一百次。……好吧，以后我就是你的从者了。"; break;
                default: line = PickIdleLine(); break;
            }
            ShowSaberLine(line, null, null);
        }

        private int StoppedCount()
        {
            int n = 0;
            foreach (var d in _defs)
            {
                if (d.Id == "dsh") continue;
                if (!IsServiceUp(d.Id)) n++;
            }
            return n;
        }

        private string PickIdleLine()
        {
            int stopped = StoppedCount();
            if (!_dshAlive && IsServiceUp("bridge")) return "桥接在，DSH 却没回话……要不要我去同步一下端口？";
            if (stopped >= 3) return "大家都在休息呢。要开始工作了吗？";
            if (stopped == 0) return "全员到齐。今天也一起加油吧。";
            return "我在。需要的时候叫我就行。";
        }

        private void SayContextual()
        {
            if (!_settings.SaberChatter) return;
            if (!_dshAlive && IsServiceUp("bridge"))
            {
                ShowSaberLine("桥接连着，DSH 那边却没回话。要我去同步端口吗？", "帮我去同步 →",
                    delegate { SyncDshSync(true); });
                return;
            }
            int stopped = StoppedCount();
            if (stopped >= 3)
            {
                ShowSaberLine("还有 " + stopped + " 个服务没起来，要现在开始吗？", "一键启动 →",
                    delegate { var ignored = StartAllAsync(false); });
                return;
            }
            ShowSaberLine(PickIdleLine(), null, null);
        }

        private void ShowSaberLine(string text, string actionText, Action action)
        {
            if (text == null) return;
            if (!_settings.SaberChatter && action == null) return;
            EnsureBubble();
            _bubbleAction = action;
            _bubble.ShowText(text, actionText);
            int y = Theme.S(this, 112 + 54 + 8);
            if (y + _bubble.Height > ClientSize.Height - 40)
                y = Math.Max(Theme.S(this, 8), ClientSize.Height - 40 - _bubble.Height);
            _bubble.Location = new Point(Theme.S(this, 18), y);
            _bubble.BringToFront();
            _bubbleTimer.Stop();
            _bubbleTimer.Start();
        }

        private void EnsureBubble()
        {
            if (_bubble != null) return;
            _bubble = new SpeechBubble();
            _bubble.Dismiss += delegate { HideBubbleNow(); };
            _bubble.ActionClick += delegate
            {
                var action = _bubbleAction;
                HideBubbleNow();
                if (action != null)
                {
                    try { action(); }
                    catch (Exception ex) { Log.App("互动动作失败：" + ex.Message); }
                }
            };
            _bubbleTimer = new System.Windows.Forms.Timer { Interval = 7000 };
            _bubbleTimer.Tick += delegate { _bubbleTimer.Stop(); HideBubbleNow(); };
            Controls.Add(_bubble);
            _bubble.BringToFront();
        }

        private void HideBubbleNow()
        {
            if (_bubbleTimer != null) _bubbleTimer.Stop();
            if (_bubble != null) _bubble.HideBubble();
        }

        /// <summary>供 --shot-demo 截图用：弹一次气泡。</summary>
        public void DemoForShot()
        {
            PokeSaber();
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
                    Launch(id, false);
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

        // ───────────────────────────── 状态与探测 ─────────────────────────────
        private void OnTick()
        {
            if (_shotMode) return;
            CheckBridgeAutoRestart();
            if (!_autoRefresh.Checked) return;
            RefreshStatus();
            if ((DateTime.Now - _lastProbe).TotalSeconds >= 10)
            {
                _lastProbe = DateTime.Now;
                KickProbe();
            }
        }

        private void RefreshStatus()
        {
            if (_disposed) return;
            var map = Proc.ListeningByPort();
            foreach (var def in _defs)
            {
                ServiceCard card;
                if (!_cards.TryGetValue(def.Id, out card)) continue;
                int pid = FindPid(def, map);
                bool up = def.Id == "dsh" ? _dshAlive : pid > 0;

                if (_pending.ContainsKey(def.Id))
                {
                    if (up)
                    {
                        _pending.Remove(def.Id);
                        _errors.Remove(def.Id);
                        Log.App(def.Title + " 已就绪");
                    }
                    else if (!_busy && DateTime.Now >= _pending[def.Id])
                    {
                        _pending.Remove(def.Id);
                        int secs;
                        _pendingSeconds.TryGetValue(def.Id, out secs);
                        SetError(def.Id, "启动超时（" + secs + " 秒），请查看日志");
                    }
                    else if (ProcHasExited(def.Id))
                    {
                        _pending.Remove(def.Id);
                        SetError(def.Id, "进程已退出（退出码 " + ExitCodeSafe(ProcFor(def.Id)) + "）");
                    }
                }

                if (_pending.ContainsKey(def.Id))
                {
                    string hint;
                    if (!_pendingHint.TryGetValue(def.Id, out hint)) hint = "正在启动…";
                    card.SetState("启动中…", hint, Theme.Amber, true, false);
                    if (def.Id == "dsh") card.SetCustomAction("启动中…", false, false);
                    continue;
                }

                if (def.Id == "dsh")
                {
                    if (_dshAlive)
                    {
                        card.SetState("已连接", "端口探测正常 · 菜单可重新同步", Theme.Green, false, false);
                        card.SetCustomAction("打开", true, false);
                    }
                    else
                    {
                        card.SetState("未连接", string.IsNullOrEmpty(_dshUrl) ? "未配置 DSH 地址" : "菜单 → 同步 DSH 端口", Theme.Amber, false, false);
                        card.SetCustomAction("同步", true, false);
                    }
                    continue;
                }

                if (up)
                {
                    _errors.Remove(def.Id);
                    Color tone = Theme.Green;
                    string detail;
                    if (def.Id == "snow")
                        detail = "PID " + pid + " · " + (_snowLogin == null ? "QQ 网关已就绪" : _snowLogin);
                    else if (def.Id == "bridge")
                    {
                        detail = "PID " + pid + " · 控制台端口 " + _consolePort;
                        if (!_dshAlive) { tone = Theme.Amber; detail += " · DSH 未连接"; }
                    }
                    else if (def.Id == "gsv")
                        detail = "PID " + pid + " · 127.0.0.1:" + _gsvPort;
                    else
                        detail = "PID " + pid + " · 127.0.0.1:" + _voxdPort;
                    card.SetState("运行中", detail, tone, false, true);
                    card.SetCustomAction("停止", true, true);
                }
                else
                {
                    if (ProcHasExited(def.Id) && !_errors.ContainsKey(def.Id))
                        SetError(def.Id, "进程已退出（退出码 " + ExitCodeSafe(ProcFor(def.Id)) + "）");
                    string err;
                    string detail = _errors.TryGetValue(def.Id, out err) ? err : def.Hint;
                    card.SetState("已停止", detail, Theme.Red, false, false);
                    card.SetCustomAction("启动", true, false);
                }
            }

            UpdateDshPill();
            UpdateSummary(map);
            _lastCheckLabel.Text = "检查于 " + DateTime.Now.ToString("HH:mm:ss");
        }

        private void UpdateDshPill()
        {
            if (_dshPill == null) return;
            if (string.IsNullOrEmpty(_dshUrl))
            {
                _dshPill.DotColor = Theme.Slate;
                _dshPill.Text = "DSH 未配置";
            }
            else if (_dshAlive)
            {
                _dshPill.DotColor = Theme.Green;
                _dshPill.Text = "DSH 已连接";
            }
            else
            {
                _dshPill.DotColor = Theme.Red;
                _dshPill.Text = "DSH 未连接";
            }
        }

        private void UpdateSummary(Dictionary<int, Listener> map)
        {
            if (_summaryCount == null) return;
            int up = _defs.Count(d => d.Id == "dsh" ? _dshAlive : FindPid(d, map) > 0);
            _summaryCount.Text = up + " / " + _defs.Count + " 运行中";
            _summaryCount.ForeColor = up == _defs.Count ? Theme.Green : (up == 0 ? Theme.Slate : Theme.Amber);
        }

        private void KickProbe()
        {
            if (_probeBusy || _disposed) return;
            _probeBusy = true;
            string url = _dshUrl;
            bool snowUp = IsServiceUp("snow");
            string snowHttp = _snowHttpUrl;
            string token = _snowToken;
            Task.Run(delegate
            {
                bool dsh = false;
                string snowInfo = null;
                try { dsh = Http.LooksLikeDsh(url, 1800); } catch { }
                if (snowUp)
                {
                    try { snowInfo = ProbeSnowLogin(snowHttp, token); } catch { }
                }
                try
                {
                    if (IsDisposed) return;
                    BeginInvoke(new Action(delegate
                    {
                        _dshAlive = dsh;
                        if (snowInfo != null) _snowLogin = snowInfo;
                        _probeBusy = false;
                        RefreshStatus();
                    }));
                }
                catch { _probeBusy = false; }
            });
        }

        private string ProbeSnowLogin(string httpUrl, string token)
        {
            try
            {
                var url = (httpUrl ?? "").Trim().TrimEnd('/');
                if (url.Length == 0) return null;
                var q = url + "/get_login_info";
                if (!string.IsNullOrEmpty(token)) q += "?access_token=" + Uri.EscapeDataString(token);
                var r = Http.Get(q, 1500);
                if (r.Status != 200 || r.Body == null) return null;
                var d = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(r.Body);
                if (d == null) return null;
                object rc;
                if (d.TryGetValue("retcode", out rc) && Convert.ToInt32(rc) == 0)
                {
                    object dataObj;
                    if (d.TryGetValue("data", out dataObj))
                    {
                        var data = dataObj as Dictionary<string, object>;
                        if (data != null)
                        {
                            object nick;
                            if (data.TryGetValue("nickname", out nick) && nick != null)
                                return "QQ " + Convert.ToString(nick) + " 在线";
                        }
                    }
                    return "QQ 已登录";
                }
                return "等待扫码登录";
            }
            catch { return null; }
        }

        private void InitialProbe()
        {
            Log.App("控制台启动 · 程序目录 " + SettingsStore.AppDir + " · 数据目录 " + SettingsStore.Root + (SettingsStore.Portable ? "（便携模式）" : ""));
            RefreshStatus();
            KickProbe();
            Task.Run(delegate
            {
                DshSyncResult result = null;
                string previous = _dshUrl;
                try
                {
                    var cur = Http.ProbeDsh(previous, 2000, null);
                    if (cur.Level == DshProbeLevel.None) result = PerformDshSync(false, false);
                    else result = new DshSyncResult { Ok = true, Code = 0, Url = previous, Message = "当前地址可用" };
                }
                catch { }
                try
                {
                    if (IsDisposed) return;
                    BeginInvoke(new Action(delegate
                    {
                        if (result == null) { _dshAlive = false; RefreshStatus(); return; }
                        if (result.Ok && result.Url != previous)
                        {
                            _settings.LastDshUrl = result.Url;
                            try { SettingsStore.Save(_settings); } catch { }
                            ReloadConfig();
                            Log.App("已自动同步 DSH 端口 → " + result.Url);
                            KickProbe();
                        }
                        else if (!result.Ok && result.Candidates.Count > 0)
                        {
                            Log.App("DSH 同步未自动执行：" + result.Message.Replace("\r\n", " ") + "；候选：" +
                                string.Join("；", result.Candidates.Select(c => c.Describe()).ToArray()));
                        }
                        _dshAlive = result.Ok;
                        RefreshStatus();
                    }));
                }
                catch { }
            });
        }

        private static DshCandidate NewCandidate(string url, int port, int pid, string name, DshProbeResult pr)
        {
            return new DshCandidate
            {
                Url = url,
                Port = port,
                Pid = pid,
                ProcessName = name ?? "",
                Level = pr.Level,
                Evidence = pr.Evidence ?? ""
            };
        }

        /// <summary>枚举所有 DSH 候选并分级（Strong / Weak），不修改任何配置。</summary>
        private List<DshCandidate> ScanDshCandidates()
        {
            var list = new List<DshCandidate>();
            try
            {
                var map = Proc.ListeningByPort();
                var skip = new HashSet<int> { 80, 443, 3128, 5173, 9229, 8080 };
                foreach (var d in _defs)
                {
                    if (d.Id == "dsh") continue;
                    foreach (var p in d.Ports) skip.Add(p);
                }
                var seen = new HashSet<int>();
                int lookups = 0;
                int probes = 0;
                foreach (var kv in map)
                {
                    var l = kv.Value;
                    if (!l.Local.StartsWith("127.")) continue;
                    if (skip.Contains(l.Port) || seen.Contains(l.Port)) continue;
                    string name = Proc.Name(l.Pid);
                    bool match = name != null && Regex.IsMatch(name, "harness|dsh|deepseek", RegexOptions.IgnoreCase);
                    ProcDetail det = null;
                    if (!match)
                    {
                        if (name != null && !Regex.IsMatch(name, "node|electron|deepseek|harness|dsh", RegexOptions.IgnoreCase)) continue;
                        if (lookups >= 10) continue;
                        lookups++;
                        det = Proc.Detail(l.Pid);
                        match = det.CommandLine != null && Regex.IsMatch(det.CommandLine, @"harness|dsh|app\.asar", RegexOptions.IgnoreCase);
                    }
                    if (!match) continue;
                    if (probes >= 6) break;
                    probes++;
                    seen.Add(l.Port);
                    string url = "http://127.0.0.1:" + l.Port;
                    if (det == null) det = Proc.Detail(l.Pid);
                    var pr = Http.ProbeDsh(url, 1500, det);
                    if (pr.Level == DshProbeLevel.None) continue;
                    list.Add(NewCandidate(url, l.Port, l.Pid, name, pr));
                }
                int blind = 0;
                foreach (var kv in map)
                {
                    var l = kv.Value;
                    if (!l.Local.StartsWith("127.")) continue;
                    if (l.Port < 1024 || skip.Contains(l.Port) || seen.Contains(l.Port)) continue;
                    if (blind >= 24) break;
                    blind++;
                    seen.Add(l.Port);
                    string url = "http://127.0.0.1:" + l.Port;
                    var pr = Http.ProbeDsh(url, 600, null);
                    if (pr.Level == DshProbeLevel.None) continue;
                    list.Add(NewCandidate(url, l.Port, l.Pid, Proc.Name(l.Pid), pr));
                }
            }
            catch { }
            return list.OrderByDescending(c => (int)c.Level).ThenBy(c => c.Port).ToList();
        }

        private string DiscoverDshUrl()
        {
            var cands = ScanDshCandidates();
            var strong = cands.Where(c => c.Level == DshProbeLevel.Strong).ToList();
            if (strong.Count > 0) return strong[0].Url;
            return cands.Count > 0 ? cands[0].Url : null;
        }

        /// <summary>把发现的 DSH 地址写回 SurfCore 的 config.json（保留其余格式）。</summary>
        private bool WriteDshBaseUrl(string url)
        {
            try
            {
                if (string.IsNullOrEmpty(url)) return false;
                var path = Path.Combine(_settings.Paths.SurfCore, "config.json");
                if (!File.Exists(path)) return false;
                var text = File.ReadAllText(path, Encoding.UTF8);
                var rx = new Regex("(\"baseUrl\"\\s*:\\s*\")[^\"]*(\")");
                if (!rx.IsMatch(text)) return false;
                var next = rx.Replace(text, "$1" + url + "$2", 1);
                if (next == text) return true;
                File.Copy(path, path + ".bak", true);
                File.WriteAllText(path, next, new UTF8Encoding(false));
                Log.App("config.json 的 dsh.baseUrl 已更新为 " + url);
                return true;
            }
            catch (Exception ex)
            {
                Log.App("写入 config.json 失败：" + ex.Message);
                return false;
            }
        }

        // ───────────────────────────── 启动 ─────────────────────────────
        private async Task StartAllAsync(bool backendOnly)
        {
            if (_busy) return;
            _busy = true;
            _stopping = false;
            _cts = new CancellationTokenSource();
            SetBusy(true);
            _statusText.Text = "正在启动…";
            Log.App("=== 一键启动" + (backendOnly ? "（仅后端）" : "") + " ===");
            int fails = 0;
            try
            {
                if (!backendOnly)
                {
                    if (!IsServiceUp("snow"))
                    {
                        if (!await StartAndWaitAsync("snow", 120)) fails++;
                    }
                    else Log.App("SnowLuma 已在运行，跳过");
                }

                if (_cts.IsCancellationRequested) return;

                if (!IsServiceUp("gsv"))
                {
                    if (Launch("gsv", false)) Log.App("GPT-SoVITS 启动中，模型加载需要一点时间");
                }
                else Log.App("GPT-SoVITS 已在运行，跳过");

                if (!IsServiceUp("voxd"))
                {
                    if (!await StartAndWaitAsync("voxd", 90)) fails++;
                }
                else Log.App("voxd 已在运行，跳过");

                if (!IsServiceUp("bridge"))
                {
                    if (!await StartAndWaitAsync("bridge", 50)) fails++;
                }
                else Log.App("桥接已在运行，跳过");

                if (!backendOnly && _settings.OpenQQOnStart && _cts != null && !_cts.IsCancellationRequested)
                {
                    OpenUrl(_webuiUrl);
                }
            }
            catch (Exception ex)
            {
                fails++;
                Log.App("启动异常：" + ex.Message);
                SetError("app", ex.Message);
            }
            finally
            {
                bool cancelled = _cts != null && _cts.IsCancellationRequested;
                _busy = false;
                if (!_stopping) SetBusy(false);
                RefreshStatus();
                _statusText.Text = cancelled ? "启动已取消" :
                    (fails == 0 ? "全部就绪" : "启动完成，" + fails + " 项异常");
                Log.App("=== 启动结束，异常 " + fails + " 项 ===");
                if (_settings.SaberChatter)
                {
                    if (!cancelled)
                    {
                        ShowSaberLine(fails == 0
                            ? "全员到齐。今天也一起加油吧。"
                            : "有 " + fails + " 个没起来，看看日志吧？", null, null);
                    }
                }
            }
        }

        private async Task<bool> StartAndWaitAsync(string id, int seconds)
        {
            if (!Launch(id, false)) return false;
            var def = DefById(id);
            var deadline = DateTime.Now.AddSeconds(seconds);
            while (DateTime.Now < deadline)
            {
                if (_cts != null && _cts.IsCancellationRequested) return false;
                if (IsServiceUp(id))
                {
                    Log.App((def == null ? id : def.Title) + " 已就绪");
                    return true;
                }
                if (ProcHasExited(id))
                {
                    SetError(id, "进程已退出（退出码 " + ExitCodeSafe(ProcFor(id)) + "）");
                    return false;
                }
                await Task.Delay(400);
            }
            if (_cts == null || !_cts.IsCancellationRequested)
                SetError(id, "启动超时（" + seconds + " 秒），请查看日志");
            return false;
        }

        private bool Launch(string id, bool skipSync)
        {
            if (_pending.ContainsKey(id)) return false;
            switch (id)
            {
                case "snow": return LaunchSnow();
                case "gsv": return LaunchGsv();
                case "voxd": return LaunchVoxd();
                case "bridge": return LaunchBridge(skipSync);
                default: return false;
            }
        }

        private bool LaunchSnow()
        {
            var dir = _settings.Paths.SnowLuma;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                SetError("snow", "找不到 SnowLuma 目录，请在设置里修改");
                return false;
            }
            if (!File.Exists(Path.Combine(dir, "index.mjs")))
            {
                SetError("snow", "SnowLuma 目录里没有 index.mjs");
                return false;
            }
            var node = Path.Combine(dir, "node.exe");
            if (!File.Exists(node))
            {
                SetError("snow", "SnowLuma 目录里没有 node.exe");
                return false;
            }
            var ver = VersionUtil.NodeVersion(node);
            if (!VersionUtil.SnowLumaNodeOk(ver))
            {
                SetError("snow", "自带 Node 版本不满足要求（需要 ^24.22.1 或 >=26.12.1，当前 " + (ver ?? "未知") + "）");
                return false;
            }
            if (PortBlocked("snow")) return false;
            try
            {
                var p = Proc.StartService(node, "index.mjs", dir, null, "snowluma.log", null);
                _procs["snow"] = p;
                SetPending("snow", 120, "正在启动 QQ 网关…");
                Log.App("启动 SnowLuma（PID " + p.Id + "）");
                return true;
            }
            catch (Exception ex)
            {
                SetError("snow", "启动失败：" + ex.Message);
                return false;
            }
        }

        private bool LaunchGsv()
        {
            var vp = _settings.Paths.VoicePack;
            if (string.IsNullOrEmpty(vp) || !Directory.Exists(vp))
            {
                SetError("gsv", "找不到语音包目录，请在设置里修改");
                return false;
            }
            var py = Path.Combine(vp, @".venv-gsv\Scripts\pythonw.exe");
            var codeDir = Path.Combine(vp, @"vendor\GPT-SoVITS\code");
            var api = Path.Combine(codeDir, "api_v2.py");
            var cfg = Path.Combine(vp, @"logs\gsv\tts_infer.yaml");
            if (!File.Exists(py)) { SetError("gsv", "缺少 .venv-gsv 解释器"); return false; }
            if (!File.Exists(api)) { SetError("gsv", "缺少 vendor\\GPT-SoVITS\\code\\api_v2.py"); return false; }
            if (!File.Exists(cfg)) { SetError("gsv", "缺少 logs\\gsv\\tts_infer.yaml"); return false; }
            if (PortBlocked("gsv")) return false;
            try
            {
                var env = new Dictionary<string, string>();
                env["PYTHONPATH"] = Path.Combine(codeDir, "GPT_SoVITS") + ";" + codeDir;
                env["PYTHONIOENCODING"] = "utf-8";
                env["PYTHONUNBUFFERED"] = "1";
                env["PYTHONUTF8"] = "1";
                var args = "-s \"" + api + "\" -a 127.0.0.1 -p " + _gsvPort + " -c \"" + cfg + "\"";
                var p = Proc.StartService(py, args, codeDir, env, "gsv.log", null);
                _procs["gsv"] = p;
                SetPending("gsv", 240, "正在加载 GPT-SoVITS 模型…");
                Log.App("启动 GPT-SoVITS（PID " + p.Id + "，端口 " + _gsvPort + "）");
                return true;
            }
            catch (Exception ex)
            {
                SetError("gsv", "启动失败：" + ex.Message);
                return false;
            }
        }

        private bool LaunchVoxd()
        {
            var vp = _settings.Paths.VoicePack;
            if (string.IsNullOrEmpty(vp) || !Directory.Exists(vp))
            {
                SetError("voxd", "找不到语音包目录，请在设置里修改");
                return false;
            }
            var py = Path.Combine(vp, @".venv\Scripts\pythonw.exe");
            var cfg = Path.Combine(vp, "config.toml");
            if (!File.Exists(py)) { SetError("voxd", "缺少 .venv 解释器"); return false; }
            if (!File.Exists(cfg)) { SetError("voxd", "缺少 config.toml"); return false; }
            if (!Directory.Exists(Path.Combine(vp, "voxd"))) { SetError("voxd", "缺少 voxd 模块目录"); return false; }
            if (PortBlocked("voxd")) return false;
            try
            {
                var env = new Dictionary<string, string>();
                env["PYTHONIOENCODING"] = "utf-8";
                env["PYTHONUNBUFFERED"] = "1";
                env["PYTHONUTF8"] = "1";
                var args = "-m voxd --config \"" + cfg + "\"";
                var p = Proc.StartService(py, args, vp, env, "voxd.log", null);
                _procs["voxd"] = p;
                SetPending("voxd", 90, "正在启动语音服务…");
                Log.App("启动 voxd（PID " + p.Id + "，端口 " + _voxdPort + "）");
                return true;
            }
            catch (Exception ex)
            {
                SetError("voxd", "启动失败：" + ex.Message);
                return false;
            }
        }

        private bool LaunchBridge(bool skipSync)
        {
            var surf = _settings.Paths.SurfCore;
            if (string.IsNullOrEmpty(surf) || !Directory.Exists(surf))
            {
                SetError("bridge", "找不到 SurfCore 目录，请在设置里修改");
                return false;
            }
            var js = Path.Combine(surf, @"src\bridge.js");
            if (!File.Exists(js))
            {
                SetError("bridge", "缺少 src\\bridge.js");
                return false;
            }
            var node = ResolveNode();
            if (!File.Exists(node))
            {
                SetError("bridge", "找不到 node.exe，请检查设置");
                return false;
            }
            if (!skipSync)
            {
                // 桥接启动前先对齐 DSH 端口（旧端口会导致 401 假死）。
                SyncDshCore();
            }
            if (PortBlocked("bridge")) return false;
            CleanDeadLock();
            try
            {
                var p = Proc.StartService(node, "src\\bridge.js", surf, null, "bridge-stdout.log", null);
                _procs["bridge"] = p;
                _bridgeWanted = true;
                _bridgeRestarts = 0;
                _lastBridgeExit = DateTime.MinValue;
                SetPending("bridge", 50, "正在连接 DSH…");
                Log.App("启动 SurfCore 桥接（PID " + p.Id + "）");
                return true;
            }
            catch (Exception ex)
            {
                SetError("bridge", "启动失败：" + ex.Message);
                return false;
            }
        }

        private bool PortBlocked(string id)
        {
            var def = DefById(id);
            if (def == null) return false;
            var map = Proc.ListeningByPort();
            foreach (var port in def.Ports)
            {
                Listener l;
                if (!map.TryGetValue(port, out l)) continue;
                var name = Proc.Name(l.Pid);
                if (IsExpectedName(def, name))
                {
                    Log.App(def.Title + " 已在运行（PID " + l.Pid + "）");
                    return true;
                }
                SetError(id, "端口 " + port + " 被 " + (name ?? "其他程序") + "（PID " + l.Pid + "）占用");
                return true;
            }
            return false;
        }

        private bool IsExpectedName(ServiceDef def, string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            var n = name.ToLowerInvariant().Replace(".exe", "");
            return def.Names.Any(x => x.Equals(n, StringComparison.OrdinalIgnoreCase));
        }

        private void SetPending(string id, int seconds, string hint)
        {
            _pending[id] = DateTime.Now.AddSeconds(seconds);
            _pendingSeconds[id] = seconds;
            _pendingHint[id] = hint;
            _errors.Remove(id);
        }

        private void CheckBridgeAutoRestart()
        {
            if (!_settings.AutoRestartBridge || !_bridgeWanted || _stopping || _busy) return;
            if (IsServiceUp("bridge")) return;
            var p = ProcFor("bridge");
            if (p == null || !ProcHasExited("bridge")) return;
            if (_lastBridgeExit == DateTime.MinValue)
            {
                _lastBridgeExit = DateTime.Now;
                return;
            }
            if ((DateTime.Now - _lastBridgeExit).TotalSeconds < 5) return;
            if (_bridgeRestarts >= 5)
            {
                _bridgeWanted = false;
                SetError("bridge", "桥接反复退出，已停止自动重启");
                return;
            }
            int code = 0;
            try { code = p.ExitCode; } catch { }
            if (code == 2)
            {
                _bridgeWanted = false;
                SetError("bridge", "已有桥接实例在运行");
                return;
            }
            _bridgeRestarts++;
            _lastBridgeExit = DateTime.MinValue;
            Log.App("桥接退出（退出码 " + code + "），第 " + _bridgeRestarts + " 次自动重启");
            Launch("bridge", true);
        }

        // ───────────────────────────── 停止 ─────────────────────────────
        private async void StopAllClicked()
        {
            int choice = ChoiceDialog.Show(this, "停止服务",
                "请选择停止范围：\n\n全部停止：桥接、语音服务、SnowLuma（QQ 机器人下线）。\n只停后端：保留 SnowLuma，只停桥接和语音。",
                new[] { "取消", "只停后端", "全部停止" }, 0);
            if (choice <= 0) return;
            if (_busy)
            {
                if (_cts != null) _cts.Cancel();
                for (int i = 0; i < 40 && _busy; i++) await Task.Delay(120);
            }
            _statusText.Text = "正在停止…";
            Cursor = Cursors.WaitCursor;
            StopAllCore(choice == 2);
            Cursor = Cursors.Default;
            _statusText.Text = choice == 2 ? "已全部停止" : "后端已停止";
        }

        private void StopAllCore(bool includeSnow)
        {
            _stopping = true;
            _bridgeWanted = false;
            try
            {
                StopOneCore("bridge", true);
                StopOneCore("gsv", true);
                StopOneCore("voxd", true);
                if (includeSnow) StopOneCore("snow", true);
                else Log.App("保留 SnowLuma 运行");
            }
            finally
            {
                _stopping = false;
                _pending.Clear();
                if (!_busy) SetBusy(false);
                RefreshStatus();
                if (_settings.SaberChatter)
                    ShowSaberLine("收工，辛苦了。随时叫我。", null, null);
            }
        }

        private bool StopOneCore(string id, bool quiet)
        {
            var def = DefById(id);
            if (def == null) return true;
            if (id == "dsh")
            {
                if (!quiet) MessageBox.Show(this, "DSH 是独立的桌面程序，请在它自己的窗口里退出。", "提示",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }
            _pending.Remove(id);
            var map = Proc.ListeningByPort();
            int pid = FindPid(def, map);
            var own = ProcFor(id);
            if (pid == 0 && own != null && !SafeHasExited(own)) pid = own.Id;
            if (pid == 0)
            {
                _errors.Remove(id);
                if (id == "bridge") CleanDeadLock();
                Log.App(def.Title + " 未在运行");
                RefreshStatus();
                return true;
            }

            string reason;
            if (!SafeToKill(def, pid, out reason))
            {
                SetError(id, reason);
                if (!quiet) MessageBox.Show(this, reason + "\n\n为避免误杀，控制台已拒绝结束该进程。", "已拒绝停止",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }

            if (id == "bridge") KillGuardParent(pid);
            Cursor = Cursors.WaitCursor;
            Proc.KillTree(pid);
            bool gone = Proc.WaitPortGone(def.Ports, 6000);
            if (!gone)
            {
                // 旧守护脚本可能在 5 秒后把桥接拉起来，再补一刀。
                int pid2 = FindPid(def, Proc.ListeningByPort());
                if (pid2 > 0 && pid2 != pid && SafeToKill(def, pid2, out reason))
                {
                    Log.App("检测到服务被旧守护脚本重新拉起，再次停止（PID " + pid2 + "）");
                    Proc.KillTree(pid2);
                    gone = Proc.WaitPortGone(def.Ports, 6000);
                }
            }
            Cursor = Cursors.Default;

            if (!gone)
            {
                SetError(id, "停止失败：端口 " + def.Ports[0] + " 仍被占用");
                if (!quiet) MessageBox.Show(this, "停止失败：端口 " + def.Ports[0] + " 仍被占用。\n请关闭旧的启动脚本窗口后重试。",
                    "停止失败", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }

            if (own != null)
            {
                try { own.Dispose(); } catch { }
                _procs.Remove(id);
            }
            _errors.Remove(id);
            if (id == "bridge") CleanDeadLock();
            Log.App(def.Title + " 已停止（PID " + pid + "）");
            RefreshStatus();
            return true;
        }

        private bool SafeToKill(ServiceDef def, int pid, out string reason)
        {
            reason = null;
            var d = Proc.Detail(pid);
            var name = d.Name;
            if (string.IsNullOrEmpty(name))
            {
                if (ProcFor(def.Id) != null && ProcFor(def.Id).Id == pid) return true;
                reason = "无法确认 PID " + pid + " 的进程身份，已拒绝结束。";
                return false;
            }
            var n = name.ToLowerInvariant().Replace(".exe", "");
            if (!def.Names.Any(x => x.Equals(n, StringComparison.OrdinalIgnoreCase)))
            {
                reason = "端口 " + (def.Ports.Length > 0 ? def.Ports[0].ToString() : "?") +
                         " 被 " + name + "（PID " + pid + "）占用，它不是控制台托管的组件。";
                return false;
            }
            if (!string.IsNullOrEmpty(d.CommandLine) && def.CmdHints.Length > 0)
            {
                bool ok = def.CmdHints.Any(h => d.CommandLine.IndexOf(h, StringComparison.OrdinalIgnoreCase) >= 0);
                if (!ok)
                {
                    reason = "进程 " + name + "（PID " + pid + "）的命令行不匹配，已拒绝结束。";
                    return false;
                }
            }
            return true;
        }

        private void KillGuardParent(int pid)
        {
            try
            {
                var d = Proc.Detail(pid);
                if (d.ParentPid <= 0) return;
                var p = Proc.Detail(d.ParentPid);
                var pname = (p.Name ?? "").ToLowerInvariant().Replace(".exe", "");
                var pcmd = p.CommandLine ?? "";
                if (pname == "cmd" || pname == "powershell" || pname == "pwsh")
                {
                    if (Regex.IsMatch(pcmd, "start-with-dsh-port|start\\.bat|启动桥接|npm start", RegexOptions.IgnoreCase))
                    {
                        Log.App("发现旧的桥接守护脚本（PID " + d.ParentPid + "），一并结束");
                        Proc.KillTree(d.ParentPid);
                    }
                }
            }
            catch { }
        }

        private void CleanDeadLock()
        {
            try
            {
                var path = Path.Combine(_settings.Paths.SurfCore, @"state\bridge.lock");
                if (!File.Exists(path)) return;
                int pid;
                if (!int.TryParse(File.ReadAllText(path).Trim(), out pid)) return;
                if (pid > 0 && Proc.IsAlive(pid)) return;
                // PID 读不到也可能只是权限不足：只要端口还在监听就绝不动锁。
                if (Proc.ListeningByPort().ContainsKey(_consolePort)) return;
                File.Delete(path);
                Log.App("清理残留 bridge.lock（PID " + pid + " 已不存在）");
            }
            catch { }
        }

        private void CleanLockNow()
        {
            try
            {
                var path = Path.Combine(_settings.Paths.SurfCore, @"state\bridge.lock");
                if (!File.Exists(path))
                {
                    MessageBox.Show(this, "没有 bridge.lock，无需清理。", "桥接锁", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                int pid;
                int.TryParse(File.ReadAllText(path).Trim(), out pid);
                var map = Proc.ListeningByPort();
                bool portUp = map.ContainsKey(_consolePort);
                if (portUp)
                {
                    MessageBox.Show(this, "桥接端口 " + _consolePort + " 正在监听，不能删除锁文件。\n请先停止桥接。",
                        "桥接锁", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (pid > 0 && Proc.IsAlive(pid))
                {
                    MessageBox.Show(this, "锁里的 PID " + pid + " 仍然存活，但端口 " + _consolePort +
                        " 空闲。为安全起见不自动删除；启动桥接时它会被判断为过期锁。", "桥接锁",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                File.Delete(path);
                Log.App("手动清理残留 bridge.lock（PID " + pid + "）");
                MessageBox.Show(this, "已清理残留锁文件。", "桥接锁", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "清理失败：" + ex.Message, "桥接锁", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async Task RestartBackendAsync()
        {
            if (_busy) return;
            int c = ChoiceDialog.Show(this, "重启后端", "将停止并重新启动桥接、GPT-SoVITS 与 voxd，SnowLuma 保持不动。",
                new[] { "取消", "重启" }, 0);
            if (c != 1) return;
            Cursor = Cursors.WaitCursor;
            StopAllCore(false);
            Cursor = Cursors.Default;
            await StartAllAsync(true);
        }

        // ───────────────────────────── 杂项操作 ─────────────────────────────
        private void SetBusy(bool busy)
        {
            _btnStartAll.Enabled = !busy;
            _btnStartAll.Text = busy ? "启动中…" : "一键启动";
            _btnRestart.Enabled = !busy;
            _btnCheck.Enabled = !busy;
            _btnSettings.Enabled = !busy;
            _btnMenu.Enabled = !busy;
            _progress.Visible = busy;
            foreach (var card in _cards.Values) card.SetBusy(busy);
            if (busy) _statusText.Text = "正在处理…";
        }

        private void SetError(string id, string message)
        {
            string old;
            if (_errors.TryGetValue(id, out old) && old == message) return;
            _errors[id] = message;
            Log.App("[" + id + "] " + message);
        }

        private Process ProcFor(string id)
        {
            Process p;
            return _procs.TryGetValue(id, out p) ? p : null;
        }

        private bool ProcHasExited(string id)
        {
            var p = ProcFor(id);
            return p != null && SafeHasExited(p);
        }

        private static bool SafeHasExited(Process p)
        {
            try { return p.HasExited; } catch { return false; }
        }

        private static string ExitCodeSafe(Process p)
        {
            if (p == null) return "?";
            try { return p.ExitCode.ToString(); } catch { return "?"; }
        }

        private ServiceDef DefById(string id)
        {
            return _defs.FirstOrDefault(d => d.Id == id);
        }

        private int FindPid(ServiceDef def, Dictionary<int, Listener> map)
        {
            if (def == null) return 0;
            foreach (var port in def.Ports)
            {
                Listener l;
                if (map.TryGetValue(port, out l)) return l.Pid;
            }
            return 0;
        }

        private bool IsServiceUp(string id)
        {
            if (id == "dsh") return _dshAlive;
            var def = DefById(id);
            if (def == null) return false;
            var map = Proc.ListeningByPort();
            return def.Ports.Any(p => map.ContainsKey(p));
        }

        private string ResolveNode()
        {
            var n = _settings.Paths.Node;
            if (!string.IsNullOrEmpty(n) && File.Exists(n)) return n;
            if (!string.IsNullOrEmpty(_settings.Paths.SnowLuma))
            {
                var s = Path.Combine(_settings.Paths.SnowLuma, "node.exe");
                if (File.Exists(s)) return s;
            }
            return "node.exe";
        }

        private void ReloadConfig()
        {
            _cfg = ConfigStore.ReadSurf(_settings.Paths.SurfCore);
            if (_cfg != null)
            {
                if (_cfg.snowluma != null)
                {
                    if (!string.IsNullOrEmpty(_cfg.snowluma.httpUrl)) _snowHttpUrl = _cfg.snowluma.httpUrl;
                    if (!string.IsNullOrEmpty(_cfg.snowluma.wsUrl)) _snowWsUrl = _cfg.snowluma.wsUrl;
                    if (!string.IsNullOrEmpty(_cfg.snowluma.webuiUrl)) _webuiUrl = _cfg.snowluma.webuiUrl;
                    if (!string.IsNullOrEmpty(_cfg.snowluma.accessToken)) _snowToken = _cfg.snowluma.accessToken;
                }
                if (_cfg.dsh != null && !string.IsNullOrEmpty(_cfg.dsh.baseUrl)) _dshUrl = _cfg.dsh.baseUrl.Trim();
                if (_cfg.consolePort > 0) _consolePort = _cfg.consolePort;
                if (!string.IsNullOrEmpty(_cfg.ownerQQ)) _ownerQQ = _cfg.ownerQQ;
            }
            if (string.IsNullOrEmpty(_dshUrl)) _dshUrl = _settings.LastDshUrl ?? "";
            if (string.IsNullOrEmpty(_snowHttpUrl)) _snowHttpUrl = "http://127.0.0.1:3000";
            if (string.IsNullOrEmpty(_snowWsUrl)) _snowWsUrl = "ws://127.0.0.1:3001";
            if (string.IsNullOrEmpty(_webuiUrl)) _webuiUrl = "http://127.0.0.1:5099";
            _snowHttpPort = ConfigStore.ParsePort(_snowHttpUrl, 3000);
            _snowWsPort = ConfigStore.ParsePort(_snowWsUrl, 3001);
            _webuiPort = ConfigStore.ParsePort(_webuiUrl, 5099);
            ConfigStore.ReadVoicePorts(_settings.Paths.VoicePack, out _gsvPort, out _voxdPort);
            _settings.LastDshUrl = _dshUrl;
        }

        private void ApplyDefinitions()
        {
            _defs.Clear();
            _defs.Add(new ServiceDef
            {
                Id = "snow",
                Title = "SnowLuma",
                Ports = new[] { _snowHttpPort, _snowWsPort },
                Names = new[] { "node", "snowluma" },
                CmdHints = new[] { "index.mjs", "SnowLuma" },
                Hint = "首次使用需扫码登录 QQ"
            });
            _defs.Add(new ServiceDef
            {
                Id = "gsv",
                Title = "GPT-SoVITS",
                Ports = new[] { _gsvPort },
                Names = new[] { "python", "pythonw" },
                CmdHints = new[] { "api_v2.py" },
                Hint = "语音合成 · 加载模型需要 1–3 分钟"
            });
            _defs.Add(new ServiceDef
            {
                Id = "voxd",
                Title = "voxd",
                Ports = new[] { _voxdPort },
                Names = new[] { "python", "pythonw" },
                CmdHints = new[] { "voxd" },
                Hint = "TTS 前端 · 负责音色与队列"
            });
            _defs.Add(new ServiceDef
            {
                Id = "bridge",
                Title = "SurfCore 桥接",
                Ports = new[] { _consolePort },
                Names = new[] { "node" },
                CmdHints = new[] { "bridge.js" },
                Hint = "QQ ↔ DSH 消息桥接"
            });
            _defs.Add(new ServiceDef
            {
                Id = "dsh",
                Title = "DeepSeek Harness",
                Ports = new int[0],
                Names = new string[0],
                CmdHints = new string[0],
                Hint = "DSH 未运行"
            });

            SetSubtitle("snow", "QQ 网关 · :" + _snowHttpPort + " / :" + _snowWsPort);
            SetSubtitle("gsv", "语音合成 · :" + _gsvPort);
            SetSubtitle("voxd", "语音前端 · :" + _voxdPort);
            SetSubtitle("bridge", "QQ ↔ DSH · 控制台 :" + _consolePort);
            SetSubtitle("dsh", string.IsNullOrEmpty(_dshUrl) ? "未配置 DSH 地址" : _dshUrl);
        }

        private void SetSubtitle(string id, string text)
        {
            ServiceCard c;
            if (_cards.TryGetValue(id, out c)) c.SetSubtitle(text);
        }

        private void SelectLogForCard(string id)
        {
            int index = 0;
            if (id == "snow") index = 2;
            else if (id == "gsv") index = 3;
            else if (id == "voxd") index = 4;
            else if (id == "bridge") index = 1;
            if (_logSource.SelectedIndex != index) _logSource.SelectedIndex = index;
            else ReloadLog(true);
        }

        private void ReloadLog(bool force)
        {
            if (_logBox == null || _logSource == null) return;
            if (!force && _logBox.Focused) return;
            string path = null;
            switch (_logSource.SelectedIndex)
            {
                case 1:
                    path = Path.Combine(_settings.Paths.SurfCore, @"state\bridge.log");
                    if (!File.Exists(path)) path = Log.PathOf("bridge-stdout.log");
                    break;
                case 2: path = Log.PathOf("snowluma.log"); break;
                case 3: path = Log.PathOf("gsv.log"); break;
                case 4: path = Log.PathOf("voxd.log"); break;
                default: path = Log.PathOf("app.log"); break;
            }
            string text = string.IsNullOrEmpty(path) ? null : Log.TailPath(path, 240);
            if (text == null) text = "（暂无日志。启动对应服务后，这里会实时显示输出）";
            if (!force && text == _logBox.Text) return;
            bool atBottom = _logBox.TextLength == 0 ||
                _logBox.SelectionStart >= Math.Max(0, _logBox.TextLength - 2);
            _logBox.SuspendLayout();
            _logBox.Text = text;
            _logBox.ResumeLayout();
            if (force || atBottom)
            {
                _logBox.SelectionStart = _logBox.TextLength;
                _logBox.ScrollToCaret();
            }
        }

        private void OpenDsh()
        {
            if (string.IsNullOrEmpty(_dshUrl))
            {
                SyncDshClicked();
                return;
            }
            OpenUrl(_dshUrl);
        }

        private void SyncDshClicked()
        {
            bool ok = SyncDshSync(true);
            if (ok) _statusText.Text = "DSH 端口已同步";
        }

        private bool SyncDshSync(bool interactive)
        {
            return PerformDshSync(interactive, true).Ok;
        }

        internal DshSyncResult SyncDshForCli()
        {
            return PerformDshSync(false, false);
        }

        /// <summary>
        /// 同步 DSH：当前地址健康则不动；唯一强候选自动写回；多强/仅弱候选需要用户选择，不自动改配置。
        /// uiThread=false 时不操作界面也不重载配置（调用方在 UI 线程收尾）。
        /// </summary>
        private DshSyncResult PerformDshSync(bool interactive, bool uiThread)
        {
            var result = new DshSyncResult();
            if (uiThread) Cursor = Cursors.WaitCursor;
            try
            {
                var current = Http.ProbeDsh(_dshUrl, 1500, null);
                if (current.Level != DshProbeLevel.None)
                {
                    result.Ok = true;
                    result.Code = 0;
                    result.Url = _dshUrl;
                    result.Message = "当前地址可用，无需修改：" + _dshUrl +
                        (current.Level == DshProbeLevel.Weak ? "（" + current.Evidence + "）" : "");
                }
                else
                {
                    var cands = ScanDshCandidates();
                    result.Candidates = cands;
                    var strong = cands.Where(c => c.Level == DshProbeLevel.Strong).ToList();
                    DshCandidate chosen = null;
                    bool auto = false;
                    if (strong.Count == 1)
                    {
                        chosen = strong[0];
                        auto = true;
                    }
                    else if (interactive && cands.Count > 0)
                    {
                        chosen = DshPickerDialog.Pick(uiThread ? this : null, cands, strong.Count > 1);
                    }
                    if (chosen != null)
                    {
                        bool wrote = WriteDshBaseUrl(chosen.Url);
                        if (wrote)
                        {
                            result.Ok = true;
                            result.Code = 0;
                            result.Url = chosen.Url;
                            result.Message = "已" + (auto ? "自动" : "") + "同步 DSH：" + chosen.Url +
                                "\r\n已写回 SurfCore\\config.json 的 dsh.baseUrl（下次启动桥接生效）。" +
                                (chosen.Level == DshProbeLevel.Weak ? "\r\n注意：该候选未完全确认，已按你的选择采用。" : "");
                        }
                        else
                        {
                            result.Ok = false;
                            result.Code = 2;
                            result.Url = _dshUrl;
                            result.Message = "发现 DSH 候选 " + chosen.Url + "，但写入 config.json 失败（可能权限不足或未找到 SurfCore 目录）；未修改当前地址。";
                        }
                    }
                    else if (cands.Count == 0)
                    {
                        result.Ok = false;
                        result.Code = 2;
                        result.Url = _dshUrl;
                        result.Message = "端口扫描没有发现 DSH Web。请确认 DeepSeek Harness 已启动；若装了多份，可在设置里手动填写地址。";
                    }
                    else if (strong.Count > 1)
                    {
                        result.Ok = false;
                        result.Code = 3;
                        result.Url = _dshUrl;
                        result.Message = "发现 " + strong.Count + " 个可确认的 DSH 实例，未自动修改：\r\n" +
                            string.Join("\r\n", strong.Select(c => "  " + c.Describe()).ToArray());
                    }
                    else
                    {
                        result.Ok = false;
                        result.Code = 3;
                        result.Url = _dshUrl;
                        result.Message = "只发现待确认的候选（未能确认进程身份），未自动修改：\r\n" +
                            string.Join("\r\n", cands.Select(c => "  " + c.Describe()).ToArray());
                    }
                }
            }
            finally
            {
                if (uiThread) Cursor = Cursors.Default;
            }
            Log.App("同步 DSH：" + result.Message.Replace("\r\n", " ").Replace("\n", " "));
            if (uiThread)
            {
                if (result.Ok)
                {
                    _settings.LastDshUrl = result.Url;
                    try { SettingsStore.Save(_settings); } catch { }
                    ReloadConfig();
                }
                RefreshStatus();
                KickProbe();
                if (interactive)
                {
                    MessageBox.Show(this, result.Message + "\r\n\r\n当前 DSH 地址：" + (string.IsNullOrEmpty(_dshUrl) ? "未配置" : _dshUrl),
                        "同步 DSH 端口", MessageBoxButtons.OK, result.Ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                }
                if (result.Ok && _settings.SaberChatter) ShowSaberLine("DSH 连上了。", null, null);
            }
            return result;
        }

        private void SyncDshCore()
        {
            try
            {
                if (Http.ProbeDsh(_dshUrl, 800, null).Level != DshProbeLevel.None) return;
                var res = PerformDshSync(false, false);
                if (res.Ok)
                {
                    _settings.LastDshUrl = res.Url;
                    try { SettingsStore.Save(_settings); } catch { }
                    ReloadConfig();
                    Log.App("启动前同步 DSH → " + res.Url);
                }
                else if (res.Candidates.Count > 0)
                {
                    Log.App("启动前 DSH 未切换：" + res.Message.Replace("\r\n", " "));
                }
            }
            catch { }
        }

        private void OpenUrl(string url)
        {
            if (string.IsNullOrEmpty(url))
            {
                MessageBox.Show(this, "尚未配置地址。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "打开失败：" + ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OpenFolder(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return;
                if (!Directory.Exists(path)) Directory.CreateDirectory(path);
                Process.Start("explorer.exe", "\"" + path + "\"");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "打开目录失败：" + ex.Message, "提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OpenVoiceLog()
        {
            var p = Path.Combine(_settings.Paths.VoicePack, "logs");
            OpenFolder(p);
        }

        private void ShowCheckDialog()
        {
            using (var f = new CheckForm(delegate { return BuildChecks(); }, RunFix))
                f.ShowDialog(this);
        }

        private void RunFix(string fix)
        {
            switch (fix)
            {
                case "sync-dsh": SyncDshSync(true); break;
                case "clean-lock": CleanLockNow(); break;
                case "archive": ArchiveOldBats(); break;
                case "settings": ShowSettings(); break;
                case "open-log": OpenFolder(Log.Dir); break;
                case "components": ShowComponentsDialog(); break;
            }
        }

        private void ShowUpdateDialog()
        {
            using (var f = new UpdateDialog())
                f.ShowDialog(this);
        }

        private void ShowComponentsDialog()
        {
            using (var f = new FirstRunDialog(_settings))
                f.ShowDialog(this);
            RefreshBackdrop();
            _header.Invalidate(true);
        }

        private void ApplySettingsUi()
        {
            ReloadConfig();
            ApplyDefinitions();
            RefreshStatus();
            KickProbe();
            UpdateBondLabel();
            RefreshBackdrop();
            _header.Invalidate(true);
            if (_settings.SaberChatter) _chatterTimer.Start();
            else
            {
                _chatterTimer.Stop();
                HideBubbleNow();
            }
        }

        private void ShowSettings()
        {
            var summary = "端口（从配置读取，只读）：QQ " + _snowHttpPort + "/" + _snowWsPort +
                          " · 桥接 " + _consolePort + " · voxd " + _voxdPort + " · GPT-SoVITS " + _gsvPort;
            using (var f = new SettingsForm(_settings, summary))
            {
                if (f.ShowDialog(this) != DialogResult.OK)
                {
                    if (f.ComponentsChanged)
                    {
                        string warning;
                        var reloaded = SettingsStore.Load(out warning);
                        if (reloaded != null)
                        {
                            _settings = reloaded;
                            ApplySettingsUi();
                        }
                    }
                    return;
                }
                _settings = f.Result;
                try
                {
                    SettingsStore.Save(_settings);
                    Log.App("设置已保存");
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "保存设置失败：" + ex.Message, "设置", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                string warning2;
                var after = SettingsStore.Load(out warning2);
                if (after != null) _settings = after;
                ApplySettingsUi();
            }
        }

        private void ShowMenu()
        {
            var menu = new ContextMenuStrip { Font = Theme.F9, ShowImageMargin = false, BackColor = Color.White };
            menu.Items.Add(MenuItem("设置…", delegate { ShowSettings(); }));
            menu.Items.Add(MenuItem("首次使用 / 外部组件…", delegate { ShowComponentsDialog(); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuItem("检查更新…", delegate { ShowUpdateDialog(); }));
            menu.Items.Add(MenuItem("同步 DSH 端口", delegate { SyncDshClicked(); }));
            menu.Items.Add(MenuItem("重置窗口位置", delegate { ResetWindowPosition(); }));
            menu.Items.Add(MenuItem("打开应用目录", delegate { OpenFolder(SettingsStore.AppDir); }));
            menu.Items.Add(MenuItem("打开数据目录", delegate { OpenFolder(SettingsStore.Root); }));
            menu.Items.Add(MenuItem("打开日志目录", delegate { OpenFolder(Log.Dir); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(MenuItem("归档旧启动脚本…", delegate { ArchiveOldBats(); }));
            menu.Items.Add(MenuItem("关于 QQ养鱼一体化控制台", delegate { ShowAbout(); }));
            menu.Show(_btnMenu, new Point(0, _btnMenu.Height + 4));
        }

        private ToolStripMenuItem MenuItem(string text, EventHandler click)
        {
            var item = new ToolStripMenuItem(text);
            item.Padding = new Padding(6, 4, 6, 4);
            item.Click += click;
            return item;
        }

        private void ResetWindowPosition()
        {
            var area = Screen.PrimaryScreen.WorkingArea;
            StartPosition = FormStartPosition.Manual;
            WindowState = FormWindowState.Normal;
            int w = Math.Min(Width, area.Width - 40);
            int h = Math.Min(Height, area.Height - 40);
            Size = new Size(w, h);
            Location = new Point(area.Left + (area.Width - w) / 2, area.Top + (area.Height - h) / 2);
            ShowFromTray();
            Log.App("窗口位置已重置");
        }

        private void ShowAbout()
        {
            MessageBox.Show(this,
                "QQ养鱼一体化控制台 " + AppVersion + "\n\n" +
                "QQ 机器人 · 语音合成 · 桥接 一体化启动器\n\n" +
                "替代桌面上这 5 个脚本：\n" +
                "启动Saber语音 / 启动SnowLuma / 启动桥接 / 停止Saber / yu\n\n" +
                "特点：端口就绪检测、安全停止校验、桥接锁保护、\n" +
                "DSH 端口同步、自动重启、分服务日志、环境自检。\n\n" +
                "程序目录：" + SettingsStore.AppDir + "\n" +
                "数据目录：" + SettingsStore.Root + (SettingsStore.Portable ? "（便携模式）" : ""),
                "关于", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ArchiveOldBats()
        {
            try
            {
                var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                var names = new[] { "启动Saber语音.bat", "启动SnowLuma.bat", "启动桥接.bat", "停止Saber.bat", "yu.bat" };
                var found = names.Where(n => File.Exists(Path.Combine(desktop, n))).ToList();
                if (found.Count == 0)
                {
                    MessageBox.Show(this, "桌面上没有找到旧启动脚本。", "归档", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                var msg = "把以下脚本移动到应用目录的 archive 文件夹？\n\n" + string.Join("\n", found) +
                          "\n\n移动后桌面只剩 QQ养鱼一体化控制台快捷方式。";
                if (MessageBox.Show(this, msg, "归档旧启动脚本", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
                var dir = Path.Combine(SettingsStore.Root, "archive", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                Directory.CreateDirectory(dir);
                int moved = 0;
                foreach (var n in found)
                {
                    try
                    {
                        File.Move(Path.Combine(desktop, n), Path.Combine(dir, n));
                        moved++;
                    }
                    catch (Exception ex) { Log.App("归档失败 " + n + "：" + ex.Message); }
                }
                Log.App("已归档旧启动脚本 " + moved + " 个 → " + dir);
                MessageBox.Show(this, "已归档 " + moved + " 个脚本到：\n" + dir, "归档完成",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "归档失败：" + ex.Message, "归档", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // ───────────────────────────── 自检 ─────────────────────────────
        public List<CheckItem> BuildChecks()
        {
            var list = new List<CheckItem>();
            var node = ResolveNode();
            var nodeVer = VersionUtil.NodeVersion(node);
            if (!File.Exists(node))
                list.Add(CheckItem.Err("Node 运行时", "找不到 node.exe：" + node, "components", "获取"));
            else if (!VersionUtil.NodeAtLeast(nodeVer, 22, 13, 0))
                list.Add(CheckItem.Err("Node 版本", "当前 " + (nodeVer ?? "未知") + "，桥接要求 >= 22.13.0", "settings"));
            else
                list.Add(CheckItem.Ok("Node 运行时", nodeVer + " · " + node));

            var snow = _settings.Paths.SnowLuma;
            var snowMissing = new List<string>();
            if (string.IsNullOrEmpty(snow) || !Directory.Exists(snow)) snowMissing.Add("目录不存在");
            else
            {
                if (!File.Exists(Path.Combine(snow, "index.mjs"))) snowMissing.Add("index.mjs");
                if (!File.Exists(Path.Combine(snow, "node.exe"))) snowMissing.Add("node.exe");
                else
                {
                    var v = VersionUtil.NodeVersion(Path.Combine(snow, "node.exe"));
                    if (!VersionUtil.SnowLumaNodeOk(v)) snowMissing.Add("Node 版本 " + (v ?? "未知") + " 不满足 ^24.22.1/>=26.12.1");
                }
            }
            if (snowMissing.Count > 0)
                list.Add(CheckItem.Err("SnowLuma 组件", string.Join("；", snowMissing), "components", "获取"));
            else
                list.Add(CheckItem.Ok("SnowLuma 组件", "index.mjs、node.exe 就绪 · " + snow));

            var surf = _settings.Paths.SurfCore;
            var surfMissing = new List<string>();
            if (string.IsNullOrEmpty(surf) || !Directory.Exists(surf)) surfMissing.Add("目录不存在");
            else
            {
                if (!File.Exists(Path.Combine(surf, @"src\bridge.js"))) surfMissing.Add("src\\bridge.js");
                if (!File.Exists(Path.Combine(surf, "config.json"))) surfMissing.Add("config.json");
                if (!Directory.Exists(Path.Combine(surf, "node_modules"))) surfMissing.Add("node_modules（未 npm install）");
            }
            if (surfMissing.Count > 0)
                list.Add(CheckItem.Err("桥接组件", string.Join("；", surfMissing), "components", "获取"));
            else
                list.Add(CheckItem.Ok("桥接组件", "bridge.js、config.json、依赖就绪"));

            var vp = _settings.Paths.VoicePack;
            var voiceMissing = new List<string>();
            if (string.IsNullOrEmpty(vp) || !Directory.Exists(vp)) voiceMissing.Add("目录不存在");
            else
            {
                if (!Directory.Exists(Path.Combine(vp, "voxd"))) voiceMissing.Add("voxd 模块");
                if (!File.Exists(Path.Combine(vp, @".venv\Scripts\pythonw.exe"))) voiceMissing.Add(".venv");
                if (!File.Exists(Path.Combine(vp, @".venv-gsv\Scripts\pythonw.exe"))) voiceMissing.Add(".venv-gsv");
                if (!File.Exists(Path.Combine(vp, @"vendor\GPT-SoVITS\code\api_v2.py"))) voiceMissing.Add("api_v2.py");
                if (!File.Exists(Path.Combine(vp, @"logs\gsv\tts_infer.yaml"))) voiceMissing.Add("tts_infer.yaml");
                if (!File.Exists(Path.Combine(vp, "config.toml"))) voiceMissing.Add("config.toml");
            }
            if (voiceMissing.Count > 0)
                list.Add(CheckItem.Err("语音组件", "缺少：" + string.Join("；", voiceMissing), "components", "获取"));
            else
                list.Add(CheckItem.Ok("语音组件", "GPT-SoVITS、voxd、两个虚拟环境就绪"));

            var map = Proc.ListeningByPort();
            foreach (var def in _defs)
            {
                if (def.Id == "dsh") continue;
                var occupied = new List<string>();
                string ownerName = null;
                int ownerPid = 0;
                foreach (var port in def.Ports)
                {
                    Listener l;
                    if (map.TryGetValue(port, out l))
                    {
                        var name = Proc.Name(l.Pid);
                        occupied.Add(port + " → " + (name ?? "未知进程") + "（PID " + l.Pid + "）");
                        ownerName = name;
                        ownerPid = l.Pid;
                    }
                }
                if (occupied.Count == 0)
                {
                    list.Add(CheckItem.Ok(def.Title + " 端口", string.Join(" / ", def.Ports) + " 空闲"));
                }
                else if (ownerName == null)
                {
                    list.Add(CheckItem.Warn(def.Title + " 端口",
                        string.Join("；", occupied) + " · 无法读取进程名（可能权限不足），请以管理员身份重试",
                        null, null));
                }
                else if (IsExpectedName(def, ownerName))
                {
                    list.Add(CheckItem.Ok(def.Title + " 端口", string.Join("；", occupied) + " · 运行中"));
                }
                else
                {
                    list.Add(CheckItem.Err(def.Title + " 端口", string.Join("；", occupied) + " 被其他程序占用", null));
                }
            }

            try
            {
                var lockPath = Path.Combine(surf ?? "", @"state\bridge.lock");
                if (File.Exists(lockPath))
                {
                    int lpid;
                    int.TryParse(File.ReadAllText(lockPath).Trim(), out lpid);
                    bool alive = lpid > 0 && Proc.IsAlive(lpid);
                    bool portUp = map.ContainsKey(_consolePort);
                    Listener owner = null;
                    map.TryGetValue(_consolePort, out owner);
                    if (portUp && alive && owner != null && owner.Pid == lpid)
                        list.Add(CheckItem.Ok("桥接锁", "PID " + lpid + " 与端口 " + _consolePort + " 一致"));
                    else if (portUp && !alive)
                        list.Add(CheckItem.Warn("桥接锁",
                            "端口 " + _consolePort + " 在监听，但读不到锁里的 PID " + lpid + "（可能权限不足）；请勿手动删除锁",
                            null, null));
                    else if (portUp)
                        list.Add(CheckItem.Warn("桥接锁",
                            "锁 PID " + lpid + " 与端口占用者 PID " + (owner == null ? 0 : owner.Pid) + " 不一致，可能有双实例",
                            null, null));
                    else if (alive)
                        list.Add(CheckItem.Warn("桥接锁", "锁里 PID " + lpid + " 仍存活，但端口空闲；启动时桥接会自行判定", null, null));
                    else
                        list.Add(CheckItem.Warn("桥接锁", "残留锁文件（PID " + lpid + " 已退出），可安全清理", "clean-lock", "清理"));
                }
                else if (map.ContainsKey(_consolePort))
                    list.Add(CheckItem.Warn("桥接锁", "端口在监听但缺少 bridge.lock（可能由旧脚本启动）", null, null));
                else
                    list.Add(CheckItem.Ok("桥接锁", "无残留锁"));
            }
            catch (Exception ex)
            {
                list.Add(CheckItem.Warn("桥接锁", "检查失败：" + ex.Message, null, null));
            }

            bool dshNow = Http.LooksLikeDsh(_dshUrl, 2000);
            if (dshNow)
                list.Add(CheckItem.Ok("DSH 连接", _dshUrl));
            else if (string.IsNullOrEmpty(_dshUrl))
                list.Add(CheckItem.Err("DSH 连接", "config.json 里没有 dsh.baseUrl", "sync-dsh", "同步 DSH"));
            else
                list.Add(CheckItem.Warn("DSH 连接", _dshUrl + " 不可达；DSH 可能换了端口，点“同步 DSH”自动发现", "sync-dsh", "同步 DSH"));

            try
            {
                var drives = new List<string>();
                foreach (var p in new[] { snow, surf, vp })
                {
                    if (string.IsNullOrEmpty(p)) continue;
                    var root = Path.GetPathRoot(p);
                    if (!string.IsNullOrEmpty(root) && !drives.Contains(root)) drives.Add(root);
                }
                foreach (var d in drives)
                {
                    var di = new DriveInfo(d);
                    var freeGb = di.AvailableFreeSpace / 1024.0 / 1024.0 / 1024.0;
                    if (freeGb < 2)
                        list.Add(CheckItem.Warn("磁盘空间", d + " 仅剩 " + freeGb.ToString("0.0") + " GB", null, null));
                    else
                        list.Add(CheckItem.Ok("磁盘空间", d + " 剩余 " + freeGb.ToString("0.0") + " GB"));
                }
            }
            catch (Exception ex)
            {
                list.Add(CheckItem.Warn("磁盘空间", "检查失败：" + ex.Message, null, null));
            }

            try
            {
                var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                var names = new[] { "启动Saber语音.bat", "启动SnowLuma.bat", "启动桥接.bat", "停止Saber.bat", "yu.bat" };
                var found = names.Count(n => File.Exists(Path.Combine(desktop, n)));
                if (found > 0)
                    list.Add(CheckItem.Info("旧启动脚本", "桌面还有 " + found + " 个旧 .bat，可归档以免误点", "archive", "归档"));
                else
                    list.Add(CheckItem.Ok("旧启动脚本", "桌面已无旧脚本"));
            }
            catch { }

            try
            {
                string writeError;
                if (SettingsStore.TestWritable(out writeError))
                    list.Add(CheckItem.Ok("数据目录", "可读写 · " + SettingsStore.Root + (SettingsStore.Portable ? "（便携模式）" : "")));
                else
                    list.Add(CheckItem.Err("数据目录", writeError, null, null));
            }
            catch (Exception ex)
            {
                list.Add(CheckItem.Err("数据目录", "不可写：" + ex.Message, null, null));
            }

            return list;
        }

        // ───────────────────────────── 托盘 / 退出 ─────────────────────────────
        private void BuildTray()
        {
            try
            {
                _tray = new NotifyIcon
                {
                    Icon = Icon ?? SystemIcons.Application,
                    Text = "QQ养鱼一体化控制台",
                    Visible = true
                };
                var menu = new ContextMenuStrip { Font = Theme.F9, ShowImageMargin = false };
                menu.Items.Add(MenuItem("显示控制台", delegate { ShowFromTray(); }));
                menu.Items.Add(MenuItem("一键启动", async delegate { ShowFromTray(); await StartAllAsync(false); }));
                menu.Items.Add(MenuItem("全部停止", delegate { ShowFromTray(); StopAllClicked(); }));
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(MenuItem("退出", delegate { _exiting = true; RequestExit(); }));
                _tray.ContextMenuStrip = menu;
                _tray.DoubleClick += delegate { ShowFromTray(); };
            }
            catch (Exception ex)
            {
                _tray = null;
                Log.App("托盘初始化失败：" + ex.Message);
                _settings.CloseToTray = false;
            }
        }

        private void ShowFromTray()
        {
            if (IsDisposed) return;
            try
            {
                if (!Visible) Show();
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                ShowInTaskbar = true;
                Activate();
                BringToFront();
                Native.SetForegroundWindow(Handle);
            }
            catch { }
        }

        private void RequestExit()
        {
            if (_busy)
            {
                if (_cts != null) _cts.Cancel();
                for (int i = 0; i < 30 && _busy; i++)
                {
                    Application.DoEvents();
                    Thread.Sleep(100);
                }
            }
            var running = _defs.Where(d => d.Id != "dsh" && IsServiceUp(d.Id)).Select(d => d.Title).ToList();
            if (running.Count > 0)
            {
                int c = ChoiceDialog.Show(this, "退出 QQ养鱼一体化控制台",
                    "以下服务仍在运行：\n" + string.Join("、", running) +
                    "\n\n退出后要保留它们吗？保留运行可以下次秒开；停止并退出会先安全关闭这些服务。",
                    new[] { "取消", "保留运行", "停止并退出" }, 0);
                if (c < 0 || c == 0) return;
                if (c == 2)
                {
                    Cursor = Cursors.WaitCursor;
                    StopAllCore(true);
                    Cursor = Cursors.Default;
                }
            }
            _allowClose = true;
            Close();
        }

        private bool _disposed;

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_allowClose)
            {
                try
                {
                    if (_tick != null) _tick.Stop();
                    if (_logTick != null) _logTick.Stop();
                    if (_cts != null) _cts.Cancel();
                    if (_tray != null) { _tray.Visible = false; _tray.Dispose(); _tray = null; }
                    _settings.LastDshUrl = _dshUrl;
                    try { SettingsStore.Save(_settings); } catch { }
                }
                catch { }
                base.OnFormClosing(e);
                return;
            }

            e.Cancel = true;
            if (_settings.CloseToTray && !_exiting && e.CloseReason == CloseReason.UserClosing)
            {
                Hide();
                if (!_trayHintShown && _tray != null)
                {
                    _tray.ShowBalloonTip(2500, "QQ养鱼一体化控制台", "已最小化到托盘，双击图标可重新打开。", ToolTipIcon.Info);
                    _trayHintShown = true;
                }
                return;
            }
            _exiting = true;
            RequestExit();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _disposed = true;
            try { if (_activateEvent != null) { _activateEvent.Close(); _activateEvent = null; } } catch { }
            base.OnFormClosed(e);
        }

        internal List<CheckItem> ChecksForTest()
        {
            return BuildChecks();
        }

        internal void FixForTest(string fix)
        {
            RunFix(fix);
        }

        internal string DumpLayoutForTest()
        {
            var sb = new StringBuilder();
            DumpControl(this, sb, 0);
            return sb.ToString();
        }

        private static void DumpControl(Control c, StringBuilder sb, int depth)
        {
            if (depth > 6) return;
            sb.AppendLine(new string(' ', depth * 2) + c.GetType().Name + " " + c.Bounds +
                (c.Visible ? "" : " (hidden)") + (string.IsNullOrEmpty(c.Text) ? "" : "  \"" + c.Text + "\""));
            foreach (Control child in c.Controls) DumpControl(child, sb, depth + 1);
        }

        internal string ServiceStatusForTest()
        {
            var sb = new StringBuilder();
            var map = Proc.ListeningByPort();
            foreach (var def in _defs)
            {
                int pid = FindPid(def, map);
                string state = def.Id == "dsh"
                    ? (_dshAlive ? "运行中" : "未运行")
                    : (pid > 0 ? "运行中 PID " + pid : "未运行");
                sb.AppendLine("  " + def.Title + " -> " + state + "  ports=" + string.Join(",", def.Ports));
            }
            return sb.ToString();
        }

        internal string DiscoverDshForTest()
        {
            var url = DiscoverDshUrl();
            return url == null ? "未发现" : url;
        }

        internal bool SyncDshForTest(out string url)
        {
            var res = PerformDshSync(false, true);
            url = res.Url;
            return res.Ok;
        }

        public void PrepareForShot()
        {
            ReloadConfig();
            ApplyDefinitions();
            RefreshStatus();
            _dshAlive = Http.LooksLikeDsh(_dshUrl, 2200);
            if (IsServiceUp("snow")) _snowLogin = ProbeSnowLogin(_snowHttpUrl, _snowToken);
            RefreshStatus();
            ReloadLog(true);
            try { Log.AppendRaw(Path.Combine(Log.Dir, "layout.txt"), DumpLayoutForTest()); } catch { }
        }

        private static Icon LoadAppIcon()
        {
            try
            {
                var icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (icon != null) return icon;
            }
            catch { }
            return SystemIcons.Application;
        }
    }
}
