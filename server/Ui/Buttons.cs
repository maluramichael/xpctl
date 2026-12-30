using System;
using System.Drawing;
using System.Windows.Forms;

namespace XpServer.Ui
{
    /// <summary>Flat square button, a real BUTTON: Tab, Space, Enter and `xpctl press` work. Optional on/off state.</summary>
    public class Chip : Button
    {
        public bool Toggle, Ghost, Danger;     // Ghost: in the title bar, Danger: red while on
        public string OnText;                  // label while on, null = the same
        public Font Face;                      // own font (large button), otherwise the standard one
        bool _on, _hover, _down;
        public bool On { get { return _on; } set { if (_on != value) { _on = value; Invalidate(); } } }

        public Chip(string text, bool toggle)
        {
            Text = text;
            Toggle = toggle;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque, true);
            UseMnemonic = false;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = _down = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _down = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); _down = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Color acc = Danger ? Theme.Red : Theme.Accent, back = Ghost ? Theme.Panel2 : Theme.Button;
            if (_on) back = Theme.Mix(Theme.Bg, acc, 0.25f);
            if (_hover) back = Theme.Mix(back, Color.White, 0.08f);
            if (_down) back = Theme.Mix(back, Color.Black, 0.25f);
            g.Clear(back);
            if (!Ghost || Focused)
                using (var pen = new Pen(_on || Focused ? acc : Theme.Edge)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            if (Focused && _on)
                using (var pen = new Pen(Theme.Text)) g.DrawRectangle(pen, 2, 2, Width - 5, Height - 5);
            TextRenderer.DrawText(g, _on && OnText != null ? OnText : Text, Face ?? (Ghost ? Theme.Title : Theme.Ui), ClientRectangle,
                !Enabled ? Theme.Faint : Ghost && !_hover ? Theme.Dim : Theme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }
    }

    /// <summary>Flat tab in the title bar, a real radio button: the arrow keys change the tab.</summary>
    public class FlatTab : RadioButton
    {
        public FlatTab(string text)
        {
            Text = text;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque, true);
            UseMnemonic = false;
        }

        /// <summary>Wide enough for the bold text, so that nothing moves when the tab changes.</summary>
        public int Wide { get { return TextRenderer.MeasureText(Text, Theme.UiBold, Size.Empty, TextFormatFlags.NoPadding).Width + 25; } }

        protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            bool hover = ClientRectangle.Contains(PointToClient(MousePosition));
            g.Clear(Checked ? Theme.Bg : hover ? Theme.Button : Theme.Panel2);
            using (var pen = new Pen(Theme.Border))
            {
                g.DrawLine(pen, 0, 0, 0, Height);
                g.DrawLine(pen, Width - 1, 0, Width - 1, Height);
            }
            if (Checked)
                using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, 0, 0, Width, 2);
            if (Focused && ShowFocusCues)
                using (var pen = new Pen(Theme.Edge)) g.DrawRectangle(pen, 3, 4, Width - 7, Height - 8);
            TextRenderer.DrawText(g, Text, Checked ? Theme.UiBold : Theme.Ui, ClientRectangle, Checked ? Color.White : Theme.Dim,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
    }

    /// <summary>What <see cref="Check"/> and <see cref="Option"/> draw alike: the field at the left, the text, the focus.</summary>
    static class Tickable
    {
        const int Box = 13, Gap = 6;
        public const ControlStyles Styles = ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque;
        public static int Wide(string text) { return Box + Gap + TextRenderer.MeasureText(text, Theme.Ui, Size.Empty, TextFormatFlags.NoPadding).Width + 4; }

        public static void Paint(ButtonBase c, Graphics g, bool on, bool round)
        {
            g.Clear(Theme.Bg);
            bool hot = c.Focused || c.ClientRectangle.Contains(c.PointToClient(Control.MousePosition));
            int y = (c.Height - Box) / 2;
            using (var back = new SolidBrush(Theme.Deep))
            using (var pen = new Pen(hot ? Theme.Accent : Theme.Edge))
            using (var dot = new SolidBrush(Theme.Accent))
                if (round)
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.FillEllipse(back, 0, y, Box - 1, Box - 1);
                    g.DrawEllipse(pen, 0, y, Box - 1, Box - 1);
                    if (on) g.FillEllipse(dot, 3, y + 3, Box - 7, Box - 7);
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
                }
                else
                {
                    g.FillRectangle(back, 0, y, Box - 1, Box - 1);
                    g.DrawRectangle(pen, 0, y, Box - 1, Box - 1);
                    if (on) Theme.DrawMark(g, Mark.Tick, 2, y + 2, Theme.Accent);
                }
            TextRenderer.DrawText(g, c.Text, Theme.Ui, new Rectangle(Box + Gap, 0, c.Width - Box - Gap, c.Height), on || !round ? Theme.Text : Theme.Dim,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>Dark check box, a real one: Tab, Space and `xpctl press` work.</summary>
    public class Check : CheckBox
    {
        public Check(string text) { Text = text; SetStyle(Tickable.Styles, true); UseMnemonic = false; }
        public int Wide { get { return Tickable.Wide(Text); } }
        protected override void OnPaint(PaintEventArgs e) { Tickable.Paint(this, e.Graphics, Checked, false); }
        protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
    }

    /// <summary>Dark radio button, one of several in the same panel: the arrow keys change it.</summary>
    public class Option : RadioButton
    {
        public Option(string text) { Text = text; SetStyle(Tickable.Styles, true); UseMnemonic = false; }
        public int Wide { get { return Tickable.Wide(Text); } }
        protected override void OnPaint(PaintEventArgs e) { Tickable.Paint(this, e.Graphics, Checked, true); }
        protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); Invalidate(); }
    }

    /// <summary>Text field with its label at the left, 21 px high. A native TextBox inside a painted border.</summary>
    public class Field : Control
    {
        public const int High = 21;
        public readonly TextBox Box = new TextBox();
        readonly int _label;

        /// <summary>label: how wide the label is, the same for fields below each other (see <see cref="Wide"/>).</summary>
        public Field(string text, bool password, int label)
        {
            Text = text;
            _label = label;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            Box.BorderStyle = BorderStyle.None;
            Box.BackColor = Theme.Deep;
            Box.ForeColor = Theme.Text;
            Box.Font = Theme.Ui;
            Box.UseSystemPasswordChar = password;
            Box.AccessibleName = text;
            Box.GotFocus += (s, e) => Invalidate();
            Box.LostFocus += (s, e) => Invalidate();
            CtrlA(Box);
            Controls.Add(Box);
        }

        /// <summary>The text box of .NET 3.5 does not know Ctrl+A.</summary>
        public static void CtrlA(TextBox box)
        {
            box.KeyDown += (s, e) => { if (e.Control && !e.Alt && e.KeyCode == Keys.A) { box.SelectAll(); e.SuppressKeyPress = true; } };
        }

        public static int Wide(params string[] labels)
        {
            int w = 0;
            foreach (var l in labels) w = Math.Max(w, TextRenderer.MeasureText(l, Theme.Ui, Size.Empty, TextFormatFlags.NoPadding).Width);
            return w + 10;
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Box.SetBounds(_label + 6, 4, Math.Max(10, Width - _label - 12), 14); }

        // TAB landet auf dem Rahmen: Fokus ans Textfeld weitergeben, sonst geht die Eingabe ins Leere.
        protected override void OnEnter(EventArgs e) { base.OnEnter(e); Box.Focus(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Box.Focus(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            TextRenderer.DrawText(g, Text, Theme.Ui, new Rectangle(0, 0, _label, Height), Theme.Dim,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            using (var b = new SolidBrush(Theme.Deep)) g.FillRectangle(b, _label, 0, Width - _label, Height);
            using (var pen = new Pen(Box.Focused ? Theme.Accent : Theme.Edge)) g.DrawRectangle(pen, _label, 0, Width - _label - 1, Height - 1);
        }
    }
}
