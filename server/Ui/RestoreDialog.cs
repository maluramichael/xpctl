using System;
using System.Collections.Generic;
using System.Windows.Forms;
using static XpServer.Lang;

namespace XpServer.Ui
{
    /// <summary>Backup tab, "Restore ..." of one game: choose a state, a dry run shows what changes, after a yes
    /// <see cref="Ops.SaveBackup.RunRestore"/> brings it back. Gelesen und geschrieben wird nur im Hintergrund
    /// (Netzlaufwerke können hängen).</summary>
    public class RestoreDialog : DarkDialog
    {
        readonly SaveRow _game;
        readonly TableList<Ops.SaveBackup.Stand> _list;
        readonly Label _state;
        bool _busy;
        const int ListH = 190;

        public RestoreDialog(SaveRow game) : base(T("Restore a save game"), game.Title + ", " + T("from the zips in the target folder"), 560, ListH + 62)
        {
            _game = game;
            StartPosition = FormStartPosition.CenterParent;
            var t = new Table<Ops.SaveBackup.Stand>(
                new Column<Ops.SaveBackup.Stand> { Title = T("Time"), Width = 126, Down = true, Text = s => s.When },
                new Column<Ops.SaveBackup.Stand> { Title = T("Files"), Width = 70, Right = true, Down = true, Text = s => s.Files < 0 ? T("unreadable") : s.Files.ToString(), Order = (a, b) => a.Files.CompareTo(b.Files) },
                new Column<Ops.SaveBackup.Stand> { Title = T("Size"), Width = 70, Right = true, Down = true, Text = s => SaveTable.Bytes(s.Size), Order = (a, b) => a.Size.CompareTo(b.Size) },
                new Column<Ops.SaveBackup.Stand> { Title = "Zip", Text = s => s.Name });
            t.Down = true;
            _list = new TableList<Ops.SaveBackup.Stand>(t) { CellColor = (r, c) => r < t.Rows.Count && t.Rows[r].Files < 0 ? Theme.ErrorText : c == 0 ? Theme.Text : Theme.Dim };
            _list.SetBounds(1, Cap + 29, ClientSize.Width - 2, ListH);
            Controls.Add(_list);
            int y = _list.Bottom + 8;
            AddText(T("The current state is backed up first. Afterwards the save folder holds exactly the files of the zip: changed ones are replaced, later ones deleted. The game must not be running."), y, 30, Theme.Dim);
            _state = AddText("", y + 34, 30, Theme.Dim);
            AddButton(T("Restore ..."), true, DialogResult.None).Click += (s, e) => Start();
            AddButton(T("Close"), false, DialogResult.Cancel);
            _list.Activated += Start;
            Shown += (s, e) => { _list.TakeFocus(); ReadStands(null); };
        }

        void OnUi(Action a) { if (IsDisposed || !IsHandleCreated) return; try { BeginInvoke(a); } catch { } }

        void Bg(Action a) { new System.Threading.Thread(() => a()) { IsBackground = true, Name = "zurückholen" }.Start(); }

        static string N(int n) { return n == 1 ? T("1 file") : T("{0} files", n); }

        void State(string text, System.Drawing.Color c) { _state.Text = text; _state.ForeColor = c; }

        /// <summary>Read the backups of the game; done: message afterwards in place of their number.</summary>
        void ReadStands(string done)
        {
            State(T("reading the backups ..."), Theme.Dim);
            Bg(() =>
            {
                List<Ops.SaveBackup.Stand> l = null; string err = null;
                try { l = Ops.SaveBackup.Stands(_game.Id, null); }
                catch (Exception e) { err = e.Message; }
                OnUi(() =>
                {
                    if (err != null) { State(Say(err), Theme.ErrorText); return; }
                    _list.SetData(l, true);
                    if (l.Count > 0) _list.SetRows(l.Count, new[] { 0 }, 0, 0);
                    if (done != null) State(done, Theme.Accent);
                    else State(l.Count == 0 ? T("No backup of {0} in the target folder.", _game.Title) : l.Count == 1 ? T("1 backup.") : T("{0} backups, newest first.", l.Count), Theme.Dim);
                });
            });
        }

        void Start()
        {
            var g = _game;
            var st = _list.Current;
            if (_busy || st == null) return;
            _busy = true;
            State(T("dry run ..."), Theme.Dim);
            Bg(() =>
            {
                Ops.SaveBackup.RestoreResult dry = null; string err = null;
                try { dry = Ops.SaveBackup.RunRestore(g.Id, st.Name, null, true); }
                catch (Exception e) { err = e.Message; }
                OnUi(() =>
                {
                    if (err != null) { _busy = false; State(Say(err), Theme.ErrorText); return; }
                    int w = dry.Changes.Written.Count, rm = dry.Changes.Removed.Count;
                    if (w == 0 && rm == 0) { _busy = false; State(T("The folder already has this state, nothing to do."), Theme.Accent); return; }
                    string msg = T("Set {0} back to {1}?", g.Title, st.When) + " " + (rm > 0 ? T("Replace {0}, delete {1}.", N(w), N(rm)) : T("Replace {0}.", N(w)));
                    if (!Dialogs.Confirm(T("Restore"), msg)) { _busy = false; State(T("Cancelled, nothing changed."), Theme.Dim); return; }
                    State(T("restoring ..."), Theme.Amber);
                    Bg(() =>
                    {
                        Ops.SaveBackup.RestoreResult res = null; string err2 = null;
                        try { res = Ops.SaveBackup.RunRestore(g.Id, st.Name, null, false); }
                        catch (Exception e) { err2 = e.Message; }
                        OnUi(() =>
                        {
                            _busy = false;
                            if (err2 != null) { State(Say(err2), Theme.ErrorText); return; }
                            ReadStands(T("Restored and compared byte by byte: {0} replaced, {1} deleted.", N(res.Changes.Written.Count), res.Changes.Removed.Count) +
                                (res.BackupZip != null ? " " + T("State before: {0}", System.IO.Path.GetFileName(res.BackupZip)) : ""));
                        });
                    });
                });
            });
        }
    }
}
