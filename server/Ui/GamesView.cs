using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using static XpServer.Lang;

namespace XpServer.Ui
{
    /// <summary>The games as a list: Enter or double click starts one, the menu has the rest, letters jump to a name.</summary>
    public class GamesView : TableList<GameRow>
    {
        readonly GameTable _t;
        readonly ToolStripMenuItem _start, _folder, _path, _md5, _backup;
        /// <summary>Ids of games with a known save folder.</summary>
        public event Action<List<string>> BackUp;

        public GamesView() : base(new GameTable())
        {
            _t = (GameTable)Data;
            Empty = T("Not checked yet.");
            Hidden = T("No matching games.");
            RowMark = r => r < _t.Rows.Count ? Sign(_t.Rows[r].Status) : Mark.None;
            CellColor = Ink;
            Activated += Start;

            var m = DarkMenu.New();
            _start = DarkMenu.Default(T("Start"), Start);
            _folder = DarkMenu.Item(T("Open folder"), () => { var g = Current; if (g != null) Desk.Reveal(g.Exe); });
            _path = DarkMenu.Item(T("Copy path"), () => CopyEach(g => g.Exe));
            _md5 = DarkMenu.Item(T("Copy md5"), () => CopyEach(g => g.Md5));
            _backup = DarkMenu.Item(T("Back up saves"), () => { var ids = SaveIds(); if (ids.Count > 0 && BackUp != null) BackUp(ids); });
            m.Items.AddRange(new ToolStripItem[] {
                _start, _folder, DarkMenu.Item(T("Details ..."), ShowDetails), new ToolStripSeparator(),
                DarkMenu.Copy(CopyRows), _path, _md5, new ToolStripSeparator(), _backup });
            m.Opening += (s, e) =>
            {
                var g = Current;
                if (g == null) { e.Cancel = true; return; }
                _start.Enabled = g.Size >= 0;
                _md5.Enabled = Picks.Exists(x => x.Md5 != null);
                _backup.Enabled = SaveIds().Count > 0;
            };
            ContextMenuStrip = m;
        }

        public void SetFilter(string text, string state) { _t.SetFilter(text, state); Build(true); }
        public void SetMessage(string m) { Empty = m; Build(false); }

        public static Mark Sign(string status)
        {
            switch (status)
            {
                case "aktuell": return Mark.Tick;
                case "patch": return Mark.Up;
                case "unklar": return Mark.Ring;
                case "fehlt": return Mark.Cross;
                default: return Mark.Dash;
            }
        }

        public static Color Tone(string status)
        {
            switch (status)
            {
                case "aktuell": return Theme.Accent;
                case "patch": return Theme.Amber;
                case "unklar": return Theme.Blue;
                case "fehlt": return Theme.ErrorText;
                default: return Theme.Dim;
            }
        }

        Color Ink(int row, int col)
        {
            if (row >= _t.Rows.Count) return Theme.Text;
            var g = _t.Rows[row];
            if (col == GameTable.StatusCol) return Tone(g.Status);
            if (g.Hit == null) return Theme.Dim;
            if (col == GameTable.Md5) return g.Problem != null ? Theme.ErrorText : g.Confirmed ? Theme.Accent : Theme.Dim;
            return col == GameTable.Found ? Theme.Dim : Theme.Text;
        }

        void Start()
        {
            var g = Current;
            if (g == null || g.Size < 0) return;
            Log.Write("Spiel gestartet: " + g.Name, LogKind.System);
            Desk.Start(g.Link ?? g.Exe);
        }

        void ShowDetails()
        {
            var g = Current;
            if (g != null) Dialogs.Read(FindForm(), g.Name, Program.Show(GameTable.Details(g)));
        }

        void CopyEach(Converter<GameRow, string> what)
        {
            var l = Picks.ConvertAll(what);
            l.RemoveAll(string.IsNullOrEmpty);
            if (l.Count > 0) DarkText.ToClipboard(string.Join("\r\n", l.ToArray()));
        }

        List<string> SaveIds()
        {
            var ids = new List<string>();
            foreach (var g in Picks)
            {
                var loc = Ops.SaveBackup.ForExe(g.Exe);
                if (loc != null && !ids.Contains(loc.Id)) ids.Add(loc.Id);
            }
            return ids;
        }
    }
}
