using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using static XpServer.Lang;

namespace XpServer.Ui
{
    /// <summary>Main window (look C, docs/design/look) with four tabs: the overview with numbers, activity and log is here,
    /// games, backup and FPS each have a file of their own (DashboardGames.cs, DashboardSaves.cs, DashboardFps.cs).</summary>
    public partial class Dashboard : Form
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        readonly LogView _log = new LogView();
        readonly TextBox _filter = new TextBox();
        readonly Label _hint = new Label { Text = T("Filter (Ctrl+F)"), AutoSize = false };
        readonly Chip _errors, _lock, _clear, _close, _min;
        readonly FlatTab[] _tabs = { new FlatTab(T("Overview")), new FlatTab(T("Games")), new FlatTab(T("Backup")), new FlatTab("FPS") };
        readonly ActivityGraph _graph;
        readonly ToolTip _tips = new ToolTip();
        readonly Control[][] _pages;                // what each tab shows besides the title bar
        int _tab;                                   // 0 Übersicht, 1 Spiele, 2 Sicherung, 3 FPS
        readonly string[] _filters = { "", "", "", "" };    // Filtertext je Reiter
        readonly Timer _tick = new Timer { Interval = 1000 };
        // Lines from top to bottom: title bar, numbers, graph, tool bar, list, status bar. The other tabs start with their tool bar.
        const int NumsH = 24, GraphH = 46, ToolH = 29, BarH = 21, Foot = 21, Btn = 26, Head = 28, Edge = 7;
        const int GraphY = Head + NumsH, ToolY = GraphY + GraphH + 1, LogY = ToolY + ToolH + 1, PageY = Head + ToolH + 1;
        const int FilterW = 236;
        const TextFormatFlags One = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;

        public Dashboard(Activity act)
        {
            _graph = new ActivityGraph(act);
            Text = "xpserver";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(840, 560);
            MinimumSize = new Size(640, 380);
            var wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - 10, wa.Bottom - Height - 10);
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.Ui;
            ShowInTaskbar = true;
            KeyPreview = true;
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Icon = Icon.FromHandle(IconMaker.Draw(32, TrayState.Idle, 0).GetHicon());

            _filter.BorderStyle = BorderStyle.None;
            _filter.BackColor = Theme.Deep;
            _filter.ForeColor = Theme.Text;
            _filter.Font = Theme.Ui;
            Field.CtrlA(_filter);
            _filter.TextChanged += (s, e) =>
            {
                if (_tab == 1) FilterGames(); else _log.SetFilter(_filter.Text, _errors.On);
                UpdateHint();
            };
            _filter.GotFocus += (s, e) => { UpdateHint(); Invalidate(); };
            _filter.LostFocus += (s, e) => { UpdateHint(); Invalidate(); };
            _hint.BackColor = Theme.Deep;
            _hint.ForeColor = Theme.Dim;
            _hint.Font = Theme.Ui;
            _hint.Click += (s, e) => _filter.Focus();

            _errors = new Chip(T("Errors only"), true);
            _errors.Click += (s, e) => { _errors.On = !_errors.On; _log.SetFilter(_filter.Text, _errors.On); };
            _lock = new Chip(T("Lock"), true) { Danger = true, OnText = T("Locked") };
            _lock.Click += (s, e) => TrayApp.SetLocked(!Server.Locked);
            _clear = new Chip(T("Clear"), false);
            _clear.Click += (s, e) => _log.ClearView();
            _close = new Chip("×", false) { Ghost = true, TabStop = false };
            _close.Click += (s, e) => Hide();
            _min = new Chip("–", false) { Ghost = true, TabStop = false };
            _min.Click += (s, e) => WindowState = FormWindowState.Minimized;

            _tabs[0].Checked = true;
            for (int i = 0; i < _tabs.Length; i++)
            {
                int t = i;
                _tabs[i].CheckedChanged += (s, e) => { if (_tabs[t].Checked) SetTab(t); };
            }
            InitGames();
            InitSaves();
            InitFps();
            _pages = new[] {
                new Control[] { _filter, _errors, _lock, _clear, _graph, _log },
                new Control[] { _filter, _states, _rescan, _games },
                new Control[] { _dest, _pick, _go, _saves },
                new Control[] { _shotDir, _shotPick, _keyShot, _keyOverlay, _fpsOn, _black, _notes },
            };
            // The order is the order of the Tab key
            Controls.AddRange(_tabs);
            Controls.AddRange(new Control[] { _graph, _hint });
            foreach (var page in _pages)
                foreach (var c in page)
                {
                    c.Visible = page == _pages[0];
                    if (!Controls.Contains(c)) Controls.Add(c);
                }
            _filter.Visible = true;
            Controls.AddRange(new Control[] { _min, _close });
            for (int i = 0; i < Controls.Count; i++) Controls[i].TabIndex = i;
            _hint.BringToFront();
            _tick.Tick += (s, e) => Look();
            _tick.Start();
            Layout2();
        }

        void UpdateHint() { _hint.Visible = _tab < 2 && _filter.Text.Length == 0 && !_filter.Focused; }

        string _shown;      // state and numbers as painted

        /// <summary>Once a second: paints only what changed, an idle window costs nothing.</summary>
        void Look()
        {
            if (!Visible || WindowState == FormWindowState.Minimized) return;
            _lock.On = Server.Locked;
            _graph.Look();
            var sb = new System.Text.StringBuilder(State());
            if (_tab == 0) foreach (var n in Numbers()) sb.Append('|').Append(n.Before).Append(n.Bold).Append(n.After);
            if (sb.ToString() != _shown)
            {
                _shown = sb.ToString();
                Invalidate(new Rectangle(0, 0, Width, _tab == 0 ? GraphY : Head));
            }
            if (_tab == 3) Invalidate(new Rectangle(0, FpsBandY, Width, FpsBandH));
            if (_tab == 1 && _scanning || _tab == 2) InvalidateFoot();
        }

        static string State()
        {
            return (Server.Locked ? T("Locked") : Server.ActiveOps > 0 ? T("Working") : T("Listening")) + " :" + Program.ShownPort;
        }

        struct Number
        {
            public string Before, Bold, After;
            public Color Tone;
        }

        static Number Num(string before, string bold, string after, Color tone) { return new Number { Before = before, Bold = bold, After = after, Tone = tone }; }

        static List<Number> Numbers()
        {
            long ops = Server.OpsTotal, bad = Server.ErrorsTotal;
            int now = Server.ClientsNow;
            var up = DateTime.Now - Server.Started;
            var r = new List<Number> {
                Num("", ops.ToString(), " " + (ops == 1 ? T("command") : T("commands")), Color.White),
                Num("", bad.ToString(), " " + (bad == 1 ? T("error") : T("errors")), bad > 0 ? Theme.ErrorText : Color.White),
                Num("", now.ToString(), " " + (now == 1 ? T("client") : T("clients")), Color.White),
                Num(T("up") + " ", (up.Days > 0 ? up.Days + "d " : "") + up.Hours + ":" + up.Minutes.ToString("00"), "", Color.White),
            };
            HoldInfo held = null;
            try { held = Holds.Current(); } catch (Exception) { }     // folder not readable
            if (held != null)
            {
                string left = T("{0} min", held.MinutesLeft(DateTime.UtcNow));
                r.Add(held.Local ? Num(T("taken back") + ", ", left, "", Theme.Amber) : Num(T("held by") + " ", held.Owner ?? "?", ", " + left, Theme.Amber));
            }
            return r;
        }

        /// <summary>The list of the tab, every tab has one.</summary>
        DarkList List { get { return _tab == 0 ? _log : _tab == 1 ? _games : _tab == 2 ? (DarkList)_saves : _notes; } }

        void InvalidateFoot() { Invalidate(new Rectangle(0, ClientSize.Height - Foot, ClientSize.Width, Foot)); }

        void SetTab(int t)
        {
            if (t == _tab) return;
            _filters[_tab] = _filter.Text;
            _tab = t;
            _shown = null;
            if (!_tabs[t].Focused) _tabs[t].Focus();    // before the focused control disappears, otherwise it goes to the first tab and selects that
            foreach (var page in _pages) foreach (var c in page) if (Array.IndexOf(_pages[t], c) < 0) c.Visible = false;
            foreach (var c in _pages[t]) c.Visible = true;
            _filter.Text = _filters[t];
            UpdateHint();
            Layout2();
            if (t == 1 && _scan == null) StartScan();
            if (t == 2) { _dest.Box.Text = Program.Show(Ops.SaveBackup.Target ?? ""); LoadSaves(); }
            if (t == 3) ReadFps();
        }

        void OnUi(Action a)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(a); } catch { }
        }

        protected override bool ShowWithoutActivation { get { return !_userOpen; } }
        bool _userOpen;

        /// <summary>Fenster auf Wunsch des Benutzers zeigen (dann darf es den Fokus bekommen).</summary>
        public void ShowByUser()
        {
            _userOpen = true;
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Show();
            Activate();
            Look();
            if (_tab < 3) List.TakeFocus();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); return; }
            base.OnFormClosing(e);
        }

        /// <summary>Also when the language changes: TrayApp throws the window away and makes a new one.</summary>
        protected override void Dispose(bool disposing)
        {
            Ops.SaveBackup.Finished -= OnBackupFinished;
            Fps.Changed -= OnFpsChanged;
            if (disposing) { _tick.Dispose(); _tips.Dispose(); }
            base.Dispose(disposing);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Hide();
            else if (e.Control && e.KeyCode == Keys.F && _filter.Visible) _filter.Focus();
            base.OnKeyDown(e);
        }

        /// <summary>Ctrl+Tab and Ctrl+1 to 4 change the tab from anywhere, Down leads from the filter into the list.</summary>
        protected override bool ProcessCmdKey(ref Message m, Keys k)
        {
            int n = _tabs.Length, to = -1;
            if (k == (Keys.Control | Keys.Tab)) to = (_tab + 1) % n;
            else if (k == (Keys.Control | Keys.Shift | Keys.Tab)) to = (_tab + n - 1) % n;
            else if ((k & Keys.Modifiers) == Keys.Control && (k & Keys.KeyCode) >= Keys.D1 && (k & Keys.KeyCode) < Keys.D1 + n) to = (k & Keys.KeyCode) - Keys.D1;
            else if (k == Keys.Down && _filter.Focused) { List.TakeFocus(); return true; }
            if (to < 0) return base.ProcessCmdKey(ref m, k);
            _tabs[to].Checked = true;
            return true;
        }

        /// <summary>The wheel works over the list, also while the filter has the focus.</summary>
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (!List.HasFocus) List.ScrollBy(-Math.Sign(e.Delta) * 3);
            base.OnMouseWheel(e);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Layout2(); }

        void Layout2()
        {
            if (_log == null || _close == null) return;
            int w = ClientSize.Width, h = ClientSize.Height;
            _close.SetBounds(w - 1 - Btn, 1, Btn, Head - 2);
            _min.SetBounds(w - 1 - 2 * Btn, 1, Btn, Head - 2);
            int tx = TabsX();
            foreach (var t in _tabs) { t.SetBounds(tx, 1, t.Wide, Head - 2); tx += t.Wide - 1; }
            Invalidate();
            if (_tab > 0)
            {
                if (_tab == 1) LayoutGames(w, h); else if (_tab == 2) LayoutSaves(w, h); else LayoutFps(w, h);
                return;
            }
            _graph.SetBounds(1, GraphY, w - 2, GraphH);
            int by = ToolY + (ToolH - BarH) / 2, x = LayoutFilter(w, by);
            _errors.SetBounds(x, by, WideFor(T("Errors only")), BarH);
            x = w - 7 - WideFor(T("Clear"));
            _clear.SetBounds(x, by, WideFor(T("Clear")), BarH);
            int lockW = Math.Max(WideFor(T("Lock")), WideFor(T("Locked")));
            _lock.SetBounds(x - 5 - lockW, by, lockW, BarH);
            _log.SetBounds(1, LogY, w - 2, h - Foot - LogY);
        }

        /// <summary>Filter at the left of a tool bar, returns where the next control starts.</summary>
        int LayoutFilter(int w, int y)
        {
            _filter.SetBounds(Edge + 6, y + 4, ToolFilterW(w) - 12, 14);
            _hint.SetBounds(Edge + 5, y + 4, ToolFilterW(w) - 12, 14);
            return Edge + ToolFilterW(w) + 5;
        }

        static int ToolFilterW(int w) { return w < 760 ? 170 : FilterW; }
        static int WideFor(string text) { return TextRenderer.MeasureText(text, Theme.Ui, Size.Empty, TextFormatFlags.NoPadding).Width + 18; }
        static string Machine() { return Program.Show(Environment.MachineName).ToLowerInvariant(); }
        static int WideOf(Graphics g, string text, Font f) { return TextRenderer.MeasureText(g, text, f, Size.Empty, TextFormatFlags.NoPadding).Width; }
        static int WideOf(string text, Font f) { return TextRenderer.MeasureText(text, f, Size.Empty, TextFormatFlags.NoPadding).Width; }
        static int TabsX() { return 29 + WideOf("xpserver", Theme.UiBold) + 6 + WideOf(Machine(), Theme.Ui) + 14; }

        // Ziehen am Kopf, Größe ändern unten rechts
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            ReleaseCapture();
            if (e.X > ClientSize.Width - 18 && e.Y > ClientSize.Height - 18)
                SendMessage(Handle, 0xA1, (IntPtr)17, IntPtr.Zero);   // HTBOTTOMRIGHT
            else if (e.Y < Head)
                SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);    // HTCAPTION
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Cursor = e.X > ClientSize.Width - 18 && e.Y > ClientSize.Height - 18 ? Cursors.SizeNWSE : Cursors.Default;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int w = ClientSize.Width, h = ClientSize.Height;
            g.Clear(Theme.Bg);

            // Title bar
            Fill(g, Theme.Panel2, 0, 0, w, Head - 1);
            Fill(g, Theme.Border, 0, Head - 1, w, 1);
            bool busy = Server.ActiveOps > 0;
            using (var ico = IconMaker.Draw(16, Server.Locked ? TrayState.Locked : busy ? TrayState.Busy : TrayState.Idle, 0)) g.DrawImage(ico, 8, 6, 16, 16);
            int x = 29;
            TextRenderer.DrawText(g, "xpserver", Theme.UiBold, new Rectangle(x, 1, 100, Head - 2), Theme.Text, One);
            x += WideOf(g, "xpserver", Theme.UiBold) + 6;
            TextRenderer.DrawText(g, Machine(), Theme.Ui, new Rectangle(x, 1, 200, Head - 2), Theme.Dim, One);
            int left = _tabs[_tabs.Length - 1].Right + 6;
            TextRenderer.DrawText(g, State(), Theme.Ui, new Rectangle(left, 1, _min.Left - 8 - left, Head - 2),
                Server.Locked ? Theme.ErrorText : busy ? Theme.Amber : Theme.Accent, One | TextFormatFlags.Right | TextFormatFlags.EndEllipsis);

            // Status bar
            Fill(g, Theme.Panel2, 0, h - Foot, w, Foot);
            Fill(g, Theme.Border, 0, h - Foot, w, 1);
            using (var pen = new Pen(Theme.Border)) g.DrawRectangle(pen, 0, 0, w - 1, h - 1);

            if (_tab == 1) PaintGames(g, w, h);
            else if (_tab == 2) PaintSaves(g, w, h);
            else if (_tab == 3) PaintFps(g, w, h);
            else PaintOverview(g, w, h);
            Grip(g, w, h);
        }

        void PaintOverview(Graphics g, int w, int h)
        {
            Fill(g, Theme.Panel, 1, Head, w - 2, NumsH - 1);
            Fill(g, Theme.Border, 1, GraphY - 1, w - 2, 1);
            int x = 11;
            var numbers = Numbers();
            for (int i = 0; i < numbers.Count; i++)
            {
                var n = numbers[i];
                x = Piece(g, n.Before, Theme.Ui, Theme.Dim, x, w);
                x = Piece(g, n.Bold, Theme.UiBold, n.Tone, x, w);
                x = Piece(g, n.After, Theme.Ui, Theme.Dim, x, w) + 10;
                if (i < numbers.Count - 1) Fill(g, Theme.Border, x, Head, 1, NumsH - 1);
                x += 11;
            }
            Fill(g, Theme.Border, 1, GraphY + GraphH, w - 2, 1);
            FilterBox(g, Edge, ToolY + (ToolH - BarH) / 2, ToolFilterW(w));
            Fill(g, Theme.Border, 1, LogY - 1, w - 2, 1);

            var nets = new List<string>();
            foreach (var n in Program.Allow) nets.Add(Program.Show(n.ToString()));
            string allowed = "v" + Program.Version + ", " + T("allowed {0}", nets.Count > 0 ? nets[0] : "-") + (nets.Count > 1 ? " " + T("+{0} more", nets.Count - 1) : "");
            FootText(g, w, h, Program.Show(Log.FilePath), allowed, Theme.Dim, TextFormatFlags.PathEllipsis);
        }

        /// <summary>Status bar: what matters at the right is shown in full, the left text gives way.</summary>
        static void FootText(Graphics g, int w, int h, string left, string right, Color tone, TextFormatFlags cut)
        {
            int rw = right.Length > 0 ? WideOf(g, right, Theme.Ui) : -12;
            TextRenderer.DrawText(g, right, Theme.Ui, new Rectangle(w - 20 - rw, h - Foot + 1, Math.Max(0, rw), Foot - 2), tone, One);
            TextRenderer.DrawText(g, left, Theme.Ui, new Rectangle(8, h - Foot + 1, Math.Max(0, w - 40 - rw), Foot - 2), Theme.Dim, One | cut);
        }

        static int Piece(Graphics g, string text, Font f, Color c, int x, int w)
        {
            if (text.Length == 0) return x;
            TextRenderer.DrawText(g, text, f, new Rectangle(x, Head, Math.Max(0, w - x - 4), NumsH - 1), c, One | TextFormatFlags.EndEllipsis);
            return x + WideOf(g, text, f);
        }

        static void Fill(Graphics g, Color c, int x, int y, int w, int h)
        {
            using (var b = new SolidBrush(c)) g.FillRectangle(b, x, y, w, h);
        }

        static void Grip(Graphics g, int w, int h)
        {
            using (var pen = new Pen(Theme.Faint))
                for (int i = 0; i < 3; i++) g.DrawLine(pen, w - 4 - i * 4, h - 3, w - 3, h - 4 - i * 4);
        }

        void FilterBox(Graphics g, int x, int y, int w)
        {
            Fill(g, Theme.Deep, x, y, w, BarH);
            using (var pen = new Pen(_filter.Focused ? Theme.Accent : Theme.Edge)) g.DrawRectangle(pen, x, y, w - 1, BarH - 1);
        }

        protected override void OnActivated(EventArgs e) { base.OnActivated(e); Invalidate(); }
    }
}
