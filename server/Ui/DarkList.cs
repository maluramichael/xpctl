using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace XpServer.Ui
{
    /// <summary>A real virtual ListView (SysListView32) in the dark look: column headers, grid, rows of 17 px, own scroll bar.
    /// The owner keeps the rows and answers for text and colour of a cell.</summary>
    public class DarkList : Panel
    {
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref LVITEM l);

        [StructLayout(LayoutKind.Sequential)]
        struct LVITEM
        {
            public int mask, iItem, iSubItem, state, stateMask;
            public IntPtr pszText;
            public int cchTextMax, iImage;
            public IntPtr lParam;
            public int iIndent, iGroupId, cColumns;
            public IntPtr puColumns;
        }

        const int LVM_SCROLL = 0x1014, LVM_GETTOPINDEX = 0x1027, LVM_GETCOUNTPERPAGE = 0x1028, LVM_SETITEMSTATE = 0x102B, LVM_GETITEMSTATE = 0x102C,
                  LVM_GETNEXTITEM = 0x100C, IsFocused = 1, IsSelected = 2;
        public const int RowH = 17;

        class Native : ListView
        {
            public event Action Painted;
            public event Action<ContextMenuStrip> MenuKey;
            public Native() { DoubleBuffered = true; }
            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x7B && m.LParam.ToInt64() == -1 && ContextMenuStrip != null) { MenuKey(ContextMenuStrip); return; }     // WM_CONTEXTMENU from the keyboard
                base.WndProc(ref m);
                if (m.Msg == 0x0F && Painted != null) Painted();       // WM_PAINT: every way of scrolling ends here
            }
        }

        readonly Native _list = new Native();
        readonly DarkScroll _bar;
        readonly Column[] _cols;
        readonly Label _none = new Label { AutoSize = false, TextAlign = ContentAlignment.MiddleCenter, BackColor = Theme.Bg, ForeColor = Theme.Dim };
        readonly Dictionary<Color, SolidBrush> _brushes = new Dictionary<Color, SolidBrush>();

        public Func<int, int, string> CellText = (r, c) => "";
        public Func<int, int, Color> CellColor = (r, c) => Theme.Text;
        public Func<int, Mark> RowMark;             // sign before the text of the first column
        public Func<int, Color> MarkColor;          // null = as the text
        public Func<string, int, int> Find;         // typed letters, first row to look at: the row to go to, -1 = none
        public event Action<int> ButtonClick;       // row, for the column that is a button
        public event Action<int> HeaderClick;       // column
        public event Action Activated, CopyWanted;  // Enter or double click, Ctrl+C
        public int SortBy = -1;
        public bool SortDown;

        public DarkList(params Column[] cols)
        {
            _cols = cols;
            BackColor = Theme.Bg;
            _list.View = View.Details;
            _list.VirtualMode = true;
            _list.OwnerDraw = true;
            _list.FullRowSelect = true;
            _list.HideSelection = false;
            _list.MultiSelect = true;
            _list.BorderStyle = BorderStyle.None;
            _list.BackColor = Theme.Bg;
            _list.ForeColor = Theme.Text;
            _list.Font = Theme.Ui;
            _list.SmallImageList = new ImageList { ImageSize = new Size(1, RowH - 1) };     // sets the height of the rows
            foreach (var c in cols) _list.Columns.Add(c.Title, Math.Max(20, c.Width), c.Right ? HorizontalAlignment.Right : HorizontalAlignment.Left);
            _bar = new DarkScroll(() => _list.VirtualListSize, () => Send(LVM_GETCOUNTPERPAGE), () => Send(LVM_GETTOPINDEX), t => Top0 = t);

            _list.RetrieveVirtualItem += (s, e) =>
            {
                var it = new ListViewItem(Cell(e.ItemIndex, 0));
                for (int c = 1; c < _cols.Length; c++) it.SubItems.Add(Cell(e.ItemIndex, c));
                e.Item = it;
            };
            _list.DrawColumnHeader += DrawHeader;
            _list.DrawItem += (s, e) => { };
            _list.DrawSubItem += DrawCell;
            _list.Painted += _bar.Look;
            _list.ColumnWidthChanging += (s, e) => { e.Cancel = true; e.NewWidth = _list.Columns[e.ColumnIndex].Width; };
            _list.ColumnClick += (s, e) => { if (HeaderClick != null) HeaderClick(e.Column); };
            _list.ItemActivate += (s, e) => { if (Activated != null) Activated(); };
            _list.SearchForVirtualItem += (s, e) => { if (Find != null) e.Index = Find(e.Text, e.StartIndex); };
            _list.MouseClick += (s, e) =>
            {
                int r = e.Button == MouseButtons.Left && ButtonClick != null ? ButtonAt(e.Location) : -1;
                if (r >= 0) ButtonClick(r);
            };
            _list.MouseMove += (s, e) => { if (ButtonClick != null) SetHot(ButtonAt(e.Location)); };
            _list.MouseLeave += (s, e) => SetHot(-1);
            _list.MenuKey += m =>
            {
                int f = FocusedRow, top = Top0;
                m.Show(_list, new Point(20, f >= top && f < top + Send(LVM_GETCOUNTPERPAGE) ? _list.GetItemRect(f).Bottom : 24));
                if (m.Visible && m.Items[0].Enabled) m.Items[0].Select();
            };
            _list.KeyDown += (s, e) =>
            {
                if (e.Control && (e.KeyCode == Keys.C || e.KeyCode == Keys.Insert)) { if (CopyWanted != null) CopyWanted(); e.Handled = true; }
                else if (e.Control && e.KeyCode == Keys.A) { SetState(-1, IsSelected, IsSelected); e.Handled = true; }
            };
            _none.Visible = false;
            Controls.AddRange(new Control[] { _none, _bar, _list });
        }

        public override ContextMenuStrip ContextMenuStrip { get { return _list.ContextMenuStrip; } set { _list.ContextMenuStrip = value; } }
        public void TakeFocus() { _list.Focus(); }
        public bool HasFocus { get { return _list.Focused; } }
        public void ScrollBy(int rows) { _bar.By(rows); }
        /// <summary>Text in place of the rows, null = none.</summary>
        public void ShowNone(string text) { _none.Text = text; _none.Visible = text != null; }

        int _hot = -1;
        void SetHot(int row) { if (row != _hot) { _hot = row; _list.Invalidate(); } }

        int ButtonAt(Point p)
        {
            var it = _list.GetItemAt(4, p.Y);
            if (it == null) return -1;
            int x = 0;
            for (int c = 0; c < _cols.Length; x += _list.Columns[c++].Width)
                if (_cols[c].Button && p.X >= x && p.X < x + _list.Columns[c].Width && Cell(it.Index, c).Length > 0) return it.Index;
            return -1;
        }

        string Cell(int row, int col) { return CellText(row, col) ?? ""; }
        int Send(int msg) { return _list.IsHandleCreated ? (int)SendMessage(_list.Handle, msg, IntPtr.Zero, IntPtr.Zero) : 0; }

        void SetState(int row, int state, int mask)
        {
            var it = new LVITEM { stateMask = mask, state = state };
            if (_list.IsHandleCreated) SendMessage(_list.Handle, LVM_SETITEMSTATE, (IntPtr)row, ref it);
        }

        bool Has(int row, int state) { return ((int)SendMessage(_list.Handle, LVM_GETITEMSTATE, (IntPtr)row, (IntPtr)state) & state) != 0; }

        /// <summary>First visible row.</summary>
        public int Top0
        {
            get { return Send(LVM_GETTOPINDEX); }
            set
            {
                int by = value - Send(LVM_GETTOPINDEX);
                if (by != 0 && _list.IsHandleCreated) SendMessage(_list.Handle, LVM_SCROLL, IntPtr.Zero, (IntPtr)(by * RowH));
            }
        }

        public List<int> Selection
        {
            get
            {
                var r = new List<int>();
                if (!_list.IsHandleCreated) return r;
                for (int i = -1; (i = (int)SendMessage(_list.Handle, LVM_GETNEXTITEM, (IntPtr)i, (IntPtr)IsSelected)) >= 0; ) r.Add(i);
                return r;
            }
        }

        public int FocusedRow { get { return _list.IsHandleCreated ? (int)SendMessage(_list.Handle, LVM_GETNEXTITEM, (IntPtr)(-1), (IntPtr)IsFocused) : -1; } }

        /// <summary>Other rows: how many, which are selected and focused now, which one is on top (-1 = leave it).</summary>
        public void SetRows(int count, IEnumerable<int> selected, int focused, int top)
        {
            _list.BeginUpdate();
            try
            {
                SetState(-1, 0, IsSelected | IsFocused);        // first: a new count scrolls to the row that has the focus
                if (_list.VirtualListSize != count) _list.VirtualListSize = count;
                foreach (int i in selected) SetState(i, IsSelected, IsSelected);
                if (focused >= 0) SetState(focused, IsFocused, IsFocused);
            }
            finally { _list.EndUpdate(); }
            if (top >= 0) Top0 = top;       // while the painting is off the list does not scroll
            Repaint();
        }

        /// <summary>Builds the rows anew, the same ones stay selected and in place.</summary>
        protected void Rebuild<T>(List<T> before, Func<List<T>> build, bool toTop) where T : class
        {
            var picked = Picked(before);
            int f = FocusedRow, t = Top0;
            var focus = f >= 0 && f < before.Count ? before[f] : null;
            var top = !toTop && t > 0 && t < before.Count ? before[t] : null;       // at the very top: stay there, new rows show up
            var rows = build();
            var sel = new List<int>();
            if (picked.Count > 0 || focus != null || top != null)
            {
                var want = new Dictionary<T, bool>();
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
        }

        protected List<T> Picked<T>(List<T> rows)
        {
            var r = new List<T>();
            foreach (int i in Selection) if (i < rows.Count) r.Add(rows[i]);
            return r;
        }

        /// <summary>Same rows, other texts.</summary>
        public void Repaint() { _list.Invalidate(); _bar.Look(); }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int inner = Math.Max(50, Width - DarkScroll.Wide), rest = inner, shares = 0;
            foreach (var c in _cols) if (c.Width == 0) shares += c.Share; else rest -= c.Width;
            for (int i = 0; i < _cols.Length; i++)
            {
                if (_cols[i].Width != 0) continue;
                int part = rest * _cols[i].Share / shares;      // the last one gets what rounding left
                _list.Columns[i].Width = Math.Max(20, part);
                rest -= part;
                shares -= _cols[i].Share;
            }
            // The native scroll bar ends up under ours or outside the panel
            _list.SetBounds(0, 0, inner + SystemInformation.VerticalScrollBarWidth, Height);
            _bar.SetBounds(inner, 0, DarkScroll.Wide, Height);
            _none.SetBounds(0, 40, inner, Math.Max(0, Math.Min(60, Height - 40)));
            _bar.Look();
        }

        SolidBrush Brush(Color c)
        {
            SolidBrush b;
            if (!_brushes.TryGetValue(c, out b)) _brushes[c] = b = new SolidBrush(c);
            return b;
        }

        const TextFormatFlags Flags = TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

        void DrawHeader(object s, DrawListViewColumnHeaderEventArgs e)
        {
            var g = e.Graphics;
            var r = e.Bounds;
            g.FillRectangle(Brush(Theme.Panel2), r);
            g.FillRectangle(Brush(Theme.Border), r.Right - 1, r.Y, 1, r.Height);
            g.FillRectangle(Brush(Theme.Border), r.X, r.Bottom - 1, r.Width, 1);
            var c = _cols[e.ColumnIndex];
            bool sorted = e.ColumnIndex == SortBy;
            var t = new Rectangle(r.X + 6, r.Y, r.Width - 12, r.Height - 1);
            if (sorted)
            {
                int x = c.Right ? r.X + 5 : r.Right - 13, y = r.Y + r.Height / 2 - 2;
                for (int i = 0; i < 4; i++)
                    g.FillRectangle(Brush(Theme.Accent), x + (SortDown ? i : 3 - i), y + i, SortDown ? 7 - 2 * i : 1 + 2 * i, 1);
                if (!c.Right) t.Width -= 8;
            }
            TextRenderer.DrawText(g, c.Title, Theme.Ui, t, sorted ? Theme.Text : Theme.Dim, Flags | (c.Right ? TextFormatFlags.Right : 0));
        }

        void DrawCell(object s, DrawListViewSubItemEventArgs e)
        {
            if (e.ItemIndex < 0 || e.ItemIndex >= _list.VirtualListSize) return;
            var g = e.Graphics;
            var r = e.Bounds;
            bool sel = Has(e.ItemIndex, IsSelected);
            g.FillRectangle(Brush(sel ? Theme.Selected : e.ItemIndex % 2 == 1 ? Theme.Row2 : Theme.Bg), r);
            g.FillRectangle(Brush(Theme.Grid), r.Right - 1, r.Y, 1, r.Height);
            g.FillRectangle(Brush(_list.Focused && Has(e.ItemIndex, IsFocused) ? Theme.Accent : Theme.Grid), r.X, r.Bottom - 1, r.Width, 1);
            Color ink = CellColor(e.ItemIndex, e.ColumnIndex);
            int x = r.X + 5;
            if (_cols[e.ColumnIndex].Button)
            {
                if (e.SubItem.Text.Length == 0) return;
                bool hot = e.ItemIndex == _hot;
                var b = new Rectangle(r.X + 2, r.Y + 1, r.Width - 6, r.Height - 4);
                g.FillRectangle(Brush(hot ? Theme.Edge : Theme.Button), b);
                using (var pen = new Pen(hot ? Theme.Accent : Theme.Edge)) g.DrawRectangle(pen, b);
                TextRenderer.DrawText(g, e.SubItem.Text, Theme.Ui, b, Theme.Text, Flags | TextFormatFlags.HorizontalCenter);
                return;
            }
            if (e.ColumnIndex == 0 && RowMark != null)
            {
                Theme.DrawMark(g, RowMark(e.ItemIndex), x, r.Y + 4, MarkColor != null ? MarkColor(e.ItemIndex) : ink);
                x += 14;
            }
            TextRenderer.DrawText(g, e.SubItem.Text, Theme.Ui, new Rectangle(x, r.Y, r.Right - 6 - x, r.Height - 1), sel ? Color.White : ink, Flags | (_cols[e.ColumnIndex].Right ? TextFormatFlags.Right : 0));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var b in _brushes.Values) b.Dispose();
                _brushes.Clear();
            }
            base.Dispose(disposing);
        }
    }
}

namespace XpServer.Ui
{
    /// <summary>A <see cref="Table{T}"/> on the screen: order by click, copy, jump by letters. Selection and place stay when rows change.</summary>
    public class TableList<T> : DarkList where T : class
    {
        public readonly Table<T> Data;
        /// <summary>Text while there are no rows at all, and while the filter hides all of them.</summary>
        public string Empty = "", Hidden = "";

        public TableList(Table<T> t) : base(t.Columns.ConvertAll(c => (Column)c).ToArray())
        {
            Data = t;
            CellText = (r, c) => r < Data.Rows.Count ? Data.Cell(Data.Rows[r], c) : "";
            Find = Data.Find;
            HeaderClick += c => { Data.SortClick(c); Build(true); };
            CopyWanted += CopyRows;
        }

        public void SetData(List<T> rows, bool toTop) { Data.All = rows; Build(toTop); }

        public void Build(bool toTop)
        {
            SortBy = Data.SortBy;
            SortDown = Data.Down;
            Rebuild(Data.Rows, () => { Data.Build(); return Data.Rows; }, toTop);
            ShowNone(Data.Rows.Count > 0 ? null : Data.All.Count > 0 ? Hidden : Empty);
            Invalidate(true);
        }

        /// <summary>The selected rows, from top to bottom.</summary>
        public List<T> Picks { get { return Picked(Data.Rows); } }

        /// <summary>The row with the focus if it is selected, otherwise the first selected one. null = none.</summary>
        public T Current
        {
            get
            {
                var l = Picks;
                int f = FocusedRow;
                return f >= 0 && f < Data.Rows.Count && l.Contains(Data.Rows[f]) ? Data.Rows[f] : l.Count > 0 ? l[0] : null;
            }
        }

        public void CopyRows()
        {
            var l = Picks;
            if (l.Count > 0) DarkText.ToClipboard(Program.Show(Data.Copy(l)));
        }
    }
}
