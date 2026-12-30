using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using XpServer.Ops;
using static XpServer.Lang;

namespace XpServer.Ui
{
    /// <summary>
    /// Fortschritt einer Spielstand-Sicherung, nicht modal. Zeigt nur an, was <see cref="SaveBackup.Job"/>
    /// meldet; Schließen bricht die Sicherung nicht ab. Per Befehl gestartet: nimmt keinen Fokus, liegt
    /// nicht über anderen Fenstern und schließt sich nach einer erfolgreichen Sicherung von selbst.
    /// </summary>
    public class BackupDialog : DarkDialog
    {
        readonly SaveBackup.Job _job;
        readonly bool _remote;
        readonly Chip _open;
        readonly Timer _auto = new Timer { Interval = 1000 };
        readonly TableList<SaveBackup.GameResult> _list;
        int _left = -1;
        const int ListH = 230;

        public BackupDialog(SaveBackup.Job job, bool remote) : base(T("Back up save games"), Program.Show(job.Dest), 560, ListH)
        {
            _job = job;
            _remote = remote;
            if (remote)
            {
                TopMost = false;
                StartPosition = FormStartPosition.Manual;
                var wa = Screen.PrimaryScreen.WorkingArea;
                Location = new Point(wa.Right - Width - 14, wa.Bottom - Height - 14);
            }
            var t = new Table<SaveBackup.GameResult>(
                new Column<SaveBackup.GameResult> { Title = T("Game"), Width = 170, Text = r => r.Title },
                new Column<SaveBackup.GameResult> { Title = T("Status"), Width = 80, Text = r => Say(r.Status), Order = (a, b) => 0 },
                new Column<SaveBackup.GameResult> { Title = T("Detail"), Text = Detail });
            t.SortBy = 1;           // in the order of the backup, until a header is clicked
            _list = new TableList<SaveBackup.GameResult>(t)
            {
                Empty = T("running ..."),
                RowMark = r => r < t.Rows.Count ? Sign(t.Rows[r].Status) : Mark.None,
                CellColor = (r, c) => r < t.Rows.Count && (c == 1 || t.Rows[r].Status == "fehler") ? Tone(t.Rows[r].Status) : c == 2 ? Theme.Dim : Theme.Text,
            };
            _list.SetBounds(1, Cap + 29, ClientSize.Width - 2, ClientSize.Height - FootH - Cap - 29);
            Controls.Add(_list);

            _open = AddButton(T("Open target folder"), false, DialogResult.None);
            _open.Click += (s, e) => Desk.Open(_job.Dest);
            _open.Visible = false;
            AddButton(T("Close"), true, DialogResult.Cancel);
            _auto.Tick += (s, e) =>
            {
                if (_left <= 0) return;
                _left--;
                if (_left == 0) Close(); else Invalidate();
            };
            job.Changed += OnChanged;
            FormClosed += (s, e) => { job.Changed -= OnChanged; _auto.Dispose(); };
        }

        protected override bool ShowWithoutActivation { get { return _remote; } }

        // Die Sicherung kann schon weiter (oder fertig) sein, bevor das Fenster steht.
        protected override void OnShown(EventArgs e) { base.OnShown(e); Refresh2(); }

        void OnChanged(SaveBackup.Job j)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke((Action)Refresh2); } catch { }
        }

        void Refresh2()
        {
            if (IsDisposed) return;
            _list.SetData(_job.Games.FindAll(g => g.Status != "wartet" && g.Status != "nicht installiert"), false);
            if (_job.Done)
            {
                bool bad = _job.Games.Exists(g => g.Status == "fehler");
                _list.Empty = T("None of these games is installed.");
                _list.Build(false);
                _open.Visible = true;
                HeadColor = bad ? Theme.Red : Theme.Accent;
                if (_remote && !bad && _left < 0) { _left = 8; _auto.Start(); }
            }
            else _list.Top0 = _list.Data.Rows.Count;        // the one it works on
            Invalidate();
        }

        static Mark Sign(string st)
        {
            switch (st)
            {
                case "neu": return Mark.Tick;
                case "fehler": return Mark.Cross;
                case "sichert": return Mark.Up;
                default: return Mark.Dash;
            }
        }

        static Color Tone(string st)
        {
            switch (st)
            {
                case "neu": return Theme.Accent;
                case "unverändert": return Theme.Blue;
                case "fehler": return Theme.ErrorText;
                case "sichert": return Theme.Amber;
                default: return Theme.Dim;
            }
        }

        static string Detail(SaveBackup.GameResult g)
        {
            switch (g.Status)
            {
                case "neu": return (g.Running.Count > 0 ? T("Careful: {0} was running", string.Join(", ", g.Running.ToArray())) + ", " : "") +
                                   T("{0} files, {1}", g.Files, SaveTable.Bytes(g.ZipSize)) + ", " + Path.GetFileName(g.Zip);
                case "unverändert": return T("nothing changed since {0}", Path.GetFileName(g.Zip));
                case "fehler": return Say(g.Error);
                case "leer": return Say(g.Error) ?? T("no files, no zip");
                case "sichert": return T("reading and packing ...");
                default: return Say(g.Status);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int at = _job.Games.FindAll(x => x.Status != "wartet").Count;
            string foot = !_job.Done ? T("{0} of {1} games", at, _job.Games.Count) :
                _job.Games.Exists(x => x.Status == "fehler") ? T("done, with errors") :
                _left > 0 ? T("done, closes in {0} s", _left) : T("done");
            TextRenderer.DrawText(e.Graphics, foot, Theme.Ui, new Point(Pad, ClientSize.Height - FootH + 15), Theme.Dim, TextFormatFlags.NoPadding);
        }
    }
}
