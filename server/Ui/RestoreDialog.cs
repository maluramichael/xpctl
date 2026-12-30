using System;
using System.Collections.Generic;
using System.Windows.Forms;
using static XpServer.Lang;

namespace XpServer.Ui
{
    /// <summary>Reiter Sicherung, Knopf T("Restore ..."): Spiel und Stand wählen, Probelauf zeigt, was sich
    /// ändert, nach Bestätigung holt <see cref="Ops.SaveBackup.RunRestore"/> den Stand zurück. Gelesen und
    /// geschrieben wird nur im Hintergrund (Netzlaufwerke können hängen).</summary>
    public class RestoreDialog : DarkDialog
    {
        readonly ComboBox _game = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat };
        readonly ListBox _list = new ListBox { BorderStyle = BorderStyle.None, IntegralHeight = false };
        readonly Label _state;
        readonly Chip _go;
        readonly List<Ops.SaveBackup.Loc> _games;
        List<Ops.SaveBackup.Stand> _stands = new List<Ops.SaveBackup.Stand>();
        bool _busy;

        public RestoreDialog() : base(T("Restore a save game"), T("from the zips in the target folder"), 560, 430)
        {
            _games = Ops.SaveBackup.Db();
            foreach (var g in _games) _game.Items.Add(g.Title + "  (" + g.Id + ")");
            foreach (Control c in new Control[] { _game, _list }) { c.BackColor = Theme.Panel2; c.ForeColor = Theme.Text; c.Font = Theme.Ui; }
            _game.SetBounds(20, Top0, ClientSize.Width - 40, 22);
            _list.SetBounds(20, Top0 + 32, ClientSize.Width - 40, 190);
            Controls.Add(_game);
            Controls.Add(_list);
            AddText(T("The current state is backed up first. Afterwards the save folder holds exactly the files of the zip: changed ones are replaced, later ones deleted. The game must not be running."), Top0 + 230, 32, Theme.Dim);
            _state = AddText("", Top0 + 268, 34, Theme.Faint);
            _go = AddButton(T("Restore ..."), 18, true, DialogResult.None);
            _go.Click += (s, e) => Start();
            AddButton(T("Close"), 160, false, DialogResult.Cancel);
            _game.SelectedIndexChanged += (s, e) => ReadStands(null);
            _list.DoubleClick += (s, e) => Start();
            if (_games.Count > 0) _game.SelectedIndex = 0;
        }

        Ops.SaveBackup.Loc Game { get { return _game.SelectedIndex < 0 ? null : _games[_game.SelectedIndex]; } }

        void OnUi(Action a) { if (IsDisposed || !IsHandleCreated) return; try { BeginInvoke(a); } catch { } }

        void Bg(Action a) { new System.Threading.Thread(() => a()) { IsBackground = true, Name = "zurückholen" }.Start(); }

        static string N(int n) { return n == 1 ? T("1 file") : T("{0} files", n); }

        void State(string text, System.Drawing.Color c) { _state.Text = text; _state.ForeColor = c; }

        /// <summary>Sicherungen des gewählten Spiels lesen; done: Meldung danach statt der Anzahl.</summary>
        void ReadStands(string done)
        {
            var g = Game;
            if (g == null) return;
            _list.Items.Clear();
            State(T("reading the backups ..."), Theme.Faint);
            Bg(() =>
            {
                List<Ops.SaveBackup.Stand> l = null; string err = null;
                try { l = Ops.SaveBackup.Stands(g.Id, null); }
                catch (Exception e) { err = e.Message; }
                OnUi(() =>
                {
                    if (Game != g) return;
                    _list.Items.Clear();
                    if (err != null) { State(Say(err), Theme.Red); return; }
                    _stands = l;
                    foreach (var s in l) _list.Items.Add(s.When + "     " + (s.Files < 0 ? T("unreadable") : N(s.Files)) + "     " + s.Name);
                    if (l.Count > 0) _list.SelectedIndex = 0;
                    if (done != null) State(done, Theme.Accent);
                    else State(l.Count == 0 ? T("No backup of {0} in the target folder.", g.Title) : l.Count == 1 ? T("1 backup.") : T("{0} backups, newest first.", l.Count), Theme.Faint);
                });
            });
        }

        void Start()
        {
            var g = Game;
            int i = _list.SelectedIndex;
            if (_busy || g == null || i < 0 || i >= _stands.Count) return;
            var st = _stands[i];
            _busy = true;
            State(T("dry run ..."), Theme.Faint);
            Bg(() =>
            {
                Ops.SaveBackup.RestoreResult dry = null; string err = null;
                try { dry = Ops.SaveBackup.RunRestore(g.Id, st.Name, null, true); }
                catch (Exception e) { err = e.Message; }
                OnUi(() =>
                {
                    if (err != null) { _busy = false; State(Say(err), Theme.Red); return; }
                    int w = dry.Changes.Written.Count, rm = dry.Changes.Removed.Count;
                    if (w == 0 && rm == 0) { _busy = false; State(T("The folder already has this state, nothing to do."), Theme.Accent); return; }
                    string msg = T("Set {0} back to {1}?", g.Title, st.When) + " " + (rm > 0 ? T("Replace {0}, delete {1}.", N(w), N(rm)) : T("Replace {0}.", N(w)));
                    if (!Dialogs.Confirm(T("Restore"), msg)) { _busy = false; State(T("Cancelled, nothing changed."), Theme.Faint); return; }
                    State(T("restoring ..."), Theme.Amber);
                    Bg(() =>
                    {
                        Ops.SaveBackup.RestoreResult res = null; string err2 = null;
                        try { res = Ops.SaveBackup.RunRestore(g.Id, st.Name, null, false); }
                        catch (Exception e) { err2 = e.Message; }
                        OnUi(() =>
                        {
                            _busy = false;
                            if (err2 != null) { State(Say(err2), Theme.Red); return; }
                            ReadStands(T("Restored and compared byte by byte: {0} replaced, {1} deleted.", N(res.Changes.Written.Count), res.Changes.Removed.Count) +
                                (res.BackupZip != null ? " " + T("State before: {0}", System.IO.Path.GetFileName(res.BackupZip)) : ""));
                        });
                    });
                });
            });
        }
    }
}
