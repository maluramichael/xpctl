using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using static XpServer.Lang;

namespace XpServer.Ui
{
    /// <summary>Tab FPS: screenshot folder, keys, exceptions, the number of the running game and the last messages (see <see cref="Fps"/>).</summary>
    public partial class Dashboard
    {
        /// <summary>One message, an object of its own: two of them may have the same text.</summary>
        sealed class Note { public int No; public string Text; }

        Check _fpsOn;
        Chip _shotPick;
        Field _shotDir, _keyShot, _keyOverlay, _black;
        TableList<Note> _notes;
        const int FpsBandH = 62, FpsBandY = Head + 3 * (BarH + 5) + 7, NotesY = FpsBandY + FpsBandH;

        void InitFps()
        {
            string dir = T("Screenshot folder:"), shot = T("Screenshot key:"), black = T("No counter in:"), key = T("Counter key:");
            int lw = Field.Wide(dir, shot, black);
            _shotDir = new Field(dir, false, lw);
            _keyShot = new Field(shot, false, lw);
            _keyOverlay = new Field(key, false, Field.Wide(key));
            _black = new Field(black, false, lw);
            _fpsOn = new Check(T("FPS counter in the game"));
            _fpsOn.Click += (s, e) => { Fps.Enabled = _fpsOn.Checked; Invalidate(); };
            _shotPick = new Chip(T("Choose ..."), false);
            _shotPick.Click += (s, e) => PickShotDir();
            _tips.SetToolTip(_black.Box, T("Exe names, separated by ;"));
            _tips.SetToolTip(_keyShot.Box, T("A name like F10, F11, Scroll or Pause, or off"));
            _tips.SetToolTip(_keyOverlay.Box, T("A name like F10, F11, Scroll or Pause, or off"));
            foreach (var f in new[] { _shotDir, _keyShot, _keyOverlay, _black })
            {
                f.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveFps(); } };
                f.Box.Leave += (s, e) => SaveFps();
            }
            _notes = new TableList<Note>(new Table<Note>(new Column<Note> { Title = T("Last messages"), Text = n => Program.Show(Say(n.Text)), Order = (a, b) => a.No.CompareTo(b.No) }) { Down = true })
            {
                Empty = T("No messages yet."),
            };
            _notes.CellColor = (r, c) => r < _notes.Data.Rows.Count && Bad(_notes.Data.Rows[r].Text) ? Theme.ErrorText : Theme.Text;
            var m = DarkMenu.New();
            m.Items.Add(DarkMenu.Copy(_notes.CopyRows));
            m.Opening += (s, e) => e.Cancel = _notes.Current == null;
            _notes.ContextMenuStrip = m;
            Fps.Changed += OnFpsChanged;
        }

        static bool Bad(string text) { return text.IndexOf("nicht", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("fehl", StringComparison.OrdinalIgnoreCase) >= 0; }

        void OnFpsChanged() { OnUi(() => { if (_tab == 3) { ReadNotes(); Invalidate(); } }); }

        void ReadFps()
        {
            _fpsOn.Checked = Fps.Enabled;
            _shotDir.Box.Text = Program.Show(Fps.ShotDir ?? "");
            _keyShot.Box.Text = Say(Fps.KeyName(Fps.KeyShot));
            _keyOverlay.Box.Text = Say(Fps.KeyName(Fps.KeyOverlay));
            _black.Box.Text = Fps.Blacklist;
            ReadNotes();
        }

        void ReadNotes()
        {
            var l = new List<Note>();
            lock (Fps.Recent) foreach (var t in Fps.Recent) l.Add(new Note { No = l.Count, Text = t });
            _notes.SetData(l, false);
        }

        void LayoutFps(int w, int h)
        {
            int y = Head + 6, step = BarH + 5, bw = WideFor(_shotPick.Text);
            _shotPick.SetBounds(w - Edge - bw, y, bw, BarH);
            _shotDir.SetBounds(Edge, y, _shotPick.Left - 5 - Edge, BarH);
            y += step;
            int keyW = 74, label = Field.Wide(_shotDir.Text, _keyShot.Text, _black.Text);
            _keyShot.SetBounds(Edge, y, label + keyW, BarH);
            _keyOverlay.SetBounds(_keyShot.Right + 14, y, Field.Wide(_keyOverlay.Text) + keyW, BarH);
            _fpsOn.SetBounds(_keyOverlay.Right + 16, y, _fpsOn.Wide, BarH);
            y += step;
            _black.SetBounds(Edge, y, w - 2 * Edge, BarH);
            _notes.SetBounds(1, NotesY, w - 2, h - Foot - NotesY);
        }

        void SaveFps()
        {
            if (Program.Opt.Demo) return;            // the fields show neutral values
            try
            {
                string dir = Ops.SaveBackup.CleanTarget(_shotDir.Box.Text);
                if (dir != (Fps.ShotDir ?? ""))
                {
                    Fps.ShotDir = dir;
                    Log.Write("  Screenshot-Ordner: " + (Fps.ShotDir ?? "(keiner)"), LogKind.System);
                }
                int ks = Fps.ParseKey(_keyShot.Box.Text), ko = Fps.ParseKey(_keyOverlay.Box.Text);
                if (ks != 0 && ks == ko) throw new OpError("Screenshot- und Anzeige-Taste müssen verschieden sein");
                if (ks != Fps.KeyShot) Fps.KeyShot = ks;
                if (ko != Fps.KeyOverlay) Fps.KeyOverlay = ko;
                string black = _black.Box.Text.Trim();
                if (black != Fps.Blacklist) Fps.Blacklist = black;
            }
            catch (Exception ex) { Dialogs.Error(Say(ex.Message)); }
            ReadFps();
            Invalidate();
        }

        void PickShotDir()
        {
            using (var d = new FolderBrowserDialog { Description = T("Folder for screenshots from games"), ShowNewFolderButton = true })
            {
                var cur = Fps.ShotDir;
                if (cur != null && cur.Length >= 2 && cur[1] == ':') d.SelectedPath = cur;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                _shotDir.Box.Text = d.SelectedPath;
                SaveFps();
            }
        }

        void PaintFps(Graphics g, int w, int h)
        {
            Fill(g, Theme.Deep, 1, FpsBandY, w - 2, FpsBandH - 1);
            Fill(g, Theme.Border, 1, FpsBandY, w - 2, 1);
            Fill(g, Theme.Border, 1, FpsBandY + FpsBandH - 1, w - 2, 1);
            var live = Fps.Current();
            int x = Digits(g, live != null ? Math.Min(999, live.Fps).ToString().PadLeft(3) : "   ", 12, FpsBandY + 11, 40) + 8;
            string what = live != null ? live.Exe + ", " + live.Api + ", " + T("{0} frames", live.Frames) :
                !Fps.Enabled ? T("The counter is off.") : !Fps.Hooked ? T("Hook not set (see the log).") :
                T("No game is being measured. The counter works with Direct3D 8/9, DirectDraw and OpenGL.");
            TextRenderer.DrawText(g, what, live != null ? Theme.UiBold : Theme.Ui, new Rectangle(x, FpsBandY + 12, w - x - 10, 18), live != null ? Theme.Text : Theme.Dim, One | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, T("Probe: {0}", Say(Fps.ProbeText)), Theme.Ui, new Rectangle(x, FpsBandY + 32, w - x - 10, 18), Theme.Dim, One | TextFormatFlags.EndEllipsis);
            FootText(g, w, h, T("In the game: {0} moves the counter to the next corner or hides it, {1} saves a JPEG without it. In the terminal: xpctl.py fps",
                Say(Fps.KeyName(Fps.KeyOverlay)), Say(Fps.KeyName(Fps.KeyShot))), "", Theme.Dim, TextFormatFlags.EndEllipsis);
        }

        // Which of the segments a to g are on, bit 0 = a (top), then clockwise, g = the middle
        static readonly int[] Segments = { 0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F };

        /// <summary>Seven segment display like the counter in the game, returns the right edge. A blank shows only the dark segments.</summary>
        static int Digits(Graphics g, string text, int x, int y, int h)
        {
            int t = h / 9, w = h * 11 / 20, m = h / 2;
            Color off = Theme.Mix(Theme.Deep, Theme.Amber, 0.09f);
            foreach (char c in text)
            {
                int on = c >= '0' && c <= '9' ? Segments[c - '0'] : 0;
                var seg = new[] {
                    new Rectangle(t, 0, w - 2 * t, t), new Rectangle(w - t, t, t, m - t - t / 2), new Rectangle(w - t, m + t - t / 2, t, m - t - t / 2),
                    new Rectangle(t, h - t, w - 2 * t, t), new Rectangle(0, m + t - t / 2, t, m - t - t / 2), new Rectangle(0, t, t, m - t - t / 2),
                    new Rectangle(t, m - t / 2, w - 2 * t, t) };
                for (int i = 0; i < 7; i++) Fill(g, (on >> i & 1) != 0 ? Theme.Amber : off, x + seg[i].X, y + seg[i].Y, seg[i].Width, seg[i].Height);
                x += w + 6;
            }
            return x;
        }
    }
}
