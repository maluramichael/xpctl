using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using static XpServer.Lang;

namespace XpServer.Ui
{
    /// <summary>Tab Backup: target folder, button and the installed games with their newest zip (see <see cref="Ops.SaveBackup"/>).</summary>
    public partial class Dashboard
    {
        readonly SavesView _saves = new SavesView();
        Field _dest;
        Chip _pick, _go;
        string _saveState = "";                     // Zustand des Zielordners, im Hintergrund geprüft
        Color _saveTone = Theme.Dim;
        bool _saveLoading, _saveAgain;
        int _notInstalled;
        const int SavesY = Head + 2 * ToolH;

        void InitSaves()
        {
            _dest = new Field(T("Target folder:"), false, Field.Wide(T("Target folder:")));
            _dest.Box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SaveTarget(); } };
            _dest.Box.Leave += (s, e) => SaveTarget();
            _pick = new Chip(T("Choose ..."), false);
            _pick.Click += (s, e) => PickTarget();
            _go = new Chip(T("Back up save games"), true) { On = true };
            _go.Click += (s, e) => StartBackup(null);
            _saves.BackUp += StartBackup;
            _saves.Restore += r => { SaveTarget(); using (var d = new RestoreDialog(r)) d.ShowDialog(this); LoadSaves(); };
            Ops.SaveBackup.Finished += OnBackupFinished;
        }

        void LayoutSaves(int w, int h)
        {
            int y = Head + (ToolH - BarH) / 2, bw = Math.Max(WideFor(_pick.Text), WideFor(_go.Text));
            _pick.SetBounds(w - Edge - bw, y, bw, BarH);
            _dest.SetBounds(Edge, y, _pick.Left - 5 - Edge, BarH);
            _go.SetBounds(w - Edge - bw, y + ToolH - 3, bw, BarH);
            _saves.SetBounds(1, SavesY, w - 2, h - Foot - SavesY);
        }

        void OnBackupFinished(Ops.SaveBackup.Job j) { OnUi(LoadSaves); }

        /// <summary>Spiele, Spielstand-Ordner, letztes Zip und Zustand des Zielordners im Hintergrund lesen
        /// (Directory.Exists kann bei getrennten Netzlaufwerken lange hängen, nie auf dem UI-Thread).</summary>
        void LoadSaves()
        {
            if (_saveLoading) { _saveAgain = true; return; }
            _saveLoading = true;
            _saveState = T("checking the target folder ...");
            _saveTone = Theme.Dim;
            Invalidate();
            new System.Threading.Thread(() =>
            {
                string state; Color tone; List<Ops.SaveBackup.GameResult> games = null;
                try
                {
                    string t = Ops.SaveBackup.Target;
                    if (t == null) { state = T("No target folder set yet."); tone = Theme.Amber; }
                    else if (System.IO.Directory.Exists(t)) { state = T("The folder is there. Every game gets a subfolder in it."); tone = Theme.Accent; }
                    else { state = T("Not there right now (drive connected, share reachable?). A backup would stop."); tone = Theme.ErrorText; }
                    games = Ops.SaveBackup.Run(null, null, true, false, false).Games;
                }
                catch (Exception ex) { state = T("Error: {0}", Say(ex.Message)); tone = Theme.ErrorText; }
                OnUi(() =>
                {
                    _saveState = state; _saveTone = tone; _saveLoading = false;
                    if (games != null)
                    {
                        _notInstalled = games.FindAll(g => g.Status == "nicht installiert").Count;
                        _saves.Empty = T("None of these games is installed.");
                        _saves.SetData(Rows(games), false);
                    }
                    Invalidate();
                    if (_saveAgain) { _saveAgain = false; LoadSaves(); }
                });
            }) { IsBackground = true, Name = "sicherung-übersicht" }.Start();
        }

        List<SaveRow> Rows(List<Ops.SaveBackup.GameResult> games)
        {
            // The same object for the same game, so that it stays selected
            var old = new Dictionary<string, SaveRow>();
            foreach (var r in _saves.Data.All) old[r.Id] = r;
            var rows = new List<SaveRow>();
            foreach (var g in games)
            {
                if (g.Status == "nicht installiert") continue;
                SaveRow r;
                if (!old.TryGetValue(g.Id, out r)) r = new SaveRow { Id = g.Id };
                r.Title = g.Title; r.Status = g.Status; r.Zip = g.Zip; r.ZipSize = g.ZipSize; r.SaveDir = g.SaveDir;
                r.Version = g.Version; r.Error = g.Error; r.Files = g.Files;
                rows.Add(r);
            }
            return rows;
        }

        void SaveTarget()
        {
            if (Program.Opt.Demo) return;            // the field shows neutral values
            string want = _dest.Box.Text.Trim();
            if (want == (Ops.SaveBackup.Target ?? "")) return;
            try { Ops.SaveBackup.Target = Ops.SaveBackup.CleanTarget(want); }
            catch (Exception ex) { Dialogs.Error(Say(ex.Message)); _dest.Box.Text = Program.Show(Ops.SaveBackup.Target ?? ""); return; }
            _dest.Box.Text = Program.Show(Ops.SaveBackup.Target ?? "");
            Log.Write("  Zielordner der Sicherung: " + (Ops.SaveBackup.Target ?? "(keiner)"), LogKind.System);
            LoadSaves();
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

        /// <summary>ids: null = every installed game.</summary>
        void StartBackup(List<string> ids)
        {
            if (_tab == 2) SaveTarget();
            new System.Threading.Thread(() =>
            {
                try { Ops.SaveBackup.Run(ids, null, false, false, true); }
                catch (OpError ex) { OnUi(() => Dialogs.Error(Say(ex.Message))); }
                catch (Exception ex) { OnUi(() => Dialogs.Error(T("Backup failed: {0}", ex.Message))); }
            }) { IsBackground = true, Name = "sicherung" }.Start();
        }

        void PaintSaves(Graphics g, int w, int h)
        {
            Fill(g, Theme.Border, 1, SavesY - 1, w - 2, 1);
            TextRenderer.DrawText(g, _saveState, Theme.Ui, new Rectangle(Edge, _go.Top, _go.Left - 10 - Edge, BarH), _saveTone, One | TextFormatFlags.EndEllipsis);
            var run = Ops.SaveBackup.Running;
            FootText(g, w, h, T("One zip per game if something changed, the newest {0} stay. As a command: xpctl.py saves backup", SaveZips.Keep),
                run != null ? T("Backup is running (since {0}) ...", run.When.ToString("HH:mm:ss")) : _notInstalled > 0 ? T("{0} known games not installed", _notInstalled) : "",
                run != null ? Theme.Amber : Theme.Dim, TextFormatFlags.EndEllipsis);
        }
    }
}
