using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using static XpServer.Lang;

namespace XpServer.Ui
{
    /// <summary>The log as a list: one row per command with its result and duration, newest on top. Copy, sort, filter,
    /// double click or Enter shows request and answer. New rows leave selection and place alone.</summary>
    public class LogView : DarkList
    {
        readonly LogTable _table = new LogTable { Show = Program.Show };
        readonly List<LogLine> _new = new List<LogLine>();      // from any thread
        bool _posted, _missed;
        readonly Timer _flush = new Timer { Interval = 150 };   // many commands in a row: one repaint

        public LogView() : base(
            new Column { Title = T("Time"), Width = 56 },
            new Column { Title = T("Op"), Width = 74 },
            new Column { Title = T("Detail") },
            new Column { Title = T("From"), Width = 84 },
            new Column { Title = "ms", Width = 50, Right = true })
        {
            CellText = (r, c) => r < _table.Rows.Count ? _table.Cell(_table.Rows[r], c) : "";
            CellColor = Ink;
            SortBy = _table.SortBy;
            SortDown = _table.Down;
            HeaderClick += c =>
            {
                _table.SortClick(c);
                SortBy = _table.SortBy;
                SortDown = _table.Down;
                Build(true);
                Invalidate(true);
            };
            CopyWanted += CopyRows;
            Activated += ShowDetail;
            var m = new ContextMenuStrip { Renderer = new DarkMenu(), BackColor = Theme.Panel, Font = Theme.Ui };
            m.Items.Add(new ToolStripMenuItem(T("Request and answer ..."), null, (s, e) => ShowDetail()) { Font = Theme.UiBold });
            m.Items.Add(new ToolStripMenuItem(T("Copy"), null, (s, e) => CopyRows()) { ShortcutKeyDisplayString = T("Ctrl+C") });
            m.Opening += (s, e) => e.Cancel = Selection.Count == 0;
            ContextMenuStrip = m;
            _flush.Tick += (s, e) => { _flush.Stop(); Take(); };

            _table.Add(Log.Snapshot());
            Log.Line += OnLine;
            Log.Changed += OnChanged;
            Build(true);
        }

        protected override void Dispose(bool disposing)
        {
            Log.Line -= OnLine;
            Log.Changed -= OnChanged;
            if (disposing) _flush.Dispose();
            base.Dispose(disposing);
        }

        Color Ink(int r, int c)
        {
            if (r >= _table.Rows.Count) return Theme.Text;
            var l = _table.Rows[r];
            if (l.Failed) return Theme.ErrorText;
            if (l.Kind != LogKind.Op) return Theme.Dim;
            return c == LogTable.Op ? Theme.OpColor(l.Op) : Theme.Text;
        }

        void OnLine(LogLine l) { lock (_new) _new.Add(l); Soon(); }
        void OnChanged(LogLine l) { Soon(); }

        void Soon()
        {
            lock (_new)
            {
                if (_posted || IsDisposed || !IsHandleCreated) return;
                _posted = true;
            }
            try { BeginInvoke((Action)(() => _flush.Start())); } catch { lock (_new) _posted = false; }
        }

        void Take()
        {
            LogLine[] add;
            lock (_new) { add = _new.ToArray(); _new.Clear(); _posted = false; }
            _table.Add(add);
            if (!Visible) { _missed = true; return; }     // in the tray or behind another tab
            Build(false);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && _missed) Build(false);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Soon(); }

        void Build(bool toTop)
        {
            _missed = false;
            var before = _table.Rows;
            var picked = Selected();
            int f = FocusedRow, t = Top0;
            var focus = f >= 0 && f < before.Count ? before[f] : null;
            var top = !toTop && t > 0 && t < before.Count ? before[t] : null;       // at the very top: stay there, new rows show up
            _table.Build();
            var rows = _table.Rows;
            var sel = new List<int>();
            if (picked.Count > 0 || focus != null || top != null)
            {
                var want = new Dictionary<LogLine, bool>();
                foreach (var l in picked) want[l] = true;
                f = t = -1;
                for (int i = 0; i < rows.Count; i++)
                {
                    if (want.ContainsKey(rows[i])) sel.Add(i);
                    if (rows[i] == focus) f = i;
                    if (rows[i] == top) t = i;
                }
            }
            SetRows(rows.Count, sel, focus == null ? -1 : f, top == null ? 0 : t);
            ShowNone(rows.Count > 0 ? null : _table.Count > 0 ? T("No matching entries.") : T("No commands yet. Waiting for xpctl ..."));
        }

        public void SetFilter(string text, bool onlyErrors)
        {
            _table.Filter = (text ?? "").Trim();
            _table.OnlyErrors = onlyErrors;
            Build(true);
        }

        public void ClearView() { _table.Clear(); Build(true); }

        List<LogLine> Selected()
        {
            var r = new List<LogLine>();
            foreach (int i in Selection) if (i < _table.Rows.Count) r.Add(_table.Rows[i]);
            return r;
        }

        void CopyRows()
        {
            var rows = Selected();
            if (rows.Count > 0) DarkText.ToClipboard(_table.Copy(rows));
        }

        void ShowDetail()
        {
            int f = FocusedRow;
            var rows = Selected();
            var l = f >= 0 && f < _table.Rows.Count ? _table.Rows[f] : rows.Count > 0 ? rows[0] : null;
            if (l == null) return;
            using (var d = new LogDetail(l, _table)) d.ShowDialog(FindForm());
        }
    }
}
