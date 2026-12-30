using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using static XpServer.Lang;

namespace XpServer.Ui
{
    /// <summary>Hauptfenster (Look C, docs/design/look) mit vier Reitern: Übersicht (Zahlen, Aktivität, Live-Log als Tabelle),
    /// Spiele (bekannte Spiele, installierte und neueste Version, siehe <see cref="GameScan"/>) und
    /// Sicherung (Zielordner und Knopf für die Spielstand-Sicherung, siehe <see cref="Ops.SaveBackup"/>) und
    /// FPS (Anzeige im Spiel und Screenshots, siehe DashboardFps.cs und <see cref="Fps"/>).</summary>
    public partial class Dashboard : Form
    {
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        readonly LogView _log = new LogView();
        readonly TextBox _filter = new TextBox();
        readonly Label _hint = new Label { Text = T("Filter (Ctrl+F)"), AutoSize = false };
        readonly Chip _errors, _lock, _clear, _close, _min, _rescan, _pick, _go, _back;
        readonly Field _dest = new Field(T("TARGET FOLDER (drive or share, has to exist)"), false);
        List<Ops.SaveBackup.GameResult> _saveRows;
        string _saveState = "";                     // Zustand des Zielordners, im Hintergrund geprüft
        Color _saveTone = Theme.Faint;
        volatile bool _saveLoading;
        readonly FlatTab[] _tabs = { new FlatTab(T("Overview")), new FlatTab(T("Games")), new FlatTab(T("Backup")), new FlatTab("FPS") };
        readonly ActivityGraph _graph;
        readonly ToolTip _tips = new ToolTip();
        readonly GamesView _games = new GamesView();
        int _tab;                                   // 0 Übersicht, 1 Spiele, 2 Sicherung, 3 FPS
        readonly string[] _filters = { "", "", "", "" };    // Filtertext je Reiter
        volatile bool _scanning;
        GameScanResult _scan;
        readonly Timer _tick = new Timer { Interval = 1000 };
        // Lines from top to bottom: title bar, numbers, graph, tool bar, list, status bar. The other tabs keep Pad, Gap and Inner.
        const int Pad = 10, Gap = 10, Inner = 12, Head = 28, NumsH = 24, GraphH = 46, ToolH = 29, BarH = 21, Foot = 21, Btn = 26;
        static int CardsY { get { return Head + Gap; } }
        const int GraphY = Head + NumsH, ToolY = GraphY + GraphH + 1, LogY = ToolY + ToolH + 1;
        static int SaveGoY { get { return CardsY + 46 + 28 + Gap; } }     // unter Feld und Zustandszeile
        const int BackW = 130;                                             // Knopf Zurückholen
        static int SaveListY { get { return SaveGoY + 44 + Gap + 4; } }
        const int FilterW = 236, LogInset = 4, ClearW = 110;

        public Dashboard(Activity act)
        {
            _graph = new ActivityGraph(act);
            Text = "xpserver";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(840, 560);
            MinimumSize = new Size(640, 380);
            var wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - Pad, wa.Bottom - Height - Pad);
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
            _filter.TextChanged += (s, e) =>
            {
                if (_tab == 1) _games.SetFilter(_filter.Text); else _log.SetFilter(_filter.Text, _errors.On);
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
            _rescan = new Chip(T("Check again"), false) { Visible = false };
            _rescan.Click += (s, e) => StartScan();
            _games.Visible = false;
            _pick = new Chip(T("Choose ..."), false) { Visible = false };
            _pick.Click += (s, e) => PickTarget();
            _go = new Chip(T("Back up save games"), true) { On = true, Visible = false, Face = Theme.Title };
            _go.Click += (s, e) => StartBackup();
            _back = new Chip(T("Restore ..."), false) { Visible = false };
            _back.Click += (s, e) => { SaveTarget(); using (var d = new RestoreDialog()) d.ShowDialog(this); LoadSave(); };
            _dest.Visible = false;
            _dest.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveTarget(); } };
            _dest.Box.Leave += (s, e) => SaveTarget();
            Ops.SaveBackup.Finished += OnBackupFinished;

            InitFps();
            // The order is the order of the Tab key
            Controls.AddRange(_tabs);
            Controls.AddRange(new Control[] { _graph, _hint, _filter, _errors, _lock, _clear, _rescan, _log, _games, _dest, _pick, _go, _back, _min, _close });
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
            if (_tab == 3 || _tab == 2 && Ops.SaveBackup.Running != null || _scanning) Invalidate();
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

        void SetTab(int t)
        {
            if (t == _tab) return;
            _filters[_tab] = _filter.Text;
            _tab = t;
            _shown = null;
            if (!_tabs[t].Focused) _tabs[t].Focus();    // before the focused control disappears, otherwise it goes to the first tab and selects that
            _log.Visible = _errors.Visible = _lock.Visible = _clear.Visible = _graph.Visible = t == 0;
            _games.Visible = _rescan.Visible = t == 1;
            _dest.Visible = _pick.Visible = _go.Visible = _back.Visible = t == 2;
            ShowFps(t == 3);
            _filter.Visible = t < 2;
            _filter.Text = _filters[t];
            UpdateHint();
            Layout2();
            if (t == 1 && _scan == null) StartScan();
            if (t == 2) { _dest.Box.Text = Ops.SaveBackup.Target ?? ""; LoadSave(); }
        }

        // ---------- Sicherung ----------

        void OnBackupFinished(Ops.SaveBackup.Job j) { OnUi(LoadSave); }

        /// <summary>Spiele, Spielstand-Ordner, letztes Zip und Zustand des Zielordners im Hintergrund lesen
        /// (Directory.Exists kann bei getrennten Netzlaufwerken lange hängen, nie auf dem UI-Thread).</summary>
        void LoadSave()
        {
            if (_saveLoading) return;
            _saveLoading = true;
            _saveState = T("checking the target folder ...");
            _saveTone = Theme.Faint;
            Invalidate();
            new System.Threading.Thread(() =>
            {
                string state; Color tone; List<Ops.SaveBackup.GameResult> rows = null;
                try
                {
                    string t = Ops.SaveBackup.Target;
                    if (t == null) { state = T("No target folder set yet."); tone = Theme.Amber; }
                    else if (System.IO.Directory.Exists(t)) { state = T("The folder is there. Every game gets a subfolder in it."); tone = Theme.Accent; }
                    else { state = T("Not there right now (drive connected, share reachable?). A backup would stop."); tone = Theme.Red; }
                    rows = Ops.SaveBackup.Run(null, null, true, false, false).Games;
                }
                catch (Exception ex) { state = T("Error: {0}", Say(ex.Message)); tone = Theme.Red; }
                OnUi(() => { _saveState = state; _saveTone = tone; if (rows != null) _saveRows = rows; _saveLoading = false; Invalidate(); });
            }) { IsBackground = true, Name = "sicherung-übersicht" }.Start();
        }

        void SaveTarget()
        {
            string want = _dest.Box.Text.Trim();
            if (want == (Ops.SaveBackup.Target ?? "")) return;
            try { Ops.SaveBackup.Target = Ops.SaveBackup.CleanTarget(want); }
            catch (Exception ex) { Dialogs.Error(Say(ex.Message)); _dest.Box.Text = Ops.SaveBackup.Target ?? ""; return; }
            _dest.Box.Text = Ops.SaveBackup.Target ?? "";
            Log.Write("  Zielordner der Sicherung: " + (Ops.SaveBackup.Target ?? "(keiner)"), LogKind.System);
            LoadSave();
        }

        void PickTarget()
        {
            using (var d = new FolderBrowserDialog { Description = T("Target folder for the save game backup"), ShowNewFolderButton = true })
            {
                var cur = Ops.SaveBackup.Target;
                if (cur != null && cur.Length >= 2 && cur[1] == ':') d.SelectedPath = cur;   // kein Netzpfad: der würde hier hängen
                if (d.ShowDialog(this) != DialogResult.OK) return;
                _dest.Box.Text = d.SelectedPath;
                SaveTarget();
            }
        }

        void StartBackup()
        {
            SaveTarget();
            new System.Threading.Thread(() =>
            {
                try { Ops.SaveBackup.Run(null, null, false, false, true); }
                catch (OpError ex) { OnUi(() => Dialogs.Error(Say(ex.Message))); }
                catch (Exception ex) { OnUi(() => Dialogs.Error(T("Backup failed: {0}", ex.Message))); }
            }) { IsBackground = true, Name = "sicherung" }.Start();
        }

        /// <summary>Spiele suchen und im Hintergrund prüfen (niedrigste Priorität, pausiert bei Vollbild).</summary>
        void StartScan()
        {
            if (_scanning) return;
            _scanning = true;
            _games.SetMessage(T("Searching for games ..."));
            Invalidate();
            var t = new System.Threading.Thread(() =>
            {
                try
                {
                    GameScan.Run(true, () => IsDisposed, Desk.FullscreenActive,
                        res => OnUi(() => { _scan = res; _games.SetRows(res.Rows); Invalidate(); }),
                        row => OnUi(() => { _games.RowChanged(); Invalidate(new Rectangle(0, CardsY, Width, BarH)); }));
                }
                catch (Exception ex)
                {
                    Log.Write("  Spiele-Scan fehlgeschlagen: " + ex.Message, LogKind.Error);
                    OnUi(() => _games.SetMessage(T("Error: {0}", Say(ex.Message))));
                }
                finally
                {
                    _scanning = false;
                    OnUi(() => Invalidate());
                }
            }) { IsBackground = true, Priority = System.Threading.ThreadPriority.Lowest, Name = "spiele-scan" };
            t.SetApartmentState(System.Threading.ApartmentState.STA);   // Verknüpfungen lesen geht über COM
            t.Start();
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
            if (_tab == 0) _log.TakeFocus();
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
            else if (k == Keys.Down && _filter.Focused && _tab == 0) { _log.TakeFocus(); return true; }
            if (to < 0) return base.ProcessCmdKey(ref m, k);
            _tabs[to].Checked = true;
            return true;
        }

        /// <summary>The wheel works over the list, also while the filter has the focus.</summary>
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (_tab == 0 && !_log.HasFocus) _log.ScrollBy(-Math.Sign(e.Delta) * 3);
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
            if (_tab == 3) { LayoutFps(w, h); Invalidate(); return; }
            if (_tab == 2)
            {
                _dest.SetBounds(Pad, CardsY, w - 2 * Pad - 110 - 8, 46);
                _pick.SetBounds(w - Pad - 110, CardsY + 16, 110, 29);
                _go.SetBounds(Pad, SaveGoY, 240, 44);
                _back.SetBounds(w - Pad - BackW, SaveGoY + 7, BackW, 30);
                Invalidate();
                return;
            }
            if (_tab == 1)
            {
                int gy = CardsY + 4;
                _filter.SetBounds(Pad + 6, gy, FilterW - 12, 14);
                _hint.SetBounds(Pad + 5, gy, FilterW - 12, 14);
                _rescan.SetBounds(w - Pad - ClearW, CardsY, ClearW, BarH);
                int top = CardsY + BarH + Gap;
                _games.SetBounds(Pad + LogInset, top + LogInset, w - 2 * Pad - 2 * LogInset, h - Foot - Gap - top - 2 * LogInset);
                Invalidate();
                return;
            }
            _graph.SetBounds(1, GraphY, w - 2, GraphH);
            int by = ToolY + (ToolH - BarH) / 2, x = 7 + ToolFilterW(w) + 5;
            _filter.SetBounds(7 + 6, by + 4, ToolFilterW(w) - 12, 14);
            _hint.SetBounds(7 + 5, by + 4, ToolFilterW(w) - 12, 14);
            _errors.SetBounds(x, by, WideFor(T("Errors only")), BarH);
            x = w - 7 - WideFor(T("Clear"));
            _clear.SetBounds(x, by, WideFor(T("Clear")), BarH);
            int lockW = Math.Max(WideFor(T("Lock")), WideFor(T("Locked")));
            _lock.SetBounds(x - 5 - lockW, by, lockW, BarH);
            _log.SetBounds(1, LogY, w - 2, h - Foot - LogY);
            Invalidate();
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
            const TextFormatFlags one = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;

            // Title bar
            Fill(g, Theme.Panel2, 0, 0, w, Head - 1);
            Fill(g, Theme.Border, 0, Head - 1, w, 1);
            bool busy = Server.ActiveOps > 0;
            using (var ico = IconMaker.Draw(16, Server.Locked ? TrayState.Locked : busy ? TrayState.Busy : TrayState.Idle, 0)) g.DrawImage(ico, 8, 6, 16, 16);
            int x = 29;
            TextRenderer.DrawText(g, "xpserver", Theme.UiBold, new Rectangle(x, 1, 100, Head - 2), Theme.Text, one);
            x += WideOf(g, "xpserver", Theme.UiBold) + 6;
            TextRenderer.DrawText(g, Machine(), Theme.Ui, new Rectangle(x, 1, 200, Head - 2), Theme.Dim, one);
            int left = _tabs[_tabs.Length - 1].Right + 6;
            TextRenderer.DrawText(g, State(), Theme.Ui, new Rectangle(left, 1, _min.Left - 8 - left, Head - 2),
                Server.Locked ? Theme.ErrorText : busy ? Theme.Amber : Theme.Accent, one | TextFormatFlags.Right | TextFormatFlags.EndEllipsis);

            // Status bar
            Fill(g, Theme.Panel2, 0, h - Foot, w, Foot);
            Fill(g, Theme.Border, 0, h - Foot, w, 1);
            using (var pen = new Pen(Theme.Border)) g.DrawRectangle(pen, 0, 0, w - 1, h - 1);

            if (_tab == 1) PaintGames(g, w, h);
            else if (_tab == 2) PaintSave(g, w, h);
            else if (_tab == 3) PaintFps(g, w, h);
            else PaintOverview(g, w, h, one);
            Grip(g, w, h);
        }

        void PaintOverview(Graphics g, int w, int h, TextFormatFlags one)
        {
            Fill(g, Theme.Panel, 1, Head, w - 2, NumsH - 1);
            Fill(g, Theme.Border, 1, GraphY - 1, w - 2, 1);
            int x = 11;
            var numbers = Numbers();
            for (int i = 0; i < numbers.Count; i++)
            {
                var n = numbers[i];
                x = Piece(g, n.Before, Theme.Ui, Theme.Dim, x, w, one);
                x = Piece(g, n.Bold, Theme.UiBold, n.Tone, x, w, one);
                x = Piece(g, n.After, Theme.Ui, Theme.Dim, x, w, one) + 10;
                if (i < numbers.Count - 1) Fill(g, Theme.Border, x, Head, 1, NumsH - 1);
                x += 11;
            }
            Fill(g, Theme.Border, 1, GraphY + GraphH, w - 2, 1);
            FilterBox(g, 7, ToolY + (ToolH - BarH) / 2, ToolFilterW(w));
            Fill(g, Theme.Border, 1, LogY - 1, w - 2, 1);

            var nets = new List<string>();
            foreach (var n in Program.Allow) nets.Add(Program.Show(n.ToString()));
            string allowed = "v" + Program.Version + ", " + T("allowed {0}", nets.Count > 0 ? nets[0] : "-") + (nets.Count > 1 ? " " + T("+{0} more", nets.Count - 1) : "");
            int aw = WideOf(g, allowed, Theme.Ui);
            TextRenderer.DrawText(g, allowed, Theme.Ui, new Rectangle(w - 20 - aw, h - Foot + 1, aw, Foot - 2), Theme.Dim, one);
            TextRenderer.DrawText(g, Program.Show(Log.FilePath), Theme.Ui, new Rectangle(8, h - Foot + 1, w - 40 - aw, Foot - 2), Theme.Dim, one | TextFormatFlags.PathEllipsis);
        }

        static int Piece(Graphics g, string text, Font f, Color c, int x, int w, TextFormatFlags flags)
        {
            if (text.Length == 0) return x;
            TextRenderer.DrawText(g, text, f, new Rectangle(x, Head, Math.Max(0, w - x - 4), NumsH - 1), c, flags | TextFormatFlags.EndEllipsis);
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

        /// <summary>Spiele-Reiter: Filter, Zähler je Status, Liste, Datenbank-Stand im Fuß.</summary>
        void PaintGames(Graphics g, int w, int h)
        {
            int inner = w - 2 * Pad;
            FilterBox(g, Pad, CardsY, FilterW);
            var res = _scan;
            int x = Pad + FilterW + 14;
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;
            if (res != null)
            {
                var n = new Dictionary<string, int>();
                foreach (var r in res.Rows) { int c; n.TryGetValue(r.Status, out c); n[r.Status] = c + 1; }
                foreach (var st in new[] { "patch", "unklar", "aktuell", "fehlt", "unbekannt" })
                {
                    int c;
                    if (!n.TryGetValue(st, out c)) continue;
                    string t = c + " " + GamesView.Label(st);
                    var sz = TextRenderer.MeasureText(g, t, Theme.UiBold, Size.Empty, TextFormatFlags.NoPadding);
                    Color tone = GamesView.Tone(st);
                    using (var b = new SolidBrush(tone)) g.FillEllipse(b, x, CardsY + BarH / 2 - 3, 6, 6);
                    TextRenderer.DrawText(g, t, Theme.UiBold, new Rectangle(x + 10, CardsY, sz.Width + 2, BarH), tone, flags);
                    x += sz.Width + 24;
                }
            }
            string state = _scanning ? (res == null ? T("searching ...") : res.Pending > 0 ? (Desk.FullscreenActive() ? T("paused (fullscreen)") : T("checking md5, {0} open", res.Pending)) : "") :
                           res != null ? T("checked {0}", res.When.ToString("HH:mm")) : "";
            if (state != "")
                TextRenderer.DrawText(g, state, Theme.Small, new Rectangle(x, CardsY, Math.Max(10, w - Pad - ClearW - 12 - x), BarH), Theme.Faint,
                    flags | TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
            int top = CardsY + BarH + Gap;
            Surface(g, new RectangleF(Pad, top, inner, h - Foot - Gap - top));
            string foot = res == null ? T("The game database is loaded with the first check.") :
                T("Database: as of {0} ({1}, {2} exes). Searched in the GOG registry, registry hints and desktop shortcuts; unknown exes are not checked.",
                    res.Db.Stand, Say(res.Db.Source), res.Db.All.Count);
            TextRenderer.DrawText(g, foot, Theme.Small, new Rectangle(Pad, h - Foot, inner - 20, Foot), Theme.Faint,
                TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
        }

        /// <summary>Sicherungs-Reiter: Zustand des Zielordners, Knopf, Liste der Spiele mit Ordner und letztem Zip.</summary>
        void PaintSave(Graphics g, int w, int h)
        {
            int inner = w - 2 * Pad;
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, _saveState, Theme.Ui, new Rectangle(Pad + 1, CardsY + 52, inner, 16), _saveTone, flags);
            var run = Ops.SaveBackup.Running;
            string side = run != null ? T("Backup is running (since {0}) ...", run.When.ToString("HH:mm:ss")) :
                T("One zip per game: <game>\\<game>_YYYY-MM-DD_hh-mm-ss.zip, only if something changed. At most {0} per game, older ones are deleted.", SaveZips.Keep);
            TextRenderer.DrawText(g, side, Theme.Ui, new Rectangle(Pad + 240 + 16, SaveGoY, inner - 256 - BackW - 16, 44), run != null ? Theme.Amber : Theme.Dim,
                flags | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            int top = SaveListY;
            Surface(g, new RectangleF(Pad, top, inner, h - Foot - Gap - top));
            int y = top + Inner;
            TextRenderer.DrawText(g, T("GAMES WITH KNOWN SAVE FOLDERS"), Theme.Small, new Point(Pad + Inner, y), Theme.Dim, TextFormatFlags.NoPadding);
            y += 20;
            if (_saveRows == null)
                TextRenderer.DrawText(g, T("reading ..."), Theme.Ui, new Point(Pad + Inner, y), Theme.Faint, TextFormatFlags.NoPadding);
            else
                foreach (var r in _saveRows)
                {
                    if (y + 34 > h - Foot - Gap) break;
                    bool inst = r.Status == "installiert";
                    Color c = inst ? Theme.Accent : r.Status == "fehler" ? Theme.Red : Theme.Faint;
                    using (var b = new SolidBrush(c)) g.FillEllipse(b, Pad + Inner, y + 4, 7, 7);
                    TextRenderer.DrawText(g, r.Title, Theme.UiBold, new Rectangle(Pad + Inner + 16, y, 260, 16), Theme.Text, flags);
                    string last = r.Zip != null ? T("last {0}", System.IO.Path.GetFileName(r.Zip)) : inst ? T("not backed up yet") : Say(r.Status);
                    TextRenderer.DrawText(g, last, Theme.Ui, new Rectangle(w - Pad - Inner - 300, y, 300, 16), r.Zip != null ? Theme.Dim : Theme.Faint,
                        flags | TextFormatFlags.Right);
                    string sub = inst ? Program.Show(r.SaveDir) + "  ·  " + (r.Files == 1 ? T("1 file") : T("{0} files", r.Files)) + (r.Version != null ? "  ·  " + r.Version : "") :
                                 Say(r.Error ?? "");
                    TextRenderer.DrawText(g, sub, Theme.Small, new Rectangle(Pad + Inner + 16, y + 17, inner - 2 * Inner - 16, 13), Theme.Faint,
                        flags | TextFormatFlags.PathEllipsis);
                    y += 36;
                }
            TextRenderer.DrawText(g, T("Also as a command: xpctl.py saves backup | restore  ·  save folders from save-locations.json"), Theme.Small,
                new Rectangle(Pad, h - Foot, inner - 20, Foot), Theme.Faint, TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
        }

        /// <summary>Area of a tab: one colour, square, 1 px border.</summary>
        static void Surface(Graphics g, RectangleF r)
        {
            Fill(g, Theme.Panel, (int)r.X, (int)r.Y, (int)r.Width, (int)r.Height);
            using (var pen = new Pen(Theme.Border)) g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
        }

        protected override void OnActivated(EventArgs e) { base.OnActivated(e); Invalidate(); }
    }
}
