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
        public class Column
        {
            public string Title;
            public int Width;       // 0 = takes the rest, one per list
            public bool Right;
        }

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
            public Native() { DoubleBuffered = true; }
            protected override void WndProc(ref Message m)
            {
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

        /// <summary>Same rows, other texts.</summary>
        public void Repaint() { _list.Invalidate(); _bar.Look(); }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int inner = Math.Max(50, Width - DarkScroll.Wide), rest = inner;
            foreach (var c in _cols) rest -= c.Width;
            for (int i = 0; i < _cols.Length; i++) if (_cols[i].Width == 0) _list.Columns[i].Width = Math.Max(20, rest);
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
            TextRenderer.DrawText(g, e.SubItem.Text, Theme.Ui, new Rectangle(r.X + 5, r.Y, r.Width - 11, r.Height - 1),
                sel ? Color.White : CellColor(e.ItemIndex, e.ColumnIndex), Flags | (_cols[e.ColumnIndex].Right ? TextFormatFlags.Right : 0));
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
