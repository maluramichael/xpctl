using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using static XpServer.Lang;

namespace XpServer.Ui
{
    /// <summary>The one painted instrument: bars for the last 30 minutes. Paints only when a number changed.</summary>
    public class ActivityGraph : Control
    {
        readonly Activity _act;
        readonly ToolTip _tip = new ToolTip();
        int[] _bars;

        public ActivityGraph(Activity act)
        {
            _act = act;
            _bars = act.Minutes(30);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
            Say();
        }

        /// <summary>Once a second.</summary>
        public void Look()
        {
            var now = _act.Minutes(30);
            bool same = true;
            for (int i = 0; i < now.Length; i++) same &= now[i] == _bars[i];
            if (same) return;
            _bars = now;
            Say();
            Invalidate();
        }

        int Most() { int m = 0; foreach (int b in _bars) m = Math.Max(m, b); return m; }

        void Say() { _tip.SetToolTip(this, T("Commands per minute, last 30 minutes, at most {0}", Most())); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tip.Dispose();
            base.Dispose(disposing);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int w = Width, h = Height, n = _bars.Length, most = Math.Max(1, Most());
            g.Clear(Theme.Deep);
            using (var pen = new Pen(Theme.Panel2))
            {
                for (int i = 0; i <= n; i += 2) g.DrawLine(pen, i * w / n, 0, i * w / n, h);
                for (int y = 0; y < h; y += 12) g.DrawLine(pen, 0, y, w, y);
            }
            using (var b = new SolidBrush(Theme.Accent))
                for (int i = 0; i < n; i++)
                {
                    if (_bars[i] == 0) continue;
                    int x0 = i * w / n + 3, x1 = (i + 1) * w / n - 3, bh = Math.Max(2, _bars[i] * (h - 4) / most);
                    g.FillRectangle(b, x0, h - bh, x1 - x0, bh);
                }
        }
    }

    /// <summary>Commands per minute, ring buffer for one hour.</summary>
    public class Activity
    {
        readonly int[] _b = new int[60];
        long _minute = -1;
        readonly object _lock = new object();

        static long Now() { return DateTime.Now.Ticks / TimeSpan.TicksPerMinute; }

        void Roll(long now)
        {
            if (_minute < 0) { _minute = now; return; }
            for (long m = _minute + 1; m <= now && m <= _minute + 60; m++) _b[m % 60] = 0;
            if (now > _minute) _minute = now;
        }

        public void Hit()
        {
            lock (_lock) { long n = Now(); Roll(n); _b[n % 60]++; }
        }

        /// <summary>The commands of the last hour before the start, so that the graph goes on after an update.</summary>
        public void Load(IEnumerable<LogLine> lines)
        {
            lock (_lock)
            {
                long n = Now();
                Roll(n);
                foreach (var l in lines)
                {
                    long m = l.Time.Ticks / TimeSpan.TicksPerMinute;
                    if (l.Kind == LogKind.Op && m <= n && m > n - 60) _b[m % 60]++;
                }
            }
        }

        public int[] Minutes(int count)
        {
            lock (_lock)
            {
                long n = Now();
                Roll(n);
                var r = new int[count];
                for (int i = 0; i < count; i++) r[i] = _b[(n - (count - 1 - i) + 600) % 60];
                return r;
            }
        }
    }
}
