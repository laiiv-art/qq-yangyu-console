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

}
