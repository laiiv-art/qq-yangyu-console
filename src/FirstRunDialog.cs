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

    internal class FirstRunDialog : Form, IShotReady
    {
        private readonly AppSettings _settings;
        private readonly List<ComponentDef> _rowsDefs = new List<ComponentDef>();
        private readonly List<ComponentRow> _rows = new List<ComponentRow>();
        private readonly Dictionary<string, ComponentRow> _rowById = new Dictionary<string, ComponentRow>();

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

        private string _catalogError;

        public bool SettingsChanged { get { return _settingsChanged; } }

        public FirstRunDialog(AppSettings settings)
        {
            _settings = settings ?? new AppSettings();
            var catalog = Setup.LoadCatalogInfo();
            _rowsDefs = catalog.Components;
            _catalogError = catalog.Error;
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
            FormClosing += OnClosing;
            Theme.ApplyTestScale(this);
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
            ComponentBatchRunner.Run(items, _settings, token,
                delegate (string msg)
                {
                    Ui(delegate { if (!IsDisposed) _progressLabel.Text = msg; });
                },
                delegate (ComponentDef defLocal, long got, long tot, double overall)
                {
                    int pct = tot > 0 ? (int)(got * 100 / tot) : 0;
                    string text = "正在下载 " + defLocal.Name + "… " + pct + "%";
                    Ui(delegate
                    {
                        if (IsDisposed) return;
                        _bar.SetValue(overall);
                        _progressLabel.Text = text;
                    });
                },
                delegate (ComponentDef defLocal, InstallOutcome outcome)
                {
                    UiSync(delegate { ApplyRowOutcome(defLocal, outcome); });
                },
                AskOpenInstaller);
            Ui(delegate { FinishBatch(); });
        }

        private void ApplyRowOutcome(ComponentDef def, InstallOutcome outcome)
        {
            ComponentRow row;
            if (_rowById.TryGetValue(def.Id, out row))
            {
                if (outcome.Success)
                {
                    bool changed = Setup.ApplyInstalledPath(def, outcome.Dir, _settings);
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
                row.State = Setup.Inspect(def, _settings);
                row.RefreshState(row.State);
            }
            _lastFailCount = _batchFailed;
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
            if (_closeRequested)
            {
                _closeRequested = false;
                Close();
            }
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
                OpenUrl(AppInfo.FirstUseGuideUrl);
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

}
