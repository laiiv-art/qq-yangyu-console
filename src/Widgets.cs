using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Saber
{
    internal class SaberAccessibleObject : Control.ControlAccessibleObject
    {
        private readonly Control _owner;
        private readonly AccessibleRole _role;
        public SaberAccessibleObject(Control owner, AccessibleRole role) : base(owner)
        {
            _owner = owner;
            _role = role;
        }
        public override AccessibleRole Role { get { return _role; } }
        public override AccessibleStates State
        {
            get
            {
                var state = base.State;
                if (_owner.Enabled && _owner.CanSelect) state |= AccessibleStates.Focusable | AccessibleStates.Selectable;
                return state;
            }
        }
    }

    internal class CardPanel : Panel
    {
        public int Radius = 12;
        public Color FillColor = Theme.Card;
        public Color BorderColor = Theme.Border;

        public CardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop.Clear(g, this);
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            if (r.Width <= 0 || r.Height <= 0) return;
            using (var path = Theme.RoundRect(r, Radius * Theme.DpiFactor(this)))
            {
                using (var brush = new SolidBrush(FillColor)) g.FillPath(brush, path);
                using (var pen = new Pen(BorderColor, 1f)) g.DrawPath(pen, path);
            }
        }
    }

    internal class ModernButton : Button
    {
        public Color FillColor = Theme.Primary;
        public Color HoverColor = Theme.PrimaryDark;
        public Color PressColor = Theme.PrimaryDeep;
        public Color TextColor = Color.White;
        public Color BorderColor = Color.Transparent;
        public bool Outline = false;
        public int Radius = 8;

        private bool _hover;
        private bool _press;

        public ModernButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            FlatAppearance.MouseDownBackColor = Color.Transparent;
            FlatAppearance.MouseOverBackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Font = Theme.F9;
            UseVisualStyleBackColor = false;
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new SaberAccessibleObject(this, AccessibleRole.PushButton);
        }

        public void MakeOutline(Color border, Color text)
        {
            Outline = true;
            FillColor = Color.White;
            HoverColor = Color.FromArgb(248, 250, 252);
            PressColor = Color.FromArgb(241, 245, 249);
            BorderColor = border;
            TextColor = text;
        }

        public void MakeDangerOutline()
        {
            MakeOutline(Color.FromArgb(252, 165, 165), Color.FromArgb(220, 38, 38));
            HoverColor = Color.FromArgb(254, 242, 242);
            PressColor = Color.FromArgb(254, 226, 226);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _press = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            _press = true;
            Invalidate();
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _press = false;
            Invalidate();
            base.OnMouseUp(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop.Clear(g, this);
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            if (r.Width <= 1 || r.Height <= 1) return;
            using (var path = Theme.RoundRect(r, Radius * Theme.DpiFactor(this)))
            {
                Color fill;
                if (!Enabled)
                {
                    fill = Color.FromArgb(233, 238, 245);
                }
                else if (Outline)
                {
                    fill = _press ? PressColor : (_hover ? HoverColor : FillColor);
                }
                else
                {
                    fill = _press ? PressColor : (_hover ? HoverColor : FillColor);
                }
                using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
                if (Outline)
                {
                    using (var pen = new Pen(Enabled ? BorderColor : Color.FromArgb(226, 232, 240), 1f))
                        g.DrawPath(pen, path);
                }
                if (Focused && ShowFocusCues && Enabled)
                {
                    var inner = new RectangleF(r.X + 2f, r.Y + 2f, r.Width - 4f, r.Height - 4f);
                    using (var innerPath = Theme.RoundRect(inner, Math.Max(2, Radius - 2)))
                    using (var pen = new Pen(Color.FromArgb(90, Outline ? TextColor : Color.White), 1f))
                        g.DrawPath(pen, innerPath);
                }
            }
            var color = Enabled ? TextColor : Color.FromArgb(148, 163, 184);
            TextRenderer.DrawText(g, Text, Font,
                new Rectangle(2, 0, Width - 4, Height), color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }
    }

    internal class StatusDot : Control
    {
        private Color _color = Theme.Slate;

        public Color DotColor
        {
            get { return _color; }
            set { _color = value; Invalidate(); }
        }

        public StatusDot()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Size = new Size(10, 10);
            TabStop = false;
            AccessibleRole = AccessibleRole.Indicator;
            AccessibleName = "状态指示灯";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop.Clear(g, this);
            using (var glow = new SolidBrush(Color.FromArgb(48, _color)))
                g.FillEllipse(glow, 0, 0, Width - 1, Height - 1);
            using (var b = new SolidBrush(_color))
                g.FillEllipse(b, 2, 2, Width - 5, Height - 5);
        }
    }

    internal class Pill : Control
    {
        private Color _dot = Theme.Slate;
        private bool _hover;

        public Color DotColor
        {
            get { return _dot; }
            set { _dot = value; Invalidate(); }
        }

        public Pill()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Font = Theme.F85;
            Size = new Size(148, 30);
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.Link;
            AccessibleName = "打开 DeepSeek Harness";
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new SaberAccessibleObject(this, AccessibleRole.Link);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            AccessibleName = (Text ?? "") + "（按回车打开）";
            Invalidate();
            base.OnTextChanged(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (Enabled) Focus();
            base.OnMouseDown(e);
        }

        protected override void OnEnter(EventArgs e)
        {
            Invalidate();
            base.OnEnter(e);
        }

        protected override void OnLeave(EventArgs e)
        {
            Invalidate();
            base.OnLeave(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                OnClick(EventArgs.Empty);
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop.Clear(g, this);
            var r = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            using (var path = Theme.RoundRect(r, Height / 2f))
            {
                using (var b = new SolidBrush(_hover ? Color.FromArgb(233, 240, 250) : Color.FromArgb(241, 245, 249)))
                    g.FillPath(b, path);
                using (var pen = new Pen(Color.FromArgb(233, 221, 196), 1f)) g.DrawPath(pen, path);
            }
            float sc = Theme.DpiFactor(this);
            using (var glow = new SolidBrush(Color.FromArgb(60, _dot)))
                g.FillEllipse(glow, 11 * sc, Height / 2 - 5 * sc, 10 * sc, 10 * sc);
            using (var b = new SolidBrush(_dot))
                g.FillEllipse(b, 13 * sc, Height / 2 - 3 * sc, 6 * sc, 6 * sc);
            TextRenderer.DrawText(g, Text, Font,
                new Rectangle((int)Math.Round(26 * sc), 0, Width - (int)Math.Round(32 * sc), Height), Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            if (Focused && ShowFocusCues)
            {
                var fr = new RectangleF(2f, 2f, Width - 5f, Height - 5f);
                using (var fp = Theme.RoundRect(fr, Math.Max(2f, Height / 2f - 2f)))
                using (var pen = new Pen(Theme.PrimaryDark, 1.5f))
                    g.DrawPath(pen, fp);
            }
        }
    }

    internal class ServiceCard : CardPanel
    {
        public readonly string Id;
        public event EventHandler ActionClick;
        public event EventHandler CardClick;

        private readonly Label _title;
        private readonly Label _status;
        private readonly Label _subtitle;
        private readonly Label _detail;
        private readonly StatusDot _dot;
        private readonly ModernButton _action;
        private Color _tone = Theme.Slate;

        public ServiceCard(string id, string title, string subtitle)
        {
            Id = id;
            Margin = new Padding(0);
            MinimumSize = new Size(280, 96);
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.Grouping;
            AccessibleName = title;
            AccessibleDescription = subtitle + "；按回车在下方查看该服务日志";

            _title = new Label
            {
                Text = title,
                Font = Theme.F105B,
                ForeColor = Theme.Text,
                BackColor = Color.White,
                AutoSize = false,
                UseMnemonic = false,
                Cursor = Cursors.Hand
            };
            _status = new Label
            {
                Text = "检测中",
                Font = Theme.F9B,
                ForeColor = Theme.Slate,
                BackColor = Color.White,
                TextAlign = ContentAlignment.MiddleRight,
                AutoSize = false,
                UseMnemonic = false,
                Cursor = Cursors.Hand
            };
            _subtitle = new Label
            {
                Text = subtitle,
                Font = Theme.F85,
                ForeColor = Theme.Muted,
                BackColor = Color.White,
                AutoSize = false,
                UseMnemonic = false,
                Cursor = Cursors.Hand
            };
            _detail = new Label
            {
                Text = "",
                Font = Theme.F85,
                ForeColor = Theme.Muted,
                BackColor = Color.White,
                AutoSize = false,
                UseMnemonic = false,
                Cursor = Cursors.Hand
            };
            _dot = new StatusDot { DotColor = Theme.Slate };
            _action = new ModernButton { Text = "启动", Size = new Size(70, 28), Font = Theme.F85 };
            _action.MakeOutline(Theme.Border, Theme.Primary);
            _action.Click += delegate
            {
                if (ActionClick != null) ActionClick(this, EventArgs.Empty);
            };

            Controls.Add(_title);
            Controls.Add(_status);
            Controls.Add(_subtitle);
            Controls.Add(_detail);
            Controls.Add(_dot);
            Controls.Add(_action);

            foreach (Control c in new Control[] { _title, _status, _subtitle, _detail })
            {
                c.Click += delegate
                {
                    if (CardClick != null) CardClick(this, EventArgs.Empty);
                };
            }
            Click += delegate
            {
                if (CardClick != null) CardClick(this, EventArgs.Empty);
            };
            MouseEnter += delegate { BorderColor = Color.FromArgb(203, 213, 225); Invalidate(); };
            MouseLeave += delegate { BorderColor = Theme.Border; Invalidate(); };
            MouseDown += delegate { if (Enabled) Focus(); };
        }

        public void SetSubtitle(string text)
        {
            _subtitle.Text = text;
            AccessibleDescription = (text ?? "") + "；按回车在下方查看该服务日志";
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new SaberAccessibleObject(this, AccessibleRole.Grouping);
        }

        protected override void OnEnter(EventArgs e) { Invalidate(); base.OnEnter(e); }
        protected override void OnLeave(EventArgs e) { Invalidate(); base.OnLeave(e); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                if (CardClick != null) CardClick(this, EventArgs.Empty);
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        public void SetState(string status, string detail, Color tone, bool pending, bool running)
        {
            _tone = tone;
            _status.Text = status;
            _status.ForeColor = tone;
            _dot.DotColor = tone;
            _detail.Text = detail;
            AccessibleDescription = _subtitle.Text + "；状态：" + status + "；" + detail;
            _action.Text = pending ? "启动中…" : (running ? "停止" : "启动");
            if (running) _action.MakeDangerOutline();
            else _action.MakeOutline(Theme.Border, Theme.Primary);
            _action.Enabled = !pending;
            Invalidate();
        }

        public void SetCustomAction(string text, bool enabled, bool danger)
        {
            _action.Text = text;
            if (danger) _action.MakeDangerOutline();
            else _action.MakeOutline(Theme.Border, Theme.Primary);
            _action.Enabled = enabled;
        }

        public void SetBusy(bool busy)
        {
            _action.Enabled = !busy;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_title == null) return;
            int w = Width;
            _title.SetBounds(Theme.S(this, 22), Theme.S(this, 13), Math.Max(Theme.S(this, 80), w - Theme.S(this, 160)), Theme.S(this, 22));
            _status.SetBounds(Math.Max(Theme.S(this, 120), w - Theme.S(this, 118)), Theme.S(this, 15), Theme.S(this, 98), Theme.S(this, 18));
            _dot.SetBounds(Math.Max(Theme.S(this, 100), w - Theme.S(this, 131)), Theme.S(this, 20), Theme.S(this, 10), Theme.S(this, 10));
            _subtitle.SetBounds(Theme.S(this, 22), Theme.S(this, 38), Math.Max(Theme.S(this, 60), w - Theme.S(this, 40)), Theme.S(this, 18));
            _detail.SetBounds(Theme.S(this, 22), Theme.S(this, 59), Math.Max(Theme.S(this, 60), w - Theme.S(this, 112)), Theme.S(this, 18));
            _action.SetBounds(Math.Max(Theme.S(this, 80), w - Theme.S(this, 86)), Height - Theme.S(this, 40), Theme.S(this, 70), Theme.S(this, 28));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float sc = Theme.DpiFactor(this);
            var bar = new RectangleF(10 * sc, 18 * sc, 3 * sc, 30 * sc);
            using (var path = Theme.RoundRect(bar, 1.5f * sc))
            using (var b = new SolidBrush(_tone))
                g.FillPath(b, path);
            if (Focused && ShowFocusCues)
            {
                var fr = new RectangleF(1.5f, 1.5f, Width - 3f, Height - 3f);
                using (var fp = Theme.RoundRect(fr, Math.Max(2f, Radius * sc - 1f)))
                using (var pen = new Pen(Theme.Primary, 2f))
                    g.DrawPath(pen, fp);
            }
        }
    }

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

    // ───────────────────────────── Saber 头像 ─────────────────────────────
    internal class SaberMascot : Control
    {
        private bool _hover;
        private bool _press;

        public event EventHandler Poked;

        public SaberMascot()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Size = new Size(72, 72);
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = "摸摸 Saber 的头（羁绊）";
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new SaberAccessibleObject(this, AccessibleRole.PushButton);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                if (Poked != null) Poked(this, EventArgs.Empty);
                e.Handled = true;
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _press = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            _press = true;
            Invalidate();
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            bool was = _press;
            _press = false;
            Invalidate();
            base.OnMouseUp(e);
            if (was && e.Button == MouseButtons.Left && Poked != null) Poked(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop.Clear(g, this);

            var r = new RectangleF(3f, 3f, Width - 6f, Height - 6f);
            using (var shadow = new SolidBrush(Color.FromArgb(30, 0, 0, 0)))
                g.FillEllipse(shadow, r.X + 1.5f, r.Y + 2.5f, r.Width, r.Height);

            var face = Backdrop.Face;
            if (face != null)
            {
                using (var clip = new GraphicsPath())
                {
                    clip.AddEllipse(r);
                    var old = g.Clip;
                    g.SetClip(clip, CombineMode.Intersect);
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(face, Rectangle.Round(r));
                    g.Clip = old;
                }
            }
            else
            {
                using (var b = new LinearGradientBrush(r, Theme.Primary, Theme.PrimaryDeep, 90f))
                    g.FillEllipse(b, r);
                TextRenderer.DrawText(g, "S", Theme.F22B, Rectangle.Round(r), Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            Color ring = _press ? Color.FromArgb(196, 142, 44) : (_hover ? Color.FromArgb(243, 196, 92) : Color.FromArgb(224, 178, 66));
            using (var pen = new Pen(ring, 2.4f)) g.DrawEllipse(pen, r);
            using (var pen = new Pen(Color.FromArgb(150, 255, 255, 255), 1.2f))
                g.DrawEllipse(pen, r.X + 2.4f, r.Y + 2.4f, r.Width - 4.8f, r.Height - 4.8f);
        }
    }

    // ───────────────────────────── 对话气泡 ─────────────────────────────
    internal class SpeechBubble : Control
    {
        private const int FixedWidth = 366;
        private const int PadX = 16;
        private string _body = "";
        private string _action;
        private Rectangle _actionRect;
        private bool _actionHover;

        public event EventHandler ActionClick;
        public event EventHandler Dismiss;

        public SpeechBubble()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Visible = false;
        }

        public string Body { get { return _body; } }

        public void ShowText(string body, string action)
        {
            _body = body ?? "";
            _action = string.IsNullOrEmpty(action) ? null : action;
            int textH = TextRenderer.MeasureText(_body, Theme.F9,
                new Size(FixedWidth - PadX * 2, 0), TextFormatFlags.WordBreak).Height;
            int h = 14 + 12 + textH + (_action == null ? 0 : 28) + 12;
            Size = new Size(FixedWidth, h);
            Visible = true;
            BringToFront();
            Invalidate();
        }

        public void HideBubble()
        {
            Visible = false;
            _actionHover = false;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool over = _action != null && _actionRect.Contains(e.Location);
            if (over != _actionHover)
            {
                _actionHover = over;
                Cursor = over ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_actionHover)
            {
                _actionHover = false;
                Cursor = Cursors.Default;
                Invalidate();
            }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (_action != null && _actionRect.Contains(e.Location))
                {
                    if (ActionClick != null) ActionClick(this, EventArgs.Empty);
                }
                else if (Dismiss != null) Dismiss(this, EventArgs.Empty);
            }
            base.OnMouseDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Backdrop.Clear(g, this);

            var body = new RectangleF(0.5f, 13f, Width - 1f, Height - 14f);
            // 尾巴指向左上方的头像
            var tail = new PointF[]
            {
                new PointF(26f, 14f), new PointF(40f, 14f), new PointF(33f, 3f)
            };

            using (var shadow = new SolidBrush(Color.FromArgb(34, 0, 0, 0)))
            {
                using (var sp = Theme.RoundRect(new RectangleF(body.X + 1, body.Y + 2, body.Width, body.Height), 10))
                    g.FillPath(shadow, sp);
                g.FillPolygon(shadow, new PointF[] { new PointF(27, 15), new PointF(41, 15), new PointF(34, 5) });
            }

            using (var path = Theme.RoundRect(body, 10))
            using (var fill = new SolidBrush(Color.FromArgb(255, 253, 246)))
            using (var pen = new Pen(Color.FromArgb(233, 221, 196), 1f))
            {
                g.FillPath(fill, path);
                g.FillPolygon(fill, tail);
                g.DrawPath(pen, path);
                g.DrawLine(pen, 27f, 13.5f, 33f, 3.5f);
                g.DrawLine(pen, 33f, 3.5f, 40f, 13.5f);
            }

            int textTop = 13 + 12;
            var textRect = new Rectangle(PadX, textTop, Width - PadX * 2, Height - textTop - 10);
            TextRenderer.DrawText(g, _body, Theme.F9, textRect, Theme.Text,
                TextFormatFlags.WordBreak | TextFormatFlags.Left | TextFormatFlags.Top);

            if (_action != null)
            {
                var sz = TextRenderer.MeasureText(_action, Theme.F85);
                int ay = Height - 30;
                _actionRect = new Rectangle(PadX - 2, ay - 3, sz.Width + 8, sz.Height + 6);
                TextRenderer.DrawText(g, _action, Theme.F85, new Point(PadX, ay),
                    _actionHover ? Theme.PrimaryDark : Theme.Primary,
                    TextFormatFlags.Left | TextFormatFlags.Top);
                using (var pen = new Pen(_actionHover ? Theme.PrimaryDark : Theme.Primary, 1f))
                    g.DrawLine(pen, PadX, ay + sz.Height, PadX + sz.Width, ay + sz.Height);
            }
            else
            {
                _actionRect = Rectangle.Empty;
            }
        }
    }
}
