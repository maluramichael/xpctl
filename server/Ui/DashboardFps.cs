using System;
using System.Drawing;
using System.Windows.Forms;

namespace XpServer.Ui
{
    /// <summary>Reiter FPS: Anzeige an/aus, Screenshot-Ordner, Tasten, Ausnahmen, Zustand und letzte Meldungen.</summary>
    public partial class Dashboard
    {
        Chip _tabFps, _fpsOn, _shotPick;
        readonly Field _shotDir = new Field("SCREENSHOT-ORDNER (muss es geben, wird nicht angelegt)", false);
        readonly Field _keyShot = new Field("SCREENSHOT-TASTE", false);
        readonly Field _keyOverlay = new Field("ANZEIGE-TASTE (Ecke, aus)", false);
        readonly Field _black = new Field("OHNE ANZEIGE (Exe-Namen, mit ; getrennt)", false);
        static int FpsRow2 { get { return CardsY + 46 + Gap; } }
        static int FpsListY { get { return FpsRow2 + 46 + Gap + 4; } }

        void InitFps()
        {
            _tabFps = new Chip("FPS", true);
            _tabFps.Click += (s, e) => SetTab(3);
            _fpsOn = new Chip("Anzeige an", true) { Visible = false };
            _fpsOn.Click += (s, e) => { Fps.Enabled = !Fps.Enabled; _fpsOn.On = Fps.Enabled; Invalidate(); };
            _shotPick = new Chip("Wählen ...", false) { Visible = false };
            _shotPick.Click += (s, e) => PickShotDir();
            foreach (var f in new[] { _shotDir, _keyShot, _keyOverlay, _black })
            {
                var field = f;
                field.Visible = false;
                field.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveFps(); } };
                field.Box.Leave += (s, e) => SaveFps();
            }
            Fps.Changed += OnFpsChanged;
            Controls.AddRange(new Control[] { _tabFps, _fpsOn, _shotPick, _shotDir, _keyShot, _keyOverlay, _black });
        }

        void OnFpsChanged() { OnUi(() => { if (_tab == 3) Invalidate(); }); }

        void ShowFps(bool on)
        {
            _fpsOn.Visible = _shotPick.Visible = _shotDir.Visible = _keyShot.Visible = _keyOverlay.Visible = _black.Visible = on;
            if (!on) return;
            _fpsOn.On = Fps.Enabled;
            _shotDir.Box.Text = Fps.ShotDir ?? "";
            _keyShot.Box.Text = Fps.KeyName(Fps.KeyShot);
            _keyOverlay.Box.Text = Fps.KeyName(Fps.KeyOverlay);
            _black.Box.Text = Fps.Blacklist;
        }

        void LayoutFps(int w, int h)
        {
            _shotDir.SetBounds(Pad, CardsY, w - 2 * Pad - 110 - 8, 46);
            _shotPick.SetBounds(w - Pad - 110, CardsY + 16, 110, 29);
            int y = FpsRow2;
            _keyShot.SetBounds(Pad, y, 150, 46);
            _keyOverlay.SetBounds(Pad + 160, y, 170, 46);
            _black.SetBounds(Pad + 340, y, w - 2 * Pad - 340 - 150 - 10, 46);
            _fpsOn.SetBounds(w - Pad - 150, y + 16, 150, 29);
        }

        void SaveFps()
        {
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
            catch (Exception ex) { Dialogs.Error(ex.Message); }
            ShowFps(true);
            Invalidate();
        }

        void PickShotDir()
        {
            using (var d = new FolderBrowserDialog { Description = "Ordner für Screenshots aus Spielen", ShowNewFolderButton = true })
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
            int inner = w - 2 * Pad;
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            int top = FpsListY;
            Surface(g, new RectangleF(Pad, top, inner, h - Foot - top));
            int x = Pad + Inner, y = top + Inner;

            TextRenderer.DrawText(g, "LAUFENDES SPIEL", Theme.Small, new Point(x, y), Theme.Dim, TextFormatFlags.NoPadding);
            y += 18;
            var live = Fps.Current();
            if (live != null)
            {
                string fps = live.Fps.ToString();
                TextRenderer.DrawText(g, fps, Theme.Big, new Point(x, y), Theme.Amber, TextFormatFlags.NoPadding);
                int fw = TextRenderer.MeasureText(g, fps, Theme.Big, Size.Empty, TextFormatFlags.NoPadding).Width;
                TextRenderer.DrawText(g, "FPS  ·  " + live.Exe + "  ·  " + live.Api + "  ·  " + live.Frames + " Bilder", Theme.Ui,
                    new Rectangle(x + fw + 10, y + 6, inner - fw - 2 * Inner - 10, 16), Theme.Text, flags);
            }
            else
            {
                string why = !Fps.Enabled ? "Anzeige ist aus." : !Fps.Hooked ? "Hook nicht gesetzt (siehe Log)." :
                    "Gerade misst kein Spiel. Die Anzeige erscheint, sobald ein Spiel mit Direct3D 8/9, DirectDraw oder OpenGL ein Bild zeigt.";
                TextRenderer.DrawText(g, why, Theme.Ui, new Rectangle(x, y + 6, inner - 2 * Inner, 16), Theme.Faint, flags);
            }
            y += 40;

            TextRenderer.DrawText(g, "LETZTE MELDUNGEN", Theme.Small, new Point(x, y), Theme.Dim, TextFormatFlags.NoPadding);
            y += 18;
            string[] recent;
            lock (Fps.Recent) recent = Fps.Recent.ToArray();
            if (recent.Length == 0)
                TextRenderer.DrawText(g, "keine", Theme.Ui, new Point(x, y), Theme.Faint, TextFormatFlags.NoPadding);
            for (int i = recent.Length - 1; i >= 0 && y + 18 < h - Foot - 40; i--, y += 18)
            {
                bool bad = recent[i].IndexOf("nicht", StringComparison.OrdinalIgnoreCase) >= 0 || recent[i].IndexOf("fehl", StringComparison.OrdinalIgnoreCase) >= 0;
                TextRenderer.DrawText(g, recent[i], Theme.Ui, new Rectangle(x, y, inner - 2 * Inner, 16), bad ? Theme.Red : Theme.Text, flags | TextFormatFlags.PathEllipsis);
            }

            TextRenderer.DrawText(g, "Probe: " + Fps.ProbeText, Theme.Small, new Rectangle(x, h - Foot - 24, inner - 2 * Inner, 14), Theme.Faint, flags);
            TextRenderer.DrawText(g, "Im Spiel: " + Fps.KeyName(Fps.KeyOverlay) + " wechselt die Ecke (oben links, oben rechts, unten rechts, unten links, aus), " +
                Fps.KeyName(Fps.KeyShot) + " speichert ein JPEG ohne Anzeige: <exe>_JJJJ-MM-TT_hh-mm-ss.jpg. Live im Terminal: xpctl.py fps",
                Theme.Small, new Rectangle(Pad, h - Foot, inner - 20, Foot), Theme.Faint, flags | TextFormatFlags.VerticalCenter);
        }
    }
}
