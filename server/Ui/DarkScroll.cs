using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace XpServer.Ui
{
    /// <summary>Dark scroll bar. XP cannot recolour its own one, so the native control is wider than its frame (its bar is cut off)
    /// and this one stands beside it. It holds no state, it asks the control for lines, page and top line.</summary>
    public class DarkScroll : Control
    {
        public const int Wide = 17;
        readonly Func<int> _lines, _page, _top;
        readonly Action<int> _go;
        readonly Timer _repeat = new Timer();
        int _l, _p, _t, _step, _grab = -1;

        public DarkScroll(Func<int> lines, Func<int> page, Func<int> top, Action<int> go)
        {
            _lines = lines; _page = page; _top = top; _go = go;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            _repeat.Tick += (s, e) => { _repeat.Interval = 50; By(_step); };
        }

        /// <summary>After everything that may have scrolled.</summary>
        public void Look()
        {
            int l = _lines(), p = Math.Max(1, _page()), t = _top();
            if (l == _l && p == _p && t == _t) return;
            _l = l; _p = p; _t = t;
            Invalidate();
        }

        public void By(int lines) { To(_top() + lines); }
        void To(int top) { _go(Math.Max(0, Math.Min(Math.Max(0, _l - _p), top))); Look(); }

        Rectangle Thumb()
        {
            int track = Height - 2 * Wide;
            if (_l <= _p || track < 12) return Rectangle.Empty;
            int h = Math.Max(12, (int)((long)track * _p / _l));
            return new Rectangle(1, Wide + (int)((long)(track - h) * Math.Min(_t, _l - _p) / (_l - _p)), Wide - 2, h);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            var th = Thumb();
            if (e.Button != MouseButtons.Left || th.IsEmpty) return;
            if (e.Y >= th.Y && e.Y < th.Bottom) { _grab = e.Y - th.Y; Invalidate(); return; }
            _step = e.Y < Wide ? -1 : e.Y >= Height - Wide ? 1 : e.Y < th.Y ? -_p : _p;
            By(_step);
            _repeat.Interval = 350;
            _repeat.Start();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_grab < 0) return;
            int way = Height - 2 * Wide - Thumb().Height;
            if (way > 0) To((int)(((long)(e.Y - _grab - Wide) * (_l - _p) + way / 2) / way));
        }

        protected override void OnMouseUp(MouseEventArgs e) { _repeat.Stop(); _grab = -1; Invalidate(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _repeat.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Panel);
            var th = Thumb();
            using (var b = new SolidBrush(_grab >= 0 ? Theme.Edge : Theme.Border))
            {
                g.FillRectangle(b, 1, 1, Wide - 2, Wide - 2);
                g.FillRectangle(b, 1, Height - Wide + 1, Wide - 2, Wide - 2);
                if (!th.IsEmpty) g.FillRectangle(b, th);
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(th.IsEmpty ? Theme.Faint : Theme.Dim, 2))
            {
                g.DrawLines(pen, new[] { new Point(5, 10), new Point(8, 7), new Point(11, 10) });
                g.DrawLines(pen, new[] { new Point(5, Height - 10), new Point(8, Height - 7), new Point(11, Height - 10) });
            }
        }
    }
}
