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
}
