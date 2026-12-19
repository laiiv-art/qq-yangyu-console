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
    internal class ChoiceDialog : Form
    {
        public int Result = -1;

        public static int Show(IWin32Window owner, string title, string message, string[] buttons, int defaultIndex)
        {
            using (var d = new ChoiceDialog(title, message, buttons, defaultIndex))
            {
                d.ShowDialog(owner);
                return d.Result;
            }
        }

        public ChoiceDialog(string title, string message, string[] buttons, int defaultIndex)
        {
            Theme.SetupForm(this);
            Text = title;
            Font = Theme.F9;
            BackColor = Color.White;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ShowIcon = false;
            KeyPreview = true;
            DoubleBuffered = true;

            var heading = new Label
            {
                Text = title,
                Font = new Font("Microsoft YaHei UI", 13.0f, FontStyle.Bold),
                ForeColor = Theme.Text,
                AutoSize = false,
                BackColor = Color.White
            };
            heading.SetBounds(24, 20, 440, 28);

            var body = new Label
            {
                Text = message,
                Font = Theme.F9,
                ForeColor = Theme.Muted,
                AutoSize = false,
                BackColor = Color.White
            };
            int textHeight = TextRenderer.MeasureText(message, Theme.F9,
                new Size(436, 2000), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height;
            body.SetBounds(24, 54, 436, textHeight + 8);

            int count = buttons == null ? 0 : buttons.Length;
            int width = 500;
            int height = 54 + textHeight + 8 + 28 + 40 + 20;
            ClientSize = new Size(width, height);
            int bx = width - 24;
            for (int i = count - 1; i >= 0; i--)
            {
                int bw = 104;
                var b = new ModernButton
                {
                    Text = buttons[i],
                    Size = new Size(bw, 32),
                    Font = Theme.F9
                };
                if (i == defaultIndex)
                {
                    b.FillColor = Theme.Primary;
                    b.HoverColor = Theme.PrimaryDark;
                    b.PressColor = Theme.PrimaryDeep;
                    b.TextColor = Color.White;
                }
                else
                {
                    b.MakeOutline(Theme.Border, Color.FromArgb(51, 65, 85));
                }
                int index = i;
                b.Click += delegate
                {
                    Result = index;
                    Close();
                };
                bx -= bw;
                b.SetBounds(bx, height - 24 - 32, bw, 32);
                Controls.Add(b);
                bx -= 10;
            }

            Controls.Add(heading);
            Controls.Add(body);
            if (defaultIndex >= 0 && defaultIndex < count)
            {
                // AcceptButton 只影响回车；按钮位置在底部右侧，不额外处理。
            }
            Theme.ApplyTestScale(this);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                Result = -1;
                Close();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
