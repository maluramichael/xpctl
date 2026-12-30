using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using static XpServer.Lang;

namespace XpServer.Ui
{
    /// <summary>Tab Games: known games with installed and latest version (see <see cref="GameScan"/>), filter by text and state.</summary>
    public partial class Dashboard
    {
        readonly GamesView _games = new GamesView();
        readonly Panel _states = new Panel();       // a panel of their own: radio buttons with the same parent switch each other off
        Chip _rescan;
        string _state;                              // state of the chosen radio button, null = all
        volatile bool _scanning;
        GameScanResult _scan;

        void InitGames()
        {
            _rescan = new Chip(T("Check again"), false);
            _rescan.Click += (s, e) => StartScan();
            foreach (var x in new[] { null, "patch", "unklar", "unbekannt" })
            {
                string state = x;
                var o = new Option(state == null ? T("All") : Capital(GameTable.Label(state))) { Checked = state == null };
                o.SetBounds(_states.Controls.Count == 0 ? 0 : _states.Controls[_states.Controls.Count - 1].Right + 10, 0, o.Wide, BarH);
                o.CheckedChanged += (s, e) => { if (o.Checked) { _state = state; FilterGames(); } };
                _states.Controls.Add(o);
            }
            _states.BackColor = Theme.Bg;
            _states.Size = new Size(_states.Controls[_states.Controls.Count - 1].Right, BarH);
            _games.BackUp += StartBackup;
        }

        static string Capital(string s) { return char.ToUpper(s[0]) + s.Substring(1); }

        void FilterGames() { _games.SetFilter(_filter.Text, _state); }

        void LayoutGames(int w, int h)
        {
            int y = Head + (ToolH - BarH) / 2;
            _states.Location = new Point(LayoutFilter(w, y) + 5, y);
            _rescan.SetBounds(w - Edge - WideFor(_rescan.Text), y, WideFor(_rescan.Text), BarH);
            _games.SetBounds(1, PageY, w - 2, h - Foot - PageY);
        }

        /// <summary>Spiele suchen und im Hintergrund prüfen (niedrigste Priorität, pausiert bei Vollbild).</summary>
        void StartScan()
        {
            if (_scanning) return;
            _scanning = true;
            _games.SetMessage(T("Searching for games ..."));
            InvalidateFoot();
            var t = new System.Threading.Thread(() =>
            {
                try
                {
                    GameScan.Run(true, () => IsDisposed, Desk.FullscreenActive,
                        res => OnUi(() => { _scan = res; _games.SetData(res.Rows, false); InvalidateFoot(); }),
                        row => OnUi(() => { _games.Repaint(); InvalidateFoot(); }));
                }
                catch (Exception ex)
                {
                    Log.Write("  Spiele-Scan fehlgeschlagen: " + ex.Message, LogKind.Error);
                    OnUi(() => _games.SetMessage(T("Error: {0}", Say(ex.Message))));
                }
                finally
                {
                    _scanning = false;
                    OnUi(() => { _games.Build(false); InvalidateFoot(); });      // a state may have changed with the md5
                }
            }) { IsBackground = true, Priority = System.Threading.ThreadPriority.Lowest, Name = "spiele-scan" };
            t.SetApartmentState(System.Threading.ApartmentState.STA);   // Verknüpfungen lesen geht über COM
            t.Start();
        }

        void PaintGames(Graphics g, int w, int h)
        {
            FilterBox(g, Edge, Head + (ToolH - BarH) / 2, ToolFilterW(w));
            Fill(g, Theme.Border, 1, PageY - 1, w - 2, 1);
            var res = _scan;
            int x = 8, y = h - Foot + 1;
            if (res != null)
                foreach (var st in GameTable.States)
                {
                    int n = res.Rows.FindAll(r => r.Status == st).Count;
                    if (n == 0) continue;
                    string t = n.ToString(), label = GameTable.Label(st);
                    TextRenderer.DrawText(g, t, Theme.UiBold, new Rectangle(x, y, 40, Foot - 2), GamesView.Tone(st), One);
                    x += WideOf(g, t, Theme.UiBold) + 4;
                    TextRenderer.DrawText(g, label, Theme.Ui, new Rectangle(x, y, 120, Foot - 2), Theme.Dim, One);
                    x += WideOf(g, label, Theme.Ui) + 14;
                }
            string state = res == null ? (_scanning ? T("searching ...") : "") :
                _scanning ? (Desk.FullscreenActive() ? T("paused (fullscreen)") : T("checking md5, {0} open", res.Pending)) :
                T("checked {0}, database of {1}", res.When.ToString("HH:mm"), res.Db.Stand);
            TextRenderer.DrawText(g, state, Theme.Ui, new Rectangle(x, y, Math.Max(0, w - 20 - x), Foot - 2), _scanning ? Theme.Amber : Theme.Dim,
                One | TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
        }
    }
}
