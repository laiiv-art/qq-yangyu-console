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
