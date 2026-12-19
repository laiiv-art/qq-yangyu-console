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
            else if (info.Source.StartsWith("自定义清单")) src = info.Source;
            _catDetail.Text = !string.IsNullOrEmpty(info.Error) ? "错误：" + info.Error : ("来源：" + src);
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

}
